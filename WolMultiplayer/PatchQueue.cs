using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace WolMultiplayer
{
    // Work in many small parts that would stop the picture for seconds if one frame did all of it: a few
    // parts each frame, in the order they were added. It keeps what they cost, for the log.
    internal sealed class PatchQueue
    {
        private readonly Queue<KeyValuePair<string, Action>> _parts = new Queue<KeyValuePair<string, Action>>();
        private readonly Func<double> _nowMs;

        internal const string PutsTogether = "put "; // begins the name of a part that puts one method together
        internal const int SlowMs = 50; // a longer part is a stop that one can see

        internal int Parts { get; private set; }
        internal int Frames { get; private set; }
        internal double SpentMs { get; private set; }
        internal double LongestFrameMs { get; private set; }
        /// <summary>The longest frame by WorkMs: what the parts did, without what they waited for. Without WorkMs as LongestFrameMs.</summary>
        internal double LongestFrameWorkMs { get; private set; }
        /// <summary>A clock that stands while the thread waits, for the test check. null = none.</summary>
        internal Func<double>? WorkMs { get; set; }
        internal string SlowestPart { get; private set; } = "";
        internal double SlowestPartMs { get; private set; }
        internal readonly List<string> SlowParts = new List<string>();
        /// <summary>What each feature took in all, its parts together.</summary>
        internal readonly Dictionary<string, double> CostMs = new Dictionary<string, double>();
        internal double WorkSpentMs { get; private set; }
        internal double TidyMs { get; private set; }

        /// <summary>Known to be long: such a part is the first of its frame, so that no other makes the stop longer.</summary>
        internal readonly HashSet<string> LongParts = new HashSet<string>();

        internal List<string> NotThere()
        {
            var gone = new List<string>(LongParts);
            foreach (var part in _parts) gone.Remove(part.Key);
            return gone;
        }

        /// <summary>Runs after every eighth part and after the last one, in the time of that part.</summary>
        internal Action? Tidy;
        private const int TidyEvery = 8;
        private int _done;

        internal int Left => _parts.Count;

        // Parts that were there as the first one ran only write patches down: a fifth of the work (bench: 0.66 of 3.3 s). Each adds parts, one for each method, and those are the rest.
        private const double FirstShare = 20;
        private int _first;

        /// <summary>So much is done, 0 to 100, for a window. It never goes back.</summary>
        internal int Percent
        {
            get
            {
                if (_done == 0) return 0;
                if (_done < _first) return (int)(FirstShare * _done / _first);
                return Left == 0 ? 100 : (int)(FirstShare + (100 - FirstShare) * (_done - _first) / (Parts - _first));
            }
        }

        private readonly List<double> _frameWork = new List<double>();

        /// <summary>The middle one of all frames, by WorkMs: how even the picture is, whatever one long part did.</summary>
        internal double MiddleFrameWorkMs
        {
            get
            {
                if (_frameWork.Count == 0) return 0;
                var sorted = new List<double>(_frameWork);
                sorted.Sort();
                return sorted[sorted.Count / 2];
            }
        }

        internal PatchQueue(Func<double>? nowMs = null)
        {
            _nowMs = nowMs ?? (() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency);
        }

        internal void Add(string name, Action part)
        {
            _parts.Enqueue(new KeyValuePair<string, Action>(name, part));
            Parts++;
        }

        /// <summary>This frame's share: one part at least, and no new one once the time is used up.</summary>
        internal void Run(double budgetMs)
        {
            if (Left == 0) return;
            double start = _nowMs(), before = start;
            double workStart = WorkMs?.Invoke() ?? 0;
            if (Frames++ == 0) _first = Parts;
            while (Left > 0 && (before == start || before - start < budgetMs))
            {
                if (before != start && budgetMs < double.MaxValue && LongParts.Contains(_parts.Peek().Key)) break;
                var part = _parts.Dequeue(); // first, so that one that throws is not tried again
                part.Value();
                double done = _nowMs();
                if (++_done % TidyEvery == 0 || Left == 0) Tidy?.Invoke();
                double now = _nowMs();
                TidyMs += now - done;
                string feature = part.Key.StartsWith(PutsTogether, StringComparison.Ordinal) ? "methods put together" : part.Key.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9').TrimEnd();
                CostMs.TryGetValue(feature, out double cost);
                CostMs[feature] = cost + done - before;
                if (now - before > SlowestPartMs)
                {
                    SlowestPartMs = now - before;
                    SlowestPart = part.Key;
                }
                if (now - before > SlowMs) SlowParts.Add($"{part.Key} {now - before:F0}");
                before = now;
            }
            SpentMs += before - start;
            LongestFrameMs = Math.Max(LongestFrameMs, before - start);
            double work = WorkMs != null ? WorkMs() - workStart : before - start;
            WorkSpentMs += work;
            LongestFrameWorkMs = Math.Max(LongestFrameWorkMs, work);
            _frameWork.Add(work);
        }

        internal void RunAll() => Run(All);

        internal const double All = double.MaxValue;
        internal const double PerFrameMs = 8;
        internal const double WithAGuestMs = 20; // sooner done, and the lobby goes on: a part of 80 ms may begin at the end of it
        // Somebody waits for the lobby and looks at the title screen. With 60 ms of each frame it stood at 15 pictures a second for nine seconds. With 10 a picture still is ready in
        // a sixtieth of a second, and with the third of the work that is left (PatchOnce) it is over sooner than it was. On a slow computer the waiting gets too long: 25 then, 30 pictures.
        internal const double WhileWaitingMs = 10;
        internal const double LongWaitMs = 25;
        internal const double PatientSec = 6;
        internal const double InAHurryMs = 60; // a test

        /// <summary>
        /// How much of a frame the patches of a session may take now. 0: none. A friend who came while a host still put them in made it do all the rest at once: up to 6.7 s without a
        /// picture (12 of the 4612 games of 31 December). Hosts take 8 ms of a frame and guests 10 or 25 before they dial, so a guest who is quick, or was in a session before, is there first. In the lobby nothing
        /// needs them yet: the game begins with a level load, and what is left then goes in behind the loading screen.
        /// </summary>
        /// <param name="justCame">In this picture or one of the two before it a guest came in: the rest of the mod then does much for the first time (some 60 ms), and the picture is full.</param>
        /// <param name="atTitle">The title screen is open and nothing loads.</param>
        /// <param name="behindIt">The loading screen has been drawn.</param>
        /// <param name="waits">A guest that has not dialed yet.</param>
        /// <param name="waitedSec">... for so long.</param>
        /// <param name="hurries">A test in a hurry.</param>
        internal static double Share(bool connected, bool justCame, bool hostsOrTypes, bool atTitle, bool loading, bool behindIt, bool waits, double waitedSec = 0, bool hurries = false)
        {
            if (behindIt) return All;
            if (atTitle) return !hostsOrTypes && !connected ? 0 : justCame ? 0 : hurries ? InAHurryMs : waits ? waitedSec < PatientSec ? WhileWaitingMs : LongWaitMs : connected ? WithAGuestMs : hostsOrTypes ? PerFrameMs : 0;
            return connected && !loading ? All : 0;
        }
    }
}

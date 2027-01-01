#if DEBUG
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// Test builds: how busy the whole computer is. Windows visits every processor to answer that, and on a full computer it has to wait
    /// at each: 10 to 65 ms in the worst tenth. So a thread of its own asks, ten times a second, and the game never waits for it.
    /// </summary>
    internal sealed class ComputerLoad
    {
        private const int EveryMs = 100;

        private readonly LoadHistory _seen = new LoadHistory();
        private volatile bool _over;

        internal ComputerLoad() => new Thread(Watch) { IsBackground = true, Name = "computer load" }.Start();

        internal static double NowMs => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

        internal void Stop() => _over = true;

        /// <summary>In percent, around these moments (NowMs).</summary>
        internal float Busy(double from, double to)
        {
            lock (_seen) return _seen.Busy(from, to);
        }

        /// <summary>How long (ms) at most the thread woke too late between these moments (NowMs).</summary>
        internal float HeldUp(double from, double to)
        {
            lock (_seen) return (float)Math.Max(0, _seen.LongestGap(from, to) - EveryMs);
        }

        private void Watch()
        {
            while (!_over)
            {
                if (GetSystemTimes(out long idle, out long kernel, out long user))
                    lock (_seen) _seen.Add(NowMs, idle, kernel + user); // the kernel's time contains the idle time
                Thread.Sleep(EveryMs);
            }
        }

        [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    }

    /// <summary>The last answers. Uses no Unity type.</summary>
    internal sealed class LoadHistory
    {
        private struct Answer { public double At; public long Idle, All; }

        private readonly Answer[] _last = new Answer[64];
        private int _count;

        private Answer Back(int n) => _last[(_count - 1 - n) % _last.Length];

        internal void Add(double at, long idle, long all) => _last[_count++ % _last.Length] = new Answer { At = at, Idle = idle, All = all };

        /// <summary>The longest time without an answer that reaches between these moments. One that still lasts counts up to the second.</summary>
        internal double LongestGap(double from, double to)
        {
            int kept = Math.Min(_count, _last.Length);
            if (kept == 0) return 0;
            double longest = to - Back(0).At;
            for (int n = 0; n + 1 < kept && Back(n).At > from; n++)
                if (Back(n + 1).At < to) longest = Math.Max(longest, Back(n).At - Back(n + 1).At);
            return Math.Max(0, longest);
        }

        /// <summary>From the last answer before the first moment to the first one after the second. If there is none after it
        /// yet, to the last one, and at least over one step.</summary>
        internal float Busy(double from, double to)
        {
            int kept = Math.Min(_count, _last.Length);
            if (kept < 2) return 0f;
            int end = 0;
            while (end + 2 < kept && Back(end + 1).At >= to) end++;
            int start = end + 1;
            while (start + 1 < kept && Back(start).At > from) start++;
            long all = Back(end).All - Back(start).All;
            return all <= 0 ? 0f : (float)(100 * (1 - (Back(end).Idle - Back(start).Idle) / (double)all));
        }
    }
}
#endif

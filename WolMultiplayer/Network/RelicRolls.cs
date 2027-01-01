using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // The roll of a relic comes from another player's computer, while this screen sees the moment it
    // is for by itself. Either can be first; the second of the two finds the first here.
    internal sealed class RelicRolls
    {
        internal const float KeepSec = 1f;
        internal const int MaxWaiting = 64;

        private sealed class Waiting
        {
            public string Key = "";
            public float Since;
            public float Roll;
            public Action? Moment; // null: a roll
        }

        private readonly List<Waiting> _waiting = new List<Waiting>();

        /// <summary>The moment is here. False: it waits for its roll.</summary>
        internal bool Use(string key, float now, Action moment, out float roll)
        {
            var found = Take(key, now, w => w.Moment == null);
            roll = found != null ? found.Roll : 0f;
            if (found == null) Add(new Waiting { Key = key, Since = now, Moment = moment });
            return found != null;
        }

        /// <summary>The roll is here. Returns its moment, or null if that is still to come.</summary>
        internal Action? Arrive(string key, float now, float roll)
        {
            var found = Take(key, now, w => w.Moment != null);
            if (found == null) Add(new Waiting { Key = key, Since = now, Roll = roll });
            return found?.Moment;
        }

        /// <summary>A moment names the relic, and that its wizard. The next relic that rolls lets go of it, which may be a round away.</summary>
        internal void ForgetOld(float now) => _waiting.RemoveAll(w => now - w.Since > KeepSec);

        internal void Clear() => _waiting.Clear();

        /// <summary>A relic that asks whether its time is still running says so by a roll too: over 0 is yes. Without one this screen's own clock counts.</summary>
        internal static float OfTime(bool isRunning) => isRunning ? 1f : 0f;
        internal static bool StillRuns(float? told, bool runsHere) => told is float roll ? roll > 0f : runsHere;

        private Waiting? Take(string key, float now, Predicate<Waiting> wanted)
        {
            _waiting.RemoveAll(w => now - w.Since > KeepSec);
            int i = _waiting.FindIndex(w => w.Key == key && wanted(w));
            if (i < 0) return null;
            var found = _waiting[i];
            _waiting.RemoveAt(i);
            return found;
        }

        private void Add(Waiting one)
        {
            if (_waiting.Count >= MaxWaiting) _waiting.RemoveAt(0);
            _waiting.Add(one);
        }
    }
}

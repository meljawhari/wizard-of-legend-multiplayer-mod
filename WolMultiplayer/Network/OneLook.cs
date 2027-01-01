using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// One look through the whole scene for everybody who asks within one picture. Such a look goes through all there is, whatever it is for: 5 to 14 ms.
    /// Eleven features each looked for their own things as somebody joined, and the host's picture stood for 53 to 158 ms
    /// (departure 2026-12-30_22-59-11, store-stock 23-00-15). Outside of Together each asks by itself. Uses no Unity type.
    /// </summary>
    internal sealed class OneLook
    {
        private readonly Func<object[]> _search;
        private object[]? _all;
        private int _depth;

        internal OneLook(Func<object[]> search) => _search = search;

        /// <summary>Within Together now.</summary>
        internal bool Shared => _depth > 0;

        /// <summary>Of the last Together: how often it looked, how long that took and how many things there were.</summary>
        internal int Looks { get; private set; }
        internal double LookMs { get; private set; }
        internal int Things { get; private set; }

        /// <summary>Nothing of it is kept afterwards, also if the action fails: the next picture has other things.</summary>
        internal void Together(Action act)
        {
            if (_depth == 0)
            {
                Looks = Things = 0;
                LookMs = 0;
            }
            _depth++;
            try { act(); }
            finally { if (--_depth == 0) _all = null; }
        }

        /// <summary>Only within Together. Those of this kind that were there at its first look.</summary>
        internal T[] All<T>() where T : class
        {
            if (!Shared) throw new InvalidOperationException("no look is shared now");
            if (_all == null)
            {
                long start = Stopwatch.GetTimestamp();
                _all = _search();
                LookMs += (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
                Looks++;
                Things = _all.Length;
            }
            var found = new List<T>();
            foreach (object one in _all)
                if (one is T wanted) found.Add(wanted);
            return found.ToArray();
        }
    }
}

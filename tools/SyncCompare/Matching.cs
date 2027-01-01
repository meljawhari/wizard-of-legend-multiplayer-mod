using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    /// <summary>
    /// As many pairs as possible of the host's and the guest's, where each of the host's says which of the guest's it may be, the best first. A later one may push an
    /// earlier one on to its next best. The pairs are those of the plain search, which looks at one after the other and passes over what it has tried; this one finds the next that is
    /// not tried without going through the others. In a stream of 2080 blows in three seconds each may be some 850 of the other screen, and the plain search never ended (soak-coop-3p
    /// 2026-12-29_22-02-08: stopped after 24 minutes for one pair of recordings; now under a second).
    /// </summary>
    internal sealed class Matching<T> where T : class
    {
        private readonly Func<T, IEnumerable<T>> _fitting;
        private readonly List<T> _guests;
        private readonly Dictionary<T, int> _number = new Dictionary<T, int>();
        private readonly T?[] _hostOf;
        private readonly Dictionary<T, List<(int From, int To)>> _ways = new Dictionary<T, List<(int, int)>>();
        // The first from there on that is still to be tried. _open: before a search; without those from which no way leads to a free one, for a search that found none went through them all.
        private readonly int[] _open, _next;

        /// <summary>fitting: is asked once for each of the host's.</summary>
        internal Matching(List<T> guests, Func<T, IEnumerable<T>> fitting)
        {
            _guests = guests;
            _fitting = fitting;
            for (int i = 0; i < guests.Count; i++) _number.Add(guests[i], i);
            _hostOf = new T?[guests.Count];
            _open = Enumerable.Range(0, guests.Count + 1).ToArray();
            _next = new int[guests.Count + 1];
        }

        internal bool Has(T guest) => _hostOf[_number[guest]] != null;

        internal T HostOf(T guest) => _hostOf[_number[guest]]!;

        /// <summary>In the order of the guest's.</summary>
        internal IEnumerable<(T Guest, T Host)> Pairs => _guests.Select((g, i) => (g, _hostOf[i])).Where(p => p.Item2 != null).Select(p => (p.g, p.Item2!));

        /// <summary>Finds one for this one of the host's, whatever others must move for it. not: this one it may not be.</summary>
        internal bool Place(T host, T? not = null)
        {
            Array.Copy(_open, _next, _open.Length);
            if (not != null) Tried(_number[not]);
            if (Find(host)) return true;
            Array.Copy(_next, _open, _open.Length);
            return false;
        }

        /// <summary>It is free again.</summary>
        internal void Free(T guest)
        {
            _hostOf[_number[guest]] = null;
            for (int i = 0; i < _open.Length; i++) _open[i] = i; // there may be a way now
        }

        private bool Find(T host)
        {
            foreach (var (from, to) in WaysOf(host))
                for (int g = NextFrom(from); g <= to; g = NextFrom(g + 1))
                {
                    Tried(g);
                    if (_hostOf[g] is { } other && !Find(other)) continue;
                    _hostOf[g] = host;
                    return true;
                }
            return false;
        }

        private void Tried(int guest) => _next[guest] = guest + 1;

        private int NextFrom(int guest)
        {
            int end = guest;
            while (_next[end] != end) end = _next[end];
            while (guest != end)
            {
                int on = _next[guest];
                _next[guest] = end;
                guest = on;
            }
            return end;
        }

        // Those that it may be, best first, as stretches of neighbours: most are as good as the next.
        private List<(int From, int To)> WaysOf(T host)
        {
            if (_ways.TryGetValue(host, out var known)) return known;
            var ways = new List<(int From, int To)>();
            foreach (int g in _fitting(host).Select(guest => _number[guest]))
                if (ways.Count > 0 && ways[^1].To == g - 1) ways[^1] = (ways[^1].From, g);
                else ways.Add((g, g));
            return _ways[host] = ways;
        }
    }
}

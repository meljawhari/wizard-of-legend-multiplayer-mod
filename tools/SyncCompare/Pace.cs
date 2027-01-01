using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

namespace SyncCompare
{
    /// <summary>How long the comparison of two recordings takes, and which rules take it. A rule whose work grows with the square of the length is not seen in a short test, and holds a
    /// lane for half an hour in an endurance run.</summary>
    internal sealed class Pace
    {
        internal const long LongMs = 180_000;
        private const int Told = 3;
        private readonly Stopwatch _all = Stopwatch.StartNew();
        private readonly Dictionary<string, long> _took = new Dictionary<string, long>();

        internal IReadOnlyDictionary<string, long> Took => _took;

        internal void Time(string rule, Action work)
        {
            long from = _all.ElapsedMilliseconds;
            work();
            _took[rule] = _took.GetValueOrDefault(rule) + _all.ElapsedMilliseconds - from;
        }

        internal void Stop() => _all.Stop();

        /// <summary>Null if it did not take long.</summary>
        internal string? Slow() => Slow(_all.ElapsedMilliseconds, _took);

        internal static string? Slow(long allMs, IReadOnlyDictionary<string, long> took)
        {
            if (allMs <= LongMs) return null;
            string Sec(long ms) => (ms / 1000.0).ToString("0", CultureInfo.InvariantCulture) + " s";
            return $"This pair took {Sec(allMs)}. The rules that took the longest: "
                   + string.Join(", ", took.OrderByDescending(r => r.Value).ThenBy(r => r.Key, StringComparer.Ordinal).Take(Told).Select(r => $"{r.Key} {Sec(r.Value)}"));
        }
    }
}

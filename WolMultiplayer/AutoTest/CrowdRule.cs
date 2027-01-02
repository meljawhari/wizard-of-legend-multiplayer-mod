#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// When more enemies cost the host too much (CrowdCostProof). Each round has both numbers a few seconds apart, and the median of the differences within a round counts: other programs hit
    /// single rounds. The limit is the one from before the first measurement: over a tenth and over 1 ms more.
    /// </summary>
    internal static class CrowdRule
    {
        private const double MostMs = 1, MostShare = 0.1;

        internal static double Median(IEnumerable<double> of)
        {
            var sorted = of.OrderBy(one => one).ToList();
            return sorted.Count == 0 ? 0 : (sorted[(sorted.Count - 1) / 2] + sorted[sorted.Count / 2]) / 2;
        }

        internal static double More(IList<double> few, IList<double> many) => Median(few.Select((ms, round) => many[round] - ms));

        internal static bool CostsTooMuch(IList<double> few, IList<double> many) => More(few, many) > Math.Max(MostMs, MostShare * Median(few));
    }
}
#endif

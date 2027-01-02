#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// When floors with one more room are a fault (FloorBuildProof). Two things, judged apart: how long a floor takes that is built in one go, and how often the game begins one anew.
    /// Its own clock does that to one floor in fifteen whatever the number of rooms (four plays: 10 of 153 with 12, 10 of 152 with 13), and a play has about 36 floors of each number.
    /// So each bound leaves room for chance: it is red for no fault in less than 1 of 200 plays. What a single play can still find is in FloorRuleTests:
    /// 2.5 s slower than 13 rooms are now nearly always, 2 s in nine of ten plays, 1.5 s in half; four times as many begun anew in three plays of four, three times in two of five, twice in one of eleven.
    /// </summary>
    internal static class FloorRule
    {
        internal const double LongerSec = 1.5, UsualRate = 0.066, Chance = 0.005;
        private const double Sure = 2.6; // of its uncertainty: less than 1 of 200

        /// <summary>The most of so many floors that chance makes of the usual rate, or of that of the floors with the game's own number in the same play if more of them were begun anew.</summary>
        internal static int AnewByChance(int floors, int ownAnew, int ownFloors)
        {
            double rate = Math.Max(UsualRate, ownFloors == 0 ? 0 : (double)ownAnew / ownFloors);
            if (rate >= 1) return floors;
            double one = Math.Pow(1 - rate, floors), upTo = one;
            int most = 0;
            while (1 - upTo >= Chance && most < floors)
            {
                one *= (double)(floors - most) / (most + 1) * rate / (1 - rate);
                upTo += one;
                most++;
            }
            return most;
        }

        /// <summary>How much longer the floors with more rooms take, each area against itself, and how uncertain that is. False: no area has two of each.</summary>
        internal static bool Longer(Dictionary<string, List<double>> own, Dictionary<string, List<double>> more, out double longer, out double unsure)
        {
            longer = unsure = 0;
            int areas = 0;
            foreach (var area in own)
            {
                var others = more[area.Key];
                if (area.Value.Count < 2 || others.Count < 2) continue;
                longer += others.Average() - area.Value.Average();
                unsure += Spread(area.Value) / area.Value.Count + Spread(others) / others.Count;
                areas++;
            }
            if (areas == 0) return false;
            longer /= areas;
            unsure = Math.Sqrt(unsure) / areas;
            return true;
        }

        internal static bool InTime(double longer, double unsure) => longer - Sure * unsure <= LongerSec;

        private static double Spread(List<double> values)
        {
            double mean = values.Average();
            return values.Sum(v => (v - mean) * (v - mean)) / (values.Count - 1);
        }
    }
}
#endif

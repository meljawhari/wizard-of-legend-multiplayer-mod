using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class FloorRuleTests
    {
        // The play that was red by chance with the limits from before (floor-build 2027-01-01_21-25-09): seconds of the floors built in one go, with the game's 12 rooms and with 13.
        private const string Own = "Ice 11.3 9.9 15.8 10.9 12.0 10.0 9.1 10.9; Earth 8.1 9.2 8.9 9.3 10.5 9.1 9.4 9.3; Fire 6.9 8.3 9.5 8.2 8.8 7.2 9.7; Air 12.1 11.4 10.8 12.2 9.0 9.4 11.9; Lightning 12.3 12.8 9.9 15.4 13.1 10.8 15.7";
        private const string More = "Ice 10.5 15.9 10.6 12.5 11.3 15.2; Earth 8.0 10.2 11.2 9.6 12.4 8.9; Fire 8.1 9.9 8.1 7.2 8.6 8.6 10.4; Air 19.4 16.6 14.0 11.4 15.5 13.2 15.1; Lightning 16.4 12.7 10.9 12.4 11.9 13.9";

        private static Dictionary<string, List<double>> Times(string text, double slower = 0) => text.Split(';').Select(part => part.Trim().Split(' ')).ToDictionary(
            words => words[0], words => words.Skip(1).Select(word => double.Parse(word, CultureInfo.InvariantCulture) + slower).ToList());

        private static bool InTime(string own, string more, double slower)
        {
            T.Check(FloorRule.Longer(Times(own), Times(more, slower), out double longer, out double unsure), "there is something to compare");
            return FloorRule.InTime(longer, unsure);
        }

        [Test]
        private static void TheRecordedFloorsAreInTimeAndSlowOnesAreNot()
        {
            T.Check(InTime(Own, Own, 0), "12 rooms against themselves");
            T.Check(InTime(Own, More, 0), "13 rooms as recorded");
            T.Check(!InTime(Own, More, 2.5), "2.5 s slower still");
            T.Check(!InTime(Own, Own, 3), "3 s slower than the game's own");
        }

        [Test]
        private static void OneFloorInFifteenBegunAnewIsTheUsual()
        {
            // begun anew and floors, with 13 rooms and with 12, in the four plays
            foreach (var play in new[] { new[] { 2, 42, 1, 42 }, new[] { 3, 38, 3, 39 }, new[] { 4, 36, 0, 37 }, new[] { 1, 36, 6, 36 } })
            {
                T.Check(play[0] <= FloorRule.AnewByChance(play[1], play[2], play[3]), $"13 rooms: {play[0]} of {play[1]}");
                T.Check(play[2] <= FloorRule.AnewByChance(play[3], 0, play[3]), $"12 rooms: {play[2]} of {play[3]}");
            }
            T.Equal(7, FloorRule.AnewByChance(36, 2, 36), "of 36");
            T.Check(FloorRule.AnewByChance(36, 9, 36) > 9, "on a computer that is slow for both there may be more");
        }

        // Reckoned anew here with its own dice, so the rule is not asked about itself.
        [Test]
        private static void ChanceIsRedInLessThanOneOfTwoHundred()
        {
            T.Check(RedOf(FloorRule.UsualRate, 20000) < FloorRule.Chance, "the usual rate");
            double three = RedOf(3 * FloorRule.UsualRate, 4000), four = RedOf(4 * FloorRule.UsualRate, 4000);
            T.Check(three > 0.3 && four > 0.65, $"three times as many is found in {three:P0}, four times in {four:P0} of the plays");
        }

        private static double RedOf(double rate, int plays)
        {
            var dice = new Random(7);
            int bound = FloorRule.AnewByChance(36, 0, 36), red = 0;
            for (int play = 0; play < plays; play++)
            {
                int anew = 0;
                for (int floor = 0; floor < 36; floor++) if (dice.NextDouble() < rate) anew++;
                if (anew > bound) red++;
            }
            return (double)red / plays;
        }
    }
}

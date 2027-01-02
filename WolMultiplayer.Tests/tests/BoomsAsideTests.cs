// AutoTest/BoomsAside.cs: how much further aside the first Sonic Booms of a friend's copy came (step-ways)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class BoomsAsideTests
    {
        // step-ways 2027-01-02_09-20-46, ways-UseSonicBoom-guest: what the player's own screen and the copy's showed, from the recordings.
        private static readonly string[][] Casts =
        {
            new[] { "3.19 2.65 2.22 1.74 0.00", "2.98 2.54 2.10 1.63 0.00" },
            new[] { "2.92 2.59 2.49 1.99 0.00", "2.92 2.59 2.49 1.99 0.00" },
            new[] { "3.26 2.83 2.31 1.85 0.00", "3.05 2.70 2.18 1.72 0.00" },
            new[] { "3.07 2.65 2.07 1.68 0.00", "2.89 2.63 2.06 1.67 0.00" },
            new[] { "2.97 2.64 2.40 2.07 0.00", "3.07 2.66 2.43 2.12 0.00" },
            new[] { "3.13 2.82 2.16 1.67 0.00", "2.94 2.61 2.05 1.57 0.00" },
            new[] { "3.22 2.53 2.17 1.85 0.00", "3.05 2.53 2.17 1.83 0.00" },
            new[] { "3.22 2.66 2.21 1.65 0.00", "3.21 2.49 2.20 1.64 0.00" },
            new[] { "2.94 2.56 2.12 1.75 0.00", "2.79 2.40 2.10 1.72 0.00" },
        };

        private static string Later(string copys, float by, int throws) => string.Join(" ", copys.Split(' ')
            .Select((one, i) => (float.Parse(one, CultureInfo.InvariantCulture) + (i < throws ? by : 0f)).ToString("F2", CultureInfo.InvariantCulture)).ToArray());

        private static string Judged(int rate, float by = 0f, int throws = 4)
        {
            var asides = new BoomsAside();
            foreach (var cast in Casts) T.Check(asides.Add(cast[0], Later(cast[1], by, throws)), "a throw came before the turn");
            return asides.Wrong(rate);
        }

        [Test]
        private static void APictureMoreBetweenTwoThrowsIsNoLateTurn()
        {
            var first = Casts.Select(cast => float.Parse(cast[1].Split(' ')[0], CultureInfo.InvariantCulture) - float.Parse(cast[0].Split(' ')[0], CultureInfo.InvariantCulture)).OrderBy(one => one).ToArray();
            T.Check(Math.Abs(first[4]) > 0.13f, "the first throw, by which it was judged before, is too far aside");
            T.Equal("", Judged(60), "the last throw before the turn is not");
        }

        [Test]
        private static void ACopyThatTurnsTooLateOrTooEarlyIsSeen()
        {
            T.Check(Judged(60, 0.3f) != "", "1.5 pictures late at 60, as before BOOMAIM");
            T.Check(Judged(60, 0.2f) != "", "one picture late at 60");
            T.Check(Judged(60, -0.2f) != "", "one picture early at 60");
            T.Check(Judged(120, 0.2f) != "", "two pictures late at 120");
            T.Check(Judged(60, -0.3f, 1) != "", "only the first booms, by more than a picture");
            T.Equal("", Judged(-1), "no rate is named: as at 60");
        }

        [Test]
        private static void OnlyAThrowBeforeTheTurnCounts()
        {
            var asides = new BoomsAside();
            T.Check(!asides.Add("3.00 - - - -", "3.00 - - - -"), "no told throw came");
            T.Check(!asides.Add("3.00 0.00 0.00 0.00 0.00", "3.00 0.00 0.00 0.00 0.00"), "all told ones came after the turn");
            T.Check(!asides.Add("", "3.00 2.00 1.00 - -"), "a screen said nothing");
            T.Check(!asides.Add("3.00 2.40 1.80 1.20 -", "3.00 2.40 1.80 - -"), "the copy did not throw it");
            T.Equal(0, asides.Count, "none of them counts");
            T.Equal("no cast was seen", asides.Wrong(60), "and nothing was proven");
            T.Check(asides.Add("3.00 2.40 1.80 0.00 -", "3.00 2.40 1.75 0.00 -"), "the third is the last before the turn");
            T.Check(asides.Said.Contains("before the turn further aside by -0.05,"), asides.Said);
        }

        [Test]
        private static void TheMiddleBoomOfEachThrowIsSaid()
        {
            KeyValuePair<int, float> Boom(int number, float way) => new KeyValuePair<int, float>(number, way);
            T.Equal("3.10 - 2.00 - -", BoomsAside.Write(new[] { Boom(1, 3f), Boom(1, 3.2f), Boom(1, 3.1f), Boom(3, 2f), Boom(6, 9f) }), "a throw that did not come has its place");
        }
    }
}

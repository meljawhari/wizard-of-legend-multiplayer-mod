using System;
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class CrowdRuleTests
    {
        private const double Spread = 0.99; // of twelve enemies' cost over that of eight, from play to play (seven plays until 2027-01-02, two long turns of each number)

        [Test]
        private static void TheMedianRoundCounts()
        {
            var few = new[] { 6.0, 6, 6, 6, 6 };
            T.Check(!CrowdRule.CostsTooMuch(few, new[] { 6.3, 6.2, 15, 14, 6.1 }), "two rounds that something else has hit");
            T.Check(CrowdRule.CostsTooMuch(few, new[] { 7.2, 7.1, 7.3, 6.1, 7.2 }), "1.2 ms more in most");
            T.Check(!CrowdRule.CostsTooMuch(few, new[] { 6.9, 6.9, 6.9, 6.9, 6.9 }), "under 1 ms");
            T.Check(!CrowdRule.CostsTooMuch(few.Select(ms => 2 * ms).ToList(), new[] { 13.1, 13.1, 13.1, 13.1, 13.1 }), "under a tenth");
            T.Check(Math.Abs(CrowdRule.Median(new[] { 4.0, 1, 3, 2 }) - 2.5) < 1e-9, "the middle of four");
        }

        // Each round as far from the truth as a whole play was before, which is more than is to be expected.
        [Test]
        private static void ChanceIsSeldomRedAndASlowdownIsFound()
        {
            T.Check(Red(0.3) < 0.03, $"0.3 ms more is red in {Red(0.3):P1}");
            T.Check(Red(1.5) > 0.9, $"1.5 ms more is red in {Red(1.5):P1}");
            T.Check(Red(2) > 0.98, $"2 ms more is red in {Red(2):P1}");
        }

        private static double Red(double more)
        {
            const int Plays = 5000, Rounds = 12;
            var dice = new Random(11);
            double Off() => Spread * Math.Sqrt(-2 * Math.Log(1 - dice.NextDouble())) * Math.Cos(2 * Math.PI * dice.NextDouble());
            var few = Enumerable.Repeat(6.0, Rounds).ToList();
            return Enumerable.Range(0, Plays).Count(_ => CrowdRule.CostsTooMuch(few, few.Select(ms => ms + more + Off()).ToList())) / (double)Plays;
        }
    }
}

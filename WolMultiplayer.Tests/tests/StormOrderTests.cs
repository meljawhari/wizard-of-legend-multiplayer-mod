using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class StormOrderTests
    {
        private static readonly int[] All = Enumerable.Range(0, 24).Where(n => n >= StormOrder.Ways || n % 2 == 0).ToArray();

        // moments-random-refused 2026-12-28_15-34-31, 70 to 74 s: a wall hid one cloud from one screen, and every strike after it was another one.
        [Test]
        private static void ACloudThatIsMissingChangesNoOther()
        {
            for (int seed = 1; seed <= 50; seed++)
            {
                var all = StormOrder.Of(seed, All);
                T.Equal(18, all.Distinct().Count(), "all of them");
                T.Check(all.SequenceEqual(StormOrder.Of(seed, All.Reverse())), "in whatever order they came");
                foreach (int gone in All)
                    T.Check(all.Where(n => n != gone).SequenceEqual(StormOrder.Of(seed, All.Where(n => n != gone))), $"seed {seed}, without {gone}");
            }
            for (int way = 0; way < StormOrder.Ways; way++)
                T.Check(StormOrder.FarWayOf(StormOrder.NumberOf(way, true)) == way && StormOrder.FarWayOf(StormOrder.NumberOf(way, false)) == -1, "which way a cloud far off has");
            T.Check(!StormOrder.Of(1, All).SequenceEqual(StormOrder.Of(2, All)), "another storm, another order");
        }

        // The host's word comes when some have been struck.
        [Test]
        private static void ACloudThatIsAddedLaterComesInItsTurn()
        {
            foreach (int struck in new[] { 0, 3, 17 })
                foreach (int late in All)
                {
                    var left = StormOrder.Of(7, All.Where(n => n != late)).Skip(struck).ToList();
                    left.Insert(StormOrder.PlaceFor(7, late, left), late);
                    var wanted = StormOrder.Of(7, left);
                    T.Check(left.SequenceEqual(wanted), $"{late} after {struck}: {string.Join(" ", left)}");
                }
        }

        [Test]
        private static void SomeStrikesComeInTwos()
        {
            int twos = Enumerable.Range(0, 1000).Count(n => StormOrder.Twice(3, n));
            T.Check(twos > 400 && twos < 600, $"{twos} of 1000, the game: half");
        }
    }
}

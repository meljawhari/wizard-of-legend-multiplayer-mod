// Network/LatePlatinum.cs and Network/OwedBuilds.cs: what comes for somebody who is not quite there.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LateArrivalTests
    {
        // The steps of the game: a save writes the balance of the wallet over the one in memory, a wizard's start opens a wallet with the one in memory.
        [Test]
        private static void PlatinumFoundWhileALevelLoadsCountsOnce()
        {
            const int most = 999;
            foreach (bool savedBetween in new[] { false, true })
            {
                int saved = 40, wallet = 40;
                saved = LatePlatinum.With(saved, 7, most);
                wallet = LatePlatinum.With(wallet, 7, most);
                if (savedBetween) saved = wallet;
                T.Equal(47, saved, "in the save before the wizard stands");
                wallet = saved;
                T.Equal(47, wallet, "and in the wallet that the wizard's start opens");
            }
            T.Equal(most, LatePlatinum.With(990, 30, most), "no more than a wallet holds");
            T.Equal(most, LatePlatinum.With(990, int.MaxValue, most), "nor by a sum that is not possible");
            T.Equal(40, LatePlatinum.With(40, -5, most), "nobody takes any away");
            T.Equal(1200, LatePlatinum.With(1200, 5, most), "nor does a save lose any that has more");
        }

        [Test]
        private static void ARandomBuildStaysOwedToWhoComesBack()
        {
            var builds = new OwedBuilds(4);
            builds.GivenOut(1, here: true);
            T.Check(builds.Awaits(1), "its roll is awaited");
            builds.Left(1, relicCame: false);
            T.Check(!builds.Awaits(1), "not while it is away");
            T.Check(builds.Back(1, inForce: true) && builds.Awaits(1), "it rolls after the return");
            builds.Left(1, relicCame: false);
            T.Check(builds.Back(1, inForce: true), "also if it was cut off again before that");
            builds.Done(1);
            T.Check(!builds.Awaits(1) && !builds.Back(1, inForce: true), "once");

            builds.GivenOut(1, here: false);
            T.Check(!builds.Awaits(1) && builds.Back(1, inForce: true), "it was away as the builds were given out");
            builds.Left(1, relicCame: true);
            T.Check(builds.Awaits(1), "the roll had come: its wizard gets that one");
        }

        [Test]
        private static void ANewcomerIsOwedNoBuild()
        {
            var builds = new OwedBuilds(4);
            builds.GivenOut(1, here: true);
            builds.Left(1, relicCame: false);
            builds.Forget(1);
            T.Check(!builds.Back(1, inForce: true), "the place was free in between");
            builds.GivenOut(1, here: false);
            T.Check(!builds.Back(1, inForce: false) && !builds.Back(1, inForce: true), "the run with random builds is over");
            T.Check(!builds.Back(2, inForce: true), "somebody who was there all the time");
        }
    }
}

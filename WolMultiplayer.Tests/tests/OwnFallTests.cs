// Network/OwnFall.cs: a guest's own wizard falls when only the host's did.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class OwnFallTests
    {
        private static int Falls(OwnFall fall, float from, float to, bool host, bool own, bool returns = false)
        {
            int count = 0;
            for (float t = from; t < to; t += 1f / 60f) if (fall.Due(host, own, returns, t)) count++;
            return count;
        }

        [Test]
        private static void TheHostsPlaceCountsForOneFall()
        {
            var place = new HostsPlace();
            T.Check(!place.Take(1f, out _, out _), "no word yet");
            place.Hear(new RoomPull { Slot = 1, X = 3f, Y = -4f }, 5f);
            T.Check(place.Take(5.5f, out float x, out float y) && x == 3f && y == -4f, "the wizard falls after the word");
            T.Check(!place.Take(5.6f, out _, out _), "the next fall needs its own");
            place.Hear(new RoomPull { X = 1f }, 10f);
            place.Hear(new RoomPull { X = 2f }, 11f);
            T.Check(place.Take(11f, out x, out _) && x == 2f, "the newest");
            place.Hear(new RoomPull(), 20f);
            T.Check(!place.Take(20f + HostsPlace.KeptSec, out _, out _), "of a fall that this screen never showed");
            place.Hear(new RoomPull(), 30f);
            place.Forget();
            T.Check(!place.Take(30f, out _, out _), "of another arena");
        }

        [Test]
        private static void AFallThatTheHostAskedForBeginsAtItsPlace()
        {
            T.Check(OwnFall.BeginsAtTheHosts(own: false, asked: false, hostFalls: true, placeKnown: true), "a friend's wizard: its dash ran on until the fall began");
            T.Check(!OwnFall.BeginsAtTheHosts(false, false, hostFalls: false, placeKnown: true), "it lands in a pit before the news: the place is an older one");
            T.Check(!OwnFall.BeginsAtTheHosts(false, false, true, placeKnown: false), "no news of a place");

            var own = new OwnFall(0f);
            T.Check(!OwnFall.BeginsAtTheHosts(true, own.IsAsked, true, true), "the own wizard fell by itself");
            T.Check(own.Due(true, false, false, 5f) && own.IsAsked, "the host's fell, and this one did not");
            T.Check(OwnFall.BeginsAtTheHosts(true, own.IsAsked, true, true), "the own wizard, for the host");
            own.Due(true, true, false, 5.02f);
            T.Check(!own.IsAsked, "that fall has begun: the next one is another");
            own.Due(false, false, false, 7f);
            own.Due(false, true, false, 7.5f);
            T.Check(!OwnFall.BeginsAtTheHosts(true, own.IsAsked, true, true), "it falls ahead of the host's");
        }

        // memory-floors 2027-01-01_07-35-41, 104.4 s, and 06-59-36, 48.2 s
        [Test]
        private static void WhoIsKilledInItsFallFallsOnceMoreAndDoesNotFlyOut()
        {
            T.Check(OwnFall.BeginsAnew("Fall") && OwnFall.BeginsAnew("TeleToLoc"), "still in it, or on its way out ahead of the host's");
            foreach (string state in new[] { "Idle", "Dead", "Hurt" }) T.Check(!OwnFall.BeginsAnew(state), state + ": that one falls with the news of the fall, or not at all");
            T.Check(OwnFall.WaitsInThePit(isDown: true, health: 0), "its death is on its way");
            T.Check(!OwnFall.WaitsInThePit(true, 1), "it lives, or somebody has saved it");
            T.Check(!OwnFall.WaitsInThePit(false, 0), "it still falls, and that is shown to the end");
        }

        [Test]
        private static void ACopyFallsWithTheNews()
        {
            var copy = new OwnFall(0f);
            T.Check(!copy.Due(false, false, false, 5f), "the host's wizard stands");
            T.Check(copy.Due(true, false, false, 6f), "with the first news");
            T.Equal(0, Falls(copy, 6.1f, 8f, true, true), "once");
            T.Equal(0, Falls(copy, 8f, 9f, false, false), "over");
            T.Check(!copy.Due(true, true, false, 10f), "it fell by itself");
            T.Equal(0, Falls(copy, 10.1f, 11.5f, true, false), "and is up before the news is over");
        }

        [Test]
        private static void OnlyAFallThatWasMissedIsDue()
        {
            var fall = new OwnFall();
            T.Equal(0, Falls(fall, 10f, 10f + OwnFall.Grace * 0.8f, true, false), "within the grace");
            T.Equal(1, Falls(fall, 10f + OwnFall.Grace * 0.8f, 12f, true, false), "once, while the host's lies in the pit");
            T.Equal(0, Falls(fall, 12f, 13f, false, false), "over");
            T.Equal(1, Falls(fall, 13f, 14f, true, false), "the next one");

            // The own wizard fell first, is back up, and the host's news of the same fall goes on for a while.
            fall = new OwnFall();
            T.Equal(0, Falls(fall, 20f, 22f, false, true), "own fall, no news yet");
            T.Equal(0, Falls(fall, 22f, 22.3f, true, false), "the host's news lags");

            // The own wizard falls shortly after the host's news came.
            fall = new OwnFall();
            T.Equal(0, Falls(fall, 30f, 30.04f, true, false), "waiting");
            T.Equal(0, Falls(fall, 30.04f, 32f, true, true), "it fell by itself");
            T.Equal(0, Falls(fall, 32f, 32.5f, true, false), "the same fall of the host still");
        }

        // The times of fall-cast 2026-12-27_17-29-49_L3: the host's wizard fell again 0.7 s after it was back, and the guest's,
        // back 0.4 s later than that, stayed up through the whole second fall.
        // relics-duel-4 2026-12-28_01-23-27, 144.5 s: thrown beside the pit here and into it on the host, the wizard stood for 0.1 s before it fell too.
        [Test]
        private static void OneThatStandsBesideThePitFallsWithTheNews()
        {
            var fall = new OwnFall();
            T.Check(!fall.Due(false, false, false, 10f, true), "nobody falls");
            T.Check(!fall.Due(true, false, false, 10.01f), "in a stun it can still fall by itself");
            T.Check(fall.Due(true, false, false, 10.02f, true), "it stands: at once");
            T.Check(!fall.Due(true, false, false, 10.03f, true), "once");
            fall = new OwnFall();
            fall.Due(false, true, false, 20f);
            fall.Due(false, false, true, 20.3f);
            T.Check(!fall.Due(true, false, false, 20.4f, true), "it fell first, and the news of the host's comes when it is back");
        }

        [Test]
        private static void EachFallOfTheHostNeedsOneHere()
        {
            foreach (float grace in new[] { OwnFall.Grace, 0f })
            {
                var fall = new OwnFall(grace);
                T.Equal(1, Falls(fall, 26.5f, 26.8f, true, false), "the first");
                T.Equal(0, Falls(fall, 26.8f, 27.85f, true, true), "falls because of it");
                T.Equal(0, Falls(fall, 27.85f, 28.15f, false, true), "a little longer than the host's");
                T.Equal(0, Falls(fall, 28.15f, 28.35f, false, false, returns: true), "on its way back");
                T.Equal(0, Falls(fall, 28.35f, 28.73f, false, false), "stands");
                T.Equal(1, Falls(fall, 28.73f, 30f, true, false), "the second");
            }
        }

        [Test]
        private static void ASecondFallWaitsForTheEndOfTheFirst()
        {
            var fall = new OwnFall();
            T.Equal(1, Falls(fall, 10f, 10.1f, true, false), "the first");
            T.Equal(0, Falls(fall, 10.1f, 11.3f, true, true), "here");
            T.Equal(0, Falls(fall, 11.3f, 11.5f, false, true), "the host's is back");
            T.Equal(0, Falls(fall, 11.5f, 11.8f, true, true), "and falls again, while this one still falls");
            T.Equal(0, Falls(fall, 11.8f, 12f, true, false, returns: true), "or flies back");
            T.Equal(1, Falls(fall, 12f, 12.8f, true, false), "then it falls too");
        }

        // A long way: the own wizard falls twice by itself, each time 0.3 s before the news.
        [Test]
        private static void TwoOwnFallsAnswerTwo()
        {
            var fall = new OwnFall();
            T.Equal(0, Falls(fall, 10f, 10.3f, false, true) + Falls(fall, 10.3f, 11.35f, true, true)
                + Falls(fall, 11.35f, 11.55f, true, false, returns: true), "the first");
            T.Equal(0, Falls(fall, 11.55f, 11.6f, true, false), "back before the host's is");
            T.Equal(0, Falls(fall, 11.6f, 11.65f, true, true), "falls again, and the news is still of the first");
            T.Equal(0, Falls(fall, 11.65f, 11.9f, false, true) + Falls(fall, 11.9f, 12.95f, true, true)
                + Falls(fall, 12.95f, 13.2f, true, false), "the second");
        }

        // Only the guest's fell, the host's news stood it up again, and then the host's fell in earnest.
        [Test]
        private static void AFallThatWasTakenBackAnswersNone()
        {
            var fall = new OwnFall();
            T.Equal(0, Falls(fall, 10f, 10.4f, false, true), "falls here only");
            fall.Undone();
            T.Equal(0, Falls(fall, 10.4f, 10.6f, false, false), "stands");
            T.Equal(1, Falls(fall, 10.6f, 11.5f, true, false), "the host's");
        }

        // moments-random-fight 2026-12-29_14-46-28, 261.7 s: the signature was pressed in the frame in which the wizard was told to fall.
        [Test]
        private static void AFallThatAPressTookThePlaceOfIsAskedForAgain()
        {
            foreach (float grace in new[] { OwnFall.Grace, 0f })
            {
                var fall = new OwnFall(grace);
                T.Check(!fall.WasLost(true, false, false, 9f), "nothing was asked for");
                T.Equal(1, Falls(fall, 10f, 10.1f, true, false), "asked");
                T.Check(!fall.WasLost(true, false, false, 10.06f), "it has not had the time");
                T.Check(fall.WasLost(true, false, false, 10.2f), "it casts instead");
                T.Check(!fall.WasLost(true, false, false, 10.21f), "asked again just now");
                T.Check(!fall.WasLost(false, false, false, 10.4f), "the host's is out of the pit");
                T.Equal(0, Falls(fall, 10.4f, 10.6f, true, true), "it falls");
                T.Check(!fall.WasLost(true, false, false, 11f), "it has fallen, and the news is still of that one");
            }
        }

        // It was asked to fall and could not. The next fall by itself is no answer to that.
        [Test]
        private static void ARequestLastsAsLongAsTheHostsFall()
        {
            var fall = new OwnFall();
            T.Equal(1, Falls(fall, 10f, 11f, true, false), "asked");
            T.Equal(0, Falls(fall, 11f, 12f, false, false), "over");
            T.Equal(0, Falls(fall, 12f, 12.2f, false, true) + Falls(fall, 12.2f, 13.3f, true, true) + Falls(fall, 13.3f, 13.5f, true, false), "by itself");
        }
    }
}

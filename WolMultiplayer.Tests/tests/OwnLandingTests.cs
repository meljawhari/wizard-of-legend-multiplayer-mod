// Network/OwnLanding.cs
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class OwnLandingTests
    {
        [Test]
        private static void TheHostsPlaceDoesNotCountUntilItIsBackToo()
        {
            var landing = new OwnLanding();
            T.Check(!landing.HostsPlaceIsOld(false, false, 1f), "nobody fell");
            landing.Landed(1f, 20);
            T.Check(landing.HostsPlaceIsOld(false, false, 1f) && landing.HostsPlaceIsOld(false, false, 1.2f), "the host's is on its way");
            T.Check(!landing.HostsPlaceIsOld(false, true, 1.21f), "it is back");
            T.Check(!landing.HostsPlaceIsOld(false, false, 1.22f), "and what comes after counts again");
        }

        // Put at the host's place while it still falls, it flies back to the pit: the game looks where its friends are when the fall ends.
        [Test]
        private static void AFallIsOverWhenItHasLanded()
        {
            foreach (string state in new[] { "Fall", "TeleToLoc" }) T.Check(OwnLanding.IsOnItsWay(state), state);
            foreach (string state in new[] { "Idle", "Run", "Dead", "Hurt", "Dash" }) T.Check(!OwnLanding.IsOnItsWay(state), state);
        }

        [Test]
        private static void NorWhileTheOwnOneFlies()
        {
            var landing = new OwnLanding();
            T.Check(landing.HostsPlaceIsOld(true, false, 1f), "the host's still lies in the pit");
            T.Check(landing.HostsPlaceIsOld(true, true, 1f), "or has not fallen at all");
            landing.Landed(1.2f, 20);
            T.Check(landing.HostsPlaceIsOld(false, false, 1.21f) && !landing.HostsPlaceIsOld(false, true, 1.4f), "then as after every landing");
        }

        [Test]
        private static void ItIsNotWaitedForLongerThanAFlightAndTheRoundTrip()
        {
            var landing = new OwnLanding();
            landing.Landed(1f, 200);
            T.Check(landing.HostsPlaceIsOld(false, false, 1.44f), "a round trip of 200 ms");
            T.Check(!landing.HostsPlaceIsOld(false, false, 1.46f), "the host has it somewhere else");
            landing.Landed(2f, -1);
            T.Check(landing.HostsPlaceIsOld(false, false, 2.2f) && !landing.HostsPlaceIsOld(false, false, 2.26f), "the round trip is not known yet");
        }
    }
}

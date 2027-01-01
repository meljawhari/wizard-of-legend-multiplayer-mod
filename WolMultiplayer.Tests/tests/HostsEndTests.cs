using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class HostsEndTests
    {
        [Test]
        private static void ItWaitsForTheHostButNotForGood()
        {
            var end = new HostsEnd(4);
            T.Equal(true, end.Waits(1, 10f), "it is over here, the host has said nothing yet");
            T.Equal(true, end.Waits(1, 12.1f), "two seconds more on the host");
            T.Equal(false, end.Waits(1, 10f + HostsEnd.WaitSec), "the word never came");
            T.Equal(true, end.Waits(2, 13f), "another wizard's has a time of its own");
        }

        [Test]
        private static void ABlowBeginsTheWaitAnew()
        {
            var end = new HostsEnd(4);
            end.Waits(1, 10f);
            end.GoesOn(1);
            T.Equal(true, end.Waits(1, 14f), "a second end is a new one");
            end.Clear();
            T.Equal(true, end.Waits(1, 40f), "nothing is left of another session");
        }
    }
}

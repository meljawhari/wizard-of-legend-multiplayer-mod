// The host's news of a friend's health can be here before the outfit that makes room for it.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class MoreHealthSoonTests
    {
        [Test]
        private static void HealthWaitsForTheRoomThatAnOutfitMakes()
        {
            var more = new MoreHealthSoon();
            T.Check(!more.Waits(498, 500, 10f), "it fits");
            T.Check(more.Waits(550, 500, 10.01f) && more.Waits(550, 500, 10.15f), "the outfit is still on its way, also through a long picture");
            T.Check(!more.Waits(550, 550, 10.16f), "it is on");
            T.Check(more.Waits(600, 550, 20f), "the next one waits by a clock of its own");
            T.Check(more.Waits(600, 550, 20f + MoreHealthSoon.LongestSec - 0.01f) && !more.Waits(600, 550, 20f + MoreHealthSoon.LongestSec), "not for ever");
            T.Check(!more.Waits(600, 550, 21f), "and it does not begin to wait again");
            T.Check(!more.Waits(0, 550, 21.1f), "a death never waits");
        }
    }
}

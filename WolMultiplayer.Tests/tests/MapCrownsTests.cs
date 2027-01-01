// Network/MapCrowns.cs: who has the crown on the map of the loading screen.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class MapCrownsTests
    {
        [Test]
        private static void TheGameComparesTheFirstTwoOnly()
        {
            T.Check(MapCrowns.GameKnows(new[] { 0, 1 }, 2), "the two that the game knows");
            T.Check(MapCrowns.GameKnows(new[] { 0 }, 2), "one alone");
            T.Check(!MapCrowns.GameKnows(new[] { 0, 1, 2 }, 2), "three");
            T.Check(!MapCrowns.GameKnows(new[] { 0, 2 }, 2), "two, after the second of three has left: the host always had the crown");
            T.Check(!MapCrowns.GameKnows(new[] { 0, 3 }, 2), "the same with the fourth");
        }
    }
}

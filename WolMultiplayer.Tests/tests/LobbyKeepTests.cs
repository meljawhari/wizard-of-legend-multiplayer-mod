using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LobbyKeepTests
    {
        [Test]
        private static void WhoeverLeftOnPurposeIsOutWithinASecond()
        {
            var keep = new LobbyKeep();
            T.Equal(false, keep.IsOver(true, false, 0), "in the session");
            T.Equal(false, keep.IsOver(false, false, 5000), "the goodbye is still on its way");
            T.Equal(false, keep.IsOver(false, false, 5000 + LobbyKeep.GoodbyeMs - 1), "a moment before");
            T.Equal(true, keep.IsOver(false, false, 5000 + LobbyKeep.GoodbyeMs), "now it goes");
        }

        [Test]
        private static void WhoeverDialsAgainStaysAsLongAsItTries()
        {
            var keep = new LobbyKeep();
            for (long now = 0; now <= 300000; now += 1000)
                T.Equal(false, keep.IsOver(now % 2000 == 0, true, now), "on the way back, dialling or between two tries");
            T.Equal(false, keep.IsOver(false, false, 300500), "it has just given up");
            T.Equal(true, keep.IsOver(false, false, 300500 + LobbyKeep.GoodbyeMs), "and goes");
        }

        [Test]
        private static void ANewSessionInThatSecondKeepsIt()
        {
            var keep = new LobbyKeep();
            T.Equal(false, keep.IsOver(false, false, 100), "left");
            T.Equal(false, keep.IsOver(true, false, 600), "the same invite again");
            T.Equal(false, keep.IsOver(false, false, 1200), "left again: the second counts anew");
            T.Equal(true, keep.IsOver(false, false, 1200 + LobbyKeep.GoodbyeMs), "gone");
        }
    }
}

// Network/PortalNews.cs: the host's wizards went into a portal.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class PortalNewsTests
    {
        [Test]
        private static void NewsOnTheFloorIsLookedForAtOnceAndNotForLong()
        {
            var news = new PortalNews();
            T.Equal(PortalNews.Step.Nothing, news.Next(false, false, 1f), "none");
            news.Hear(false, 1f);
            T.Equal(PortalNews.Step.Look, news.Next(false, false, 1f), "at once");
            T.Check(!news.GivesUp(1.4f) && news.GivesUp(1.6f), "the portal can open a moment later");
            T.Equal(PortalNews.Step.Drop, news.Next(true, false, 1.1f), "the floor is left: the next one has its own portals");
            news.Forget();
            T.Equal(PortalNews.Step.Nothing, news.Next(false, false, 1.2f), "done");
        }

        // relics-floors-1 2026-12-28_02-01-40, 55.4 s: a portal stood where the wizards arrive. The host's game was a frame ahead, and the
        // guest, still loading, threw the news away: its wizards were elsewhere without the fade.
        [Test]
        private static void NewsDuringALoadIsAboutTheNewFloor()
        {
            var news = new PortalNews();
            news.Hear(true, 1f);
            T.Equal(PortalNews.Step.Wait, news.Next(true, false, 1.7f), "not there yet");
            T.Equal(PortalNews.Step.Look, news.Next(false, false, 1.8f), "arrived");
            T.Check(!news.GivesUp(2.1f) && news.GivesUp(2.3f), "the time to look begins with the arrival");
            T.Equal(PortalNews.Step.Drop, news.Next(true, true, 1.5f), "the host has left that floor too");
            T.Equal(PortalNews.Step.Drop, news.Next(true, false, 3.1f), "too long ago");
        }
    }
}

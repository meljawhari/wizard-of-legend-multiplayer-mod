using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ArrivalPortalTests
    {
        [Test]
        private static void ThePortalComesWhenBothHaveHappened()
        {
            var news = new ArrivalPortal();
            T.Check(!news.Called(10f, out _, out _), "the strip here alone: no portal yet");
            T.Check(news.Moved(1f, 2f, 10.4f), "the host's wizard arrives: now");
            T.Check(!news.Moved(3f, 4f, 10.6f), "another move of the host: none, the strip was answered");

            news = new ArrivalPortal();
            T.Check(!news.Moved(1f, 2f, 10f), "the host's move alone: none");
            T.Check(news.Called(10.3f, out float x, out float y) && x == 1f && y == 2f, "the strip here after it: at the host's place");
            T.Check(!news.Called(10.4f, out _, out _), "once");
        }

        // The host's wizard crossed the strip itself, so its portal stayed owed, and the next move of it for another reason got one.
        [Test]
        private static void WhoCrossedTheStripOnTheHostGetsNone()
        {
            var crossed = new ArrivalPortal();
            crossed.Called(10f, out _, out _);
            crossed.AnotherCame(10.1f);
            T.Check(!crossed.Moved(2f, -4f, 14.6f), "the others have come long ago");

            var called = new ArrivalPortal();
            called.Called(10f, out _, out _);
            called.AnotherCame(12f);
            T.Check(called.Moved(1f, 2f, 12.1f), "a third wizard, called in the same moment as the second");
            T.Check(new ArrivalPortal().Moved(1f, 2f, 0.1f) == false, "nobody called");
        }

        [Test]
        private static void OldNewsGetsNoPortal()
        {
            var news = new ArrivalPortal();
            news.Moved(1f, 2f, 10f);
            T.Check(!news.Called(10f + ArrivalPortal.SoonSec + 0.1f, out _, out _), "a move from long before the strip");
            T.Check(!news.Moved(1f, 2f, 30f), "a move long after it");
        }
    }
}

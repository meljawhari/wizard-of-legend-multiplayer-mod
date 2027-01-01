// The portal of a wizard that comes back from a pit opens on a guest only if it did on the host (PitReturn).
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class CameDownTests
    {
        [Test]
        private static void ThePortalOpensOnceInEitherOrder()
        {
            var down = new CameDown();
            T.Check(!down.Told(0, 10f, out _, out _) && down.Lands(0, 1f, 2f, 10.1f), "the host was first");
            T.Check(!down.Lands(0, 3f, 4f, 20f) && down.Told(0, 20.05f, out float x, out float y) && x == 3f && y == 4f, "this screen was first: where it came down here");
            T.Check(!down.Told(0, 20.06f, out _, out _), "once");
        }

        // fault-jitter-50 2026-12-31_09-27-44, 29.4 s, and relics-4 2026-12-31_09-15-22, 136.1 s.
        [Test]
        private static void OneThatIsStruckOutOfItsFlightOpensNone()
        {
            var down = new CameDown();
            T.Check(!down.Lands(0, 1f, 2f, 10f), "it came down here, and the host says nothing");
            down.Flies();
            T.Check(!down.Told(0, 10.9f, out _, out _) && down.Lands(0, 5f, 6f, 10.95f), "the word of the next flight is not for the last one");
            T.Check(!down.Lands(0, 1f, 2f, 20f) && !down.Told(0, 20f + CameDown.LateSec + 0.01f, out _, out _), "too late for that one");
            T.Check(!down.Lands(0, 1f, 2f, 21.2f + CameDown.SoonSec), "an old word does not count");
        }

        // A room pulls a wizard that has just come back from a pit, or pulls it twice, and a blow has struck the host's out of one of the two flights.
        [Test]
        private static void AWordIsForItsOwnLandingOnly()
        {
            var down = new CameDown();
            T.Check(!down.Lands(0, 1f, 2f, 10f) && !down.Told(7, 10.25f, out _, out _), "the host's was struck out of the first: this word is the room's");
            down.Flies();
            T.Check(down.Lands(7, 5f, 6f, 10.3f), "for which it is kept");
            T.Check(!down.Told(0, 20f, out _, out _) && !down.Lands(8, 5f, 6f, 20.25f), "a word of the pit opens none in the room");
            T.Check(!down.Lands(9, 5f, 6f, 30f) && !down.Told(8, 30.2f, out _, out _) && down.Told(9, 30.3f, out float x, out _) && x == 5f, "nor one of the pull before, to the same place");
        }
    }
}

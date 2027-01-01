using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    // A test's key goes down in one frame, as Unity's do, and whoever asks once in a frame sees it, wherever in the frame it was pressed.
    internal static class KeyPressTests
    {
        [Test]
        private static void PressedBeforeTheModAsksItIsSeenInThatFrameOnly()
        {
            var key = new KeyPress(100);
            T.Check(key.WentDownIn(100), "not in its own frame");
            T.Check(key.WentDownIn(100), "a second question in the same frame");
            T.Check(!key.WentDownIn(101) && !key.WentDownIn(102), "twice");
        }

        // The scripted input comes last in a frame. The wheel of expressions did not open once in 14 tries (moments-random-menus 2026-12-29_20-43-32).
        [Test]
        private static void PressedAfterTheModHasAskedItIsSeenInTheNextFrameOnly()
        {
            var key = new KeyPress(100);
            T.Check(key.WentDownIn(101), "not in the next frame");
            T.Check(key.WentDownIn(101), "a second question in the same frame");
            T.Check(!key.WentDownIn(102), "twice");
        }

        [Test]
        private static void HeldForLongItDoesNotGoDownAgain()
        {
            var key = new KeyPress(100);
            T.Check(!key.WentDownIn(102) && !key.WentDownIn(103), "nobody asked in time: it is held, not pressed");
        }
    }
}

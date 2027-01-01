// Network/FarEnds.cs
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class FarEndsTests
    {
        private static bool Over(FarEnds ends, int shot, bool met, float x, float y, float now) => ends.Over(shot, met, ref x, ref y, now);

        // moments-random-versus 2026-12-29_21-53-22, 78.0 s: the guest's Flak Field met somebody after 0.12 s, the host's flew for 0.57 s.
        [Test]
        private static void OneThatMetSomebodyBurstsWhereTheHostsEndedToo()
        {
            var ends = new FarEnds();
            T.Check(!Over(ends, 7, true, 22.2f, -22.62f, 10f), "nothing is told yet");
            T.Check(ends.Remembers(7), "it is remembered");
            T.Check(ends.Told(7, 17.33f, -31.06f, 10.4f), "9.7 units further on");
            T.Check(!ends.Told(7, 17.33f, -31.06f, 10.5f) && !ends.Remembers(7), "once");
        }

        [Test]
        private static void TheWordCanBeThereFirst()
        {
            var ends = new FarEnds();
            T.Check(!ends.Told(7, 5f, 1f, 10f), "the copy still flies");
            float x = 1f, y = 1f;
            T.Check(ends.Over(7, true, ref x, ref y, 10.1f), "it met somebody after that");
            T.Check(x == 5f && y == 1f, "at the host's place");
            T.Check(!Over(ends, 7, true, 1f, 1f, 10.2f), "once");
        }

        [Test]
        private static void TheSameBurstIsNotShownTwice()
        {
            var ends = new FarEnds();
            Over(ends, 1, false, 0f, 0f, 10f);
            T.Check(!ends.Told(1, 3f, 0f, 10.1f), "its time was up here too, a long frame away");
            Over(ends, 2, true, 0f, 0f, 10f);
            T.Check(!ends.Told(2, 0.9f, 0f, 10.1f), "close by");
            ends.Told(3, 0f, 0f, 10f);
            T.Check(!Over(ends, 3, false, 3f, 0f, 10.1f), "the word first, and its time was up");
        }

        [Test]
        private static void OldOnesAreForgotten()
        {
            var ends = new FarEnds();
            Over(ends, 1, true, 0f, 0f, 10f);
            T.Check(!ends.Told(1, 9f, 0f, 10.1f + FarEnds.RememberSec), "too late to be seen as its end");
            for (int shot = 100; shot < 400; shot++) Over(ends, shot, true, 0f, 0f, 20f);
            T.Check(!ends.Remembers(100) && ends.Remembers(399), "the newest stay");
            ends.Clear();
            T.Check(!ends.Remembers(399), "none after a new room");
        }
    }
}

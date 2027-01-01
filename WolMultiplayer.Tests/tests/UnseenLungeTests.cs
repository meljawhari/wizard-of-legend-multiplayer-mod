// Network/UnseenLunge.cs, with the hits of spells-versus-chaos-guest 2026-12-27_23-32-38.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class UnseenLungeTests
    {
        private const float Frame = 1f / 120f, Interval = 0.15f;

        [Test]
        private static void TheLastHitOfMarksThatAreOverBeginsNone()
        {
            var lunge = new UnseenLunge();
            for (float at = 62.719f; at < 64.927f; at += Frame) lunge.Seen(at);
            T.Check(!lunge.Hit(true, 64.779f), "the marks are there");
            T.Check(!lunge.Hit(false, 64.936f), "told 9 ms after the end");
        }

        [Test]
        private static void NorDoTheLastHitsOnASlowLine()
        {
            var lunge = new UnseenLunge();
            lunge.Seen(10f);
            for (float late = Interval; late < 0.45f; late += Interval) T.Check(!lunge.Hit(false, 10f + late), $"{late} s after the end");
        }

        [Test]
        private static void ALungeThatWasNotSeenIsNoticedAtItsSecondHit()
        {
            var lunge = new UnseenLunge();
            T.Check(!lunge.Hit(false, 0.5f), "the touch, or one that is alone");
            T.Check(!lunge.Hit(false, 1f), "half a second later: the first of the marks");
            T.Check(!lunge.Hit(false, 1.01f), "a second lunge's in the same moment");
            T.Check(lunge.Hit(false, 1.15f), "the second");
            T.Check(!lunge.Hit(true, 1.3f), "it has them now");
            T.Check(!lunge.IsOver(1.65f) && lunge.IsOver(1.75f), "and they end when the hits do");
        }

        [Test]
        private static void ALungeThatWasNotSeenSoonAfterOneThatWasIsNoticedLater()
        {
            var lunge = new UnseenLunge();
            lunge.Seen(10f);
            int hits = 0;
            float at = 10.05f;
            while (!lunge.Hit(false, at) && hits < 20) { hits++; at += Interval; }
            T.Check(at > 10f + UnseenLunge.NewsSec && at < 10f + UnseenLunge.NewsSec + 2f * Interval, $"at {at}");
        }
    }
}

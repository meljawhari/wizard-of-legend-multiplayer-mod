// Network/CardWait.cs and Network/NumberRows.cs: a guest whose computer is slow
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class CardWaitTests
    {
        // The card of a big enemy (MultiCard): four cards are laid out 0.1 s apart, but one a frame at most, then all have to be seen to have come; the
        // same again to turn them. The two waits are chosen so that it takes the 1.63 s that recordings have at 60 frames.
        private const float Usual = 1.63f, Line = 0.05f;

        private static float OpensAt(float frame, bool helped)
        {
            var wait = new CardWait();
            float left = 0f, stepAt = 0f;
            int step = 0; // 0 to 3 lay, 4 seen, 5 to 8 turn, 9 seen
            for (int n = 0; ; n++)
            {
                float now = n * frame;
                left = step == 4 || step == 9 ? 0.415f : 0.1f;
                if (now - stepAt >= left - 0.0001f)
                {
                    if (++step == 10) return now;
                    // What a frame was too long for is made up by the next ones, but never two in one.
                    stepAt = step == 5 || step == 9 || step == 4 ? now : stepAt + left;
                }
                if (helped && wait.IsLate(now >= Usual + Line ? 8 : 7, false, now)) return now;
            }
        }

        // The mod lays it in the LateUpdate of frame 7, and its picture is on from the LateUpdate of frame 8 (caught 2026-12-28_22-16-05, card-laid-again).
        [Test]
        private static void ACardAsksItsPictureTwoFramesLater()
        {
            T.Check(!CardWait.MayAskPicture(7, 7) && !CardWait.MayAskPicture(7, 8), "it still shows how it opened the last time");
            T.Check(CardWait.MayAskPicture(7, 9), "then it asks");
        }

        // playthrough 2026-12-28_00-38-58, 281.2 to 284.1 s: the guest had frames of 130 to 450 ms, and its card took 2.9 s.
        [Test]
        private static void ASlowScreenOpensItsCardSoonAfterTheHost()
        {
            T.Check(System.Math.Abs(OpensAt(1f / 60, false) - Usual) < 0.1f, "at 60 frames: " + OpensAt(1f / 60, false));
            T.Check(OpensAt(0.2f, false) > Usual + 0.9f, "without help it is a second late: " + OpensAt(0.2f, false));
            T.Check(OpensAt(0.2f, true) <= Usual + Line + 0.4f + 0.001f, "two frames of 200 ms at most: " + OpensAt(0.2f, true));
            foreach (int fps in new[] { 20, 30, 60, 144 })
            {
                T.Check(OpensAt(1f / fps, true) <= Usual + Line + CardWait.UsualSec + 2f / fps, fps + " frames a second: " + OpensAt(1f / fps, true));
                T.Check(OpensAt(1f / fps, false) < Usual + 0.25f, fps + " frames a second, without help: " + OpensAt(1f / fps, false));
            }
        }

        [Test]
        private static void NothingIsLateBeforeTheHostsGotUp()
        {
            var wait = new CardWait();
            for (float now = 0f; now < 5f; now += 0.2f) T.Check(!wait.IsLate(now < 1f ? -1 : 0, true, now), "nothing new at " + now);
            T.Check(!wait.IsLate(1, false, 5f), "it has just got up");
            T.Check(!wait.IsLate(2, false, 5.1f), "its card may still be on time");
            T.Check(wait.IsLate(2, false, 5.2f), "now it is late");
        }

        // playthrough-earth 2026-12-28 (588), 663.7 s: a knight dashed for 0.2 s right after it had got up, and its card opened when the dash was over.
        [Test]
        private static void AnAttackDoesNotWaitForTheCard()
        {
            var wait = new CardWait();
            T.Check(!wait.IsLate(0, false, 0f), "its card lies there");
            T.Check(!wait.IsLate(1, false, 1f), "it got up");
            T.Check(wait.IsLate(2, true, 1.05f), "and attacks");
        }

        // The same burst as in that recording: a number every 50 ms, two wizards' at once now and then.
        [Test]
        private static void NumbersOfOneFrameDoNotLieOnEachOther()
        {
            var rows = new NumberRows();
            int most = 0;
            for (int frame = 0; frame < 10; frame++)
            {
                var places = new List<(int, int)>();
                for (int ms = 0; ms < 200; ms += 50)
                {
                    int n = rows.Next(16471, frame);
                    places.Add((NumberRows.RowOf(n), NumberRows.ColumnOf(n)));
                    T.Equal(ms / 50, rows.Next(0xFF00, frame), "another target has rows of its own");
                }
                T.Equal(places.Count, places.Distinct().Count(), "each has its place");
                T.Equal((0, 0), places[0], "the first of a frame is where the game puts it");
                most = System.Math.Max(most, places.Max(p => p.Item1));
            }
            T.Equal(3, most, "four at once");
            var many = Enumerable.Range(0, 30).Select(_ => rows.Next(1, 99)).Select(n => (NumberRows.RowOf(n), NumberRows.ColumnOf(n))).ToList();
            T.Equal(30, many.Distinct().Count(), "thirty after a long frame");
        }
    }
}

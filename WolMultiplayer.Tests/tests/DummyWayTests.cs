using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // A practice dummy that the host puts back must not slide there on a guest, and one that a blow throws must not jump.
    internal static class DummyWayTests
    {
        private const float HomeX = 4.5f, HomeY = -1.5f;

        private static bool IsPutHome(float fromX, float fromY, float x, float y) => DummyWay.IsPutHome(fromX, fromY, x, y, HomeX, HomeY);

        [Test]
        private static void APracticeDummyJumpsHomeAndNowhereElse()
        {
            T.Equal(true, IsPutHome(7f, 1f, HomeX, HomeY), "from where it lay to its place");
            T.Equal(true, IsPutHome(HomeX + 0.6f, HomeY, HomeX + 0.01f, HomeY), "the stream rounds places");
            T.Equal(false, IsPutHome(HomeX, HomeY, 7f, 1f), "a blow throws it away from there");
            T.Equal(false, IsPutHome(7f, 1f, 6f, 0f), "it is thrown on");
            T.Equal(false, IsPutHome(HomeX + 0.3f, HomeY, HomeX, HomeY), "a short way: nobody sees whether it slides");
            T.Equal(false, IsPutHome(HomeX, HomeY, HomeX, HomeY), "it stands");
        }

        // The host's word came, and a blow threw it from home before the stream showed it there (signature-glow 2026-12-30_06-39-04).
        [Test]
        private static void HitAsItGoesHomeItJumpsToo()
        {
            bool IsHitThere(float fromX, float fromY, float x, float y) => DummyWay.IsHitThere(fromX, fromY, x, y, HomeX, HomeY);
            T.Equal(true, IsHitThere(17.52f, 1.74f, 5.74f, -3.1f), "thrown from home already");
            T.Equal(false, IsPutHome(17.52f, 1.74f, 5.74f, -3.1f), "the stream alone does not show that");
            T.Equal(false, IsHitThere(17.52f, 1.74f, 17.5f, 1.74f), "a message from before it went");
            T.Equal(false, IsHitThere(HomeX + 0.3f, HomeY, 7f, 1f), "it was at home: a blow like any other");
        }

        // Both came in one frame, and the guest reads the places first. more: messages after the one that shows it thrown.
        private static EnemyTrack Track(int more, bool wordCame)
        {
            var lies = new EnemyStateEntry { Id = 7, X = 17.5f, Y = 1.7f, StateSeq = 1, State = "Idle", AgeMs = EnemyWire.OldState };
            var track = new EnemyTrack(0, lies, 0f);
            track.Receive(1, lies, 0.05f);
            var hit = lies;
            hit.X = 5.7f; hit.Y = -3.1f; hit.StateSeq = 2; hit.State = "Hurt"; hit.AgeMs = 10;
            for (int i = 0; i <= more; i++)
            {
                track.Receive((ushort)(2 + i), hit, 0.1f + 0.05f * i);
                hit.X += 0.2f;
                hit.AgeMs += 50;
            }
            if (wordCame) T.Check(track.LeaptJustNow((x, y, toX, toY) => DummyWay.IsHitThere(x, y, toX, toY, HomeX, HomeY), 0.5f), $"found, {more} messages later");
            return track;
        }

        private static bool Slides(EnemyTrack track)
        {
            for (int ms = 60; ms <= 400; ms += 2)
            {
                track.PositionAt(ms / 1000f, out float x, out _);
                if (x > 7f && x < 17.4f) return true;
            }
            return false;
        }

        [Test]
        private static void AWordThatIsReadAfterThePlaceStillMakesItJump()
        {
            for (int more = 0; more <= 3; more++)
            {
                T.Check(Slides(Track(more, wordCame: false)), $"without the word it slides, {more}");
                T.Check(!Slides(Track(more, wordCame: true)), $"with it, it jumps, {more}");
            }
            var track = Track(1, wordCame: true);
            track.PositionAt(0.1f, out float x, out _);
            T.Equal(17.5f, x, "it lies there until then");
            track.PositionAt(0.2f, out x, out _);
            T.Check(x > 5.6f && x < 6.2f, $"and is thrown from home after it: {x}");
        }
    }
}

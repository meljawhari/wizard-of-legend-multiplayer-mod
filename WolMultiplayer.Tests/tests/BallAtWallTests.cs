// The basic chaos ball at a wall, as in moments-random 2026-12-30_06-09-53, 258.4 s: the host's ended, the player's own went off again.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class BallAtWallTests
    {
        private const float Patience = 0.35f;

        [Test]
        private static void ABallDoesWhatTheHostsDoes()
        {
            var balls = new BallAtWall();
            balls.Hear(7, false, 11.6f, 33.8f, 1f);
            balls.Hear(8, true, 11.2f, 33.7f, 1f);
            T.Check(balls.Asks(7, true, 1.3f, Patience) == BallAtWall.Doing.Ends, "room here, a wall there: it ends");
            T.Check(balls.Asks(8, false, 1.3f, Patience) == BallAtWall.Doing.GoesOff, "a wall here, room there: the host's can hurt, so it has to be seen");
            T.Check(balls.TryTold(8, out var word) && word.X == 11.2f && word.Y == 33.7f, "and from where the host's does");
        }

        [Test]
        private static void OnlyOneThatWouldEndWaitsForTheWord()
        {
            var balls = new BallAtWall();
            T.Check(balls.Asks(7, true, 1f, Patience) == BallAtWall.Doing.GoesOff, "the player sees the own ball go off at once");
            T.Check(balls.Asks(9, false, 1f, Patience) == BallAtWall.Doing.Waits, "one that is over could not go off any more");
            T.Check(balls.Asks(9, false, 1.3f, Patience) == BallAtWall.Doing.Waits, "it still waits");
            T.Check(balls.Asks(9, false, 1.36f, Patience) == BallAtWall.Doing.Ends, "but no longer than the patience");
            balls.Hear(9, true, 0f, 0f, 1.4f);
            T.Check(balls.Asks(9, false, 1.4f, Patience) == BallAtWall.Doing.GoesOff, "the word counts whenever it comes");
        }

        [Test]
        private static void WordsAreForgotten()
        {
            var balls = new BallAtWall();
            balls.Hear(7, false, 0f, 0f, 1f);
            balls.Hear(8, false, 0f, 0f, 1.1f + BallAtWall.KeepSec);
            T.Check(!balls.TryTold(7, out _) && balls.TryTold(8, out _), "an old one goes as the next comes");
            balls.Clear();
            T.Check(!balls.TryTold(8, out _), "and all with the scene");
        }
    }
}

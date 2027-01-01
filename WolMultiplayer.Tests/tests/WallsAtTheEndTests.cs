// A shot whose flight is over as it comes to a wall: which walls the host tells of, and which of them a guest still has to show.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class WallsAtTheEndTests
    {
        private const int Boulder = 71;

        private static int Shown(WallsAtTheEnd walls, float now, bool over)
        {
            int shown = 0;
            while (walls.TryTake(now, id => over, out var wall))
            {
                T.Equal(Boulder, wall.Shot, "which shot");
                T.Check(wall.X == 39.8f && wall.Y == -23.27f, "at the host's place");
                shown++;
            }
            return shown;
        }

        // moments-versus 2026-12-29_03-12-04: host and one guest with spark and blow, the other without.
        [Test]
        private static void ABoulderThatWasOverBeforeItsWallShowsItOnce()
        {
            var walls = new WallsAtTheEnd();
            walls.Told(Boulder, 39.8f, -23.27f, 10f);
            T.Equal(1, Shown(walls, 10f, true), "the copy is over and struck nothing");
            T.Equal(0, Shown(walls, 10.1f, true), "once");
            T.Equal(0, walls.Waiting, "nothing is left");
        }

        [Test]
        private static void ACopyThatStruckItsWallShowsNothingMore()
        {
            var walls = new WallsAtTheEnd();
            walls.Struck(Boulder, 9.9f);
            walls.Told(Boulder, 39.8f, -23.27f, 10f);
            T.Equal(0, Shown(walls, 10f, true), "struck before the word");
            walls = new WallsAtTheEnd();
            walls.Told(Boulder, 39.8f, -23.27f, 10f);
            T.Equal(0, Shown(walls, 10f, false), "it still flies");
            walls.Struck(Boulder, 10.05f);
            T.Equal(0, Shown(walls, 10.1f, true), "struck after the word");
            walls = new WallsAtTheEnd();
            walls.Struck(Boulder + 1, 9.9f);
            walls.Told(Boulder, 39.8f, -23.27f, 10f);
            T.Equal(1, Shown(walls, 10f, true), "another shot struck");
        }

        [Test]
        private static void ACopyThatIsBehindIsWaitedForButNotForGood()
        {
            var walls = new WallsAtTheEnd();
            walls.Told(Boulder, 39.8f, -23.27f, 10f);
            T.Equal(0, Shown(walls, 10.05f, false), "it still flies");
            T.Equal(1, Shown(walls, 10.1f, true), "and then it is over before the wall");
            walls.Told(Boulder, 39.8f, -23.27f, 20f);
            T.Equal(0, Shown(walls, 20f + WallsAtTheEnd.WaitSec + 0.01f, false), "it flies on, elsewhere");
            T.Equal(0, walls.Waiting, "no longer waited for");
            walls.Told(Boulder, 39.8f, -23.27f, 30f);
            walls.Clear();
            T.Equal(0, Shown(walls, 30f, true), "a new floor");
        }

        [Test]
        private static void OnlyWallsAtTheVeryEndAreTold()
        {
            T.Check(WallsAtTheEnd.IsTold(0f) && WallsAtTheEnd.IsTold(0.06f), "the flight is as good as over");
            T.Check(!WallsAtTheEnd.IsTold(0.3f), "every screen's comes to that wall");
        }
    }
}

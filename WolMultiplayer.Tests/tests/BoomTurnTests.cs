// Network/BoomTurn.cs
using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class BoomTurnTests
    {
        // A player turns from 0 to 90 degrees at an even speed and lets go: where do the booms fly, at this many frames a second?
        private static double WayAt(int framesPerSec, double turnSec)
        {
            float x = 1f, y = 0f;
            int frames = (int)Math.Round(turnSec * framesPerSec);
            for (int frame = 1; frame <= frames; frame++)
            {
                double aim = Math.PI / 2 * frame / frames;
                BoomTurn.Turn(ref x, ref y, (float)Math.Cos(aim), (float)Math.Sin(aim), BoomTurn.Share(1f / framesPerSec));
            }
            return Math.Atan2(y, x) * 180 / Math.PI;
        }

        // With the game's fifth in every frame a turn of 0.25 s ends 16 degrees apart at 144 and 60 frames, and at 60 and 30. What is left at 30 is that the aim itself is looked at half as often (4.3 degrees).
        [Test]
        private static void EveryFrameRateTurnsTheBoomsAsFar()
        {
            foreach (double turnSec in new[] { 0.25, 0.5, 1.0 })
            {
                double games = WayAt(60, turnSec);
                foreach (int rate in new[] { 30, 120, 144, 240 })
                    T.Check(Math.Abs(WayAt(rate, turnSec) - games) < 5, $"{rate} frames, a turn of {turnSec} s: {WayAt(rate, turnSec):F1} degrees, at 60 it is {games:F1}");
            }
        }

        [Test]
        private static void AtSixtyFramesItIsTheGames()
        {
            T.Check(Math.Abs(BoomTurn.Share(1f / 60f) - BoomTurn.GamesShare) < 0.0001, "a frame of a sixtieth");
            T.Equal(0f, BoomTurn.Share(0f), "the game stands still");
            T.Equal(0f, BoomTurn.Share(-1f), "no time runs back");
        }

        [Test]
        private static void OppositeWaysLeaveNoWay()
        {
            float x = 1f, y = 0f;
            BoomTurn.Turn(ref x, ref y, -1f, 0f, 1f);
            T.Check(x == 0f && y == 0f, "as Vector2.normalized");
        }
    }
}

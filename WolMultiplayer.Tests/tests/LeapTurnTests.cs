// Network/LeapTurn.cs: an axe that is told in flight where the host's comes down.
using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LeapTurnTests
    {
        private static float At(float from, float to, float done) => from + (to - from) * done;

        [Test]
        private static void ItGoesOnFromWhereItIsAndArrivesAtTheNewPlace()
        {
            foreach (float done in new[] { 0f, 0.25f, 0.5f, 0.9f, LeapTurn.Latest })
            {
                LeapTurn.Start(145.5f, -273f, 142.25f, -273f, 145.26f, -271f, done, out float x, out float y);
                T.Check(Math.Abs(At(x, 145.26f, done) - At(145.5f, 142.25f, done)) < 0.001f, $"across at {done}");
                T.Check(Math.Abs(At(y, -271f, done) - At(-273f, -273f, done)) < 0.001f, $"up at {done}");
            }
        }

        [Test]
        private static void ALateWordNeverMakesItLeaveTheMap()
        {
            LeapTurn.Start(0f, 0f, 3f, 0f, 0f, 0f, 1f, out float x, out float y);
            T.Check(x <= 60f && x >= 0f && y == 0f, $"the start is at {x}, {y}");
            T.Check(!float.IsNaN(x) && !float.IsInfinity(x), "a number");
        }
    }
}

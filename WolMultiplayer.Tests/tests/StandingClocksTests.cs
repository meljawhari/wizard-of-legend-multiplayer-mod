using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // moments-random-versus 2027-01-01_17-06-38, 30.5 s: a Fire Mine that stood 0.12 s for the host's word began to smoke there, as its clock had run on.
    internal static class StandingClocksTests
    {
        private const int Curve = 7;

        private static bool Same(float a, float b) => System.Math.Abs(a - b) < 0.001f;

        [Test]
        private static void WhatWasLeftAtTheTouchIsLeftAsItFliesOn()
        {
            var clocks = new StandingClocks();
            float end = 10.25f, now = 10f;
            for (int picture = 0; picture < 8; picture++)
            {
                end = clocks.Stand(Curve, end, now);
                T.Check(Same(end - now, 0.25f), "it stands");
                now += 0.017f;
            }
            T.Check(Same(clocks.GoOn(Curve, end, now), now + 0.25f), "and goes on");
        }

        [Test]
        private static void OneThatIsNearlyOverDoesNotRunOutInALongPicture()
        {
            var clocks = new StandingClocks();
            float end = clocks.Stand(Curve, 10.01f, 10f);
            T.Check(end > 10.05f, "still there after a picture of 50 ms");
            end = clocks.Stand(Curve, end, 10.05f);
            T.Check(Same(clocks.GoOn(Curve, end, 10.12f), 10.13f), "with the 10 ms that it had");
        }

        [Test]
        private static void AClockThatBeginsMeanwhileStandsFromThenOn()
        {
            var clocks = new StandingClocks();
            clocks.Stand(Curve, 10.3f, 10f);
            float end = clocks.Stand(Curve + 1, 10.77f, 10.02f);
            T.Check(Same(clocks.GoOn(Curve + 1, end, 10.12f), 10.87f), "the whole time of one that Start has begun");
            T.Check(Same(clocks.GoOn(Curve + 2, 10.5f, 10.12f), 10.5f), "one that never stood is left alone");
        }

        [Test]
        private static void OneThatIsOverOrSetAnewIsNotBroughtBack()
        {
            var clocks = new StandingClocks();
            T.Check(Same(clocks.Stand(Curve, 9.9f, 10f), 9.9f), "over at the touch");
            clocks.Stand(Curve, 10.3f, 10f);
            T.Check(Same(clocks.Stand(Curve, 11f, 10.1f), 11f), "the game has given it a new time");
            T.Check(Same(clocks.GoOn(Curve, 12f, 10.2f), 12f), "and once more");
        }
    }
}

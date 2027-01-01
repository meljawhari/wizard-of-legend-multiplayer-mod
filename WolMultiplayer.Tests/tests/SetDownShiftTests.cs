// Network/SetDownShift.cs: what a wizard set down slides to where the host's stands.
using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SetDownShiftTests
    {
        // Goes the whole way; says how far in all, the longest step and how many.
        private static void Go(float x, float y, bool atOnce, float frame, out float wentX, out float wentY, out float longest, out int steps)
        {
            var shift = new SetDownShift();
            shift.Begin(x, y, atOnce);
            wentX = wentY = longest = 0f;
            for (steps = 0; shift.Goes && steps < 1000; steps++)
            {
                shift.Step(frame, out float byX, out float byY);
                wentX += byX;
                wentY += byY;
                longest = Math.Max(longest, (float)Math.Sqrt(byX * byX + byY * byY));
            }
            shift.Step(frame, out float moreX, out float moreY);
            T.Check(moreX == 0f && moreY == 0f, "then it stays");
        }

        [Test]
        private static void ItSlidesThereEvenlyAndEndsExactlyThere()
        {
            foreach (int fps in new[] { 30, 60, 144 })
            {
                Go(0.72f, -0.96f, false, 1f / fps, out float x, out float y, out float longest, out int steps); // 1.2 units, the most that was measured
                T.Check(Math.Abs(x - 0.72f) < 0.001f && Math.Abs(y + 0.96f) < 0.001f, $"{fps} fps: it ends at {x}, {y}");
                T.Check(steps >= SetDownShift.GlideSec * fps - 0.01f && steps <= SetDownShift.GlideSec * fps + 1.01f, $"{fps} fps: {steps} steps");
                T.Check(longest <= 1.2f / (SetDownShift.GlideSec * fps) + 0.001f, $"{fps} fps: no step longer than the others: {longest}");
            }
        }

        [Test]
        private static void UnseenOrTooFarItIsThereAtOnce()
        {
            Go(1f, 0f, true, 0f, out float x, out _, out _, out int steps);
            T.Check(x == 1f && steps == 1, "nobody saw it: before the first picture");
            Go(0f, SetDownShift.MostGlide + 0.5f, false, 1f / 60, out _, out float y, out _, out steps);
            T.Check(y == SetDownShift.MostGlide + 0.5f && steps == 1, "so far it would race");
        }

        [Test]
        private static void WhatIsInItsPlaceDoesNotMove()
        {
            Go(0.03f, 0.03f, false, 1f / 60, out float x, out _, out _, out int steps);
            T.Check(x == 0f && steps == 0, "less than a pixel");
        }

        [Test]
        private static void AFrameThatTakesNoTimeDoesNotMoveIt()
        {
            var shift = new SetDownShift();
            shift.Begin(1f, 0f, false);
            shift.Step(0f, out float x, out _);
            T.Check(x == 0f && shift.Goes, "the game is paused");
        }

        [Test]
        private static void OneLongFrameIsTheWholeWay()
        {
            var shift = new SetDownShift();
            shift.Begin(1f, 0f, false);
            shift.Step(0.5f, out float x, out _);
            T.Check(x == 1f && !shift.Goes, "it does not go past");
        }
    }
}

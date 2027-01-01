// A lunge whose picture ran on in a long picture of the game gets its way all the same (LungeWays.cs).
using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LungeWayTests
    {
        private const float Begins = 0.4f, Ends = 0.7f, PictureSec = 0.4f, Drag = 8f, StepSec = 0.01f; // the lunge lasts 0.12 s

        private static bool Near(float a, float b) => Math.Abs(a - b) < 0.001f;
        private static float Missed(float lateSec, float frameSec) => LungeWay.MissedSec(Begins + lateSec / PictureSec, Begins, Ends, PictureSec, frameSec);

        [Test]
        private static void AsEverWithQuickPictures()
        {
            foreach (int rate in new[] { 60, 120, 144 })
                T.Check(Missed(1f / rate, 1f / rate) == 0f, "nothing is made up for at " + rate);
        }

        // landing-cut-versus 2026-12-31_21-59-09, 81.0 s: 218 ms, and the lunge was over in the call that began it.
        [Test]
        private static void ALongPictureBeforeTheStroke()
        {
            T.Check(Near(Missed(0.08f, 1f / 120f), 0.08f + 1f / 120f - LungeWay.UsualSec), "as much as was missed");
            T.Check(Near(Missed(0.218f, 0.009f), 0.12f), "never more than the whole lunge");
            T.Check(Near(Missed(0f, 0.08f), 0.08f - LungeWay.UsualSec), "the stroke itself in a long picture: its own picture is about to run on by all of it");
            T.Check(Missed(-0.05f, 0.01f) == 0f && LungeWay.MissedSec(1f, 0.4f, 0.4f, PictureSec, 0.2f) == 0f && LungeWay.MissedSec(1f, 0.4f, 0.7f, float.NaN, 0.2f) == 0f, "nothing to make up for");
        }

        [Test]
        private static void ItGoesAsFarAsInStepsOfThePhysics()
        {
            float speed = 48f, at = 0f;
            for (int i = 0; i < 12; i++)
            {
                speed /= 1f + Drag * StepSec;
                at += speed * StepSec;
            }
            T.Check(Near(48f * LungeWay.Goes(Drag, 0.12f, StepSec), at), "as far");
            T.Check(Near(48f * LungeWay.Slowed(Drag, 0.12f, StepSec), speed), "and as fast after it");
            T.Check(Near(LungeWay.Goes(0f, 0.12f, StepSec), 0.12f) && LungeWay.Slowed(0f, 0.12f, StepSec) == 1f, "without drag");
        }
    }
}

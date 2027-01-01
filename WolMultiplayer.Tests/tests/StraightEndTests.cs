// The last part of a wave that follows nobody any more ends where the host's does (IceDashEnd.cs).
using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class StraightEndTests
    {
        private static double Apart(float x, float y, float endX, float endY) => Math.Sqrt((x - endX) * (x - endX) + (y - endY) * (y - endY));

        // playthrough-rush 2026-12-28_17-59-04: 17.3 degrees on the host, 21.6 and 30.8 on the guests, and 4.1 units apart at the end.
        [Test]
        private static void TheIceOfTwoScreensComesTogether()
        {
            float wayX = (float)Math.Sin(17.3 * Math.PI / 180), wayY = -(float)Math.Cos(17.3 * Math.PI / 180);
            StraightEnd.EndOf(0f, 0f, wayX, wayY, 1f, 10, out float endX, out float endY);
            T.Check(Math.Abs(Apart(endX, endY, 0f, 0f) - 10) < 0.001, "ten steps");
            float x = 0.8f, y = 0.4f, goX = (float)Math.Sin(30.8 * Math.PI / 180), goY = -(float)Math.Cos(30.8 * Math.PI / 180);
            T.Check(Apart(x + 10 * goX, y + 10 * goY, endX, endY) > 2, "by its own way it ends elsewhere");
            T.Check(StraightEnd.Turns(x, y, endX, endY, 1f, 10, ref goX, ref goY), "it turns");
            T.Check(Math.Abs(goX * goX + goY * goY - 1) < 0.001 && Apart(x + 10 * goX, y + 10 * goY, endX, endY) < 1, "and ends there");
        }

        [Test]
        private static void AWordThatComesTooLateDoesNotTurnItBack()
        {
            float wayX = 0f, wayY = -1f;
            T.Check(!StraightEnd.Turns(0f, -10.5f, 0f, -9f, 1f, 0, ref wayX, ref wayY) && wayY == -1f, "past the end");
            T.Check(!StraightEnd.Turns(0f, -9f, 0.8f, -9.5f, 1f, 1, ref wayX, ref wayY) && wayX == 0f, "one step before it: a sharp bend for nothing");
            T.Check(!StraightEnd.Turns(0f, 0f, 0f, 0f, 1f, 0, ref wayX, ref wayY) && wayY == -1f, "at the end");
            T.Check(StraightEnd.Turns(0f, -5f, 1f, -9f, 1f, 5, ref wayX, ref wayY) && wayX > 0.2f, "in the middle it still helps");
        }

        // attack-meets-2 2026-12-28_22-38-13, IceBoss-dash-ends: the wizards stood on his other side on the guest's screen. Its ice went off a little more than at right
        // angles to the host's, was taken for one that is past its end, and ended 33.9 units from the host's.
        [Test]
        private static void IceThatGoesToTheOtherSideTurnsWhileItHasItsStepsBeforeIt()
        {
            float wayX = 1f, wayY = 0.02f;
            T.Check(StraightEnd.Turns(0f, 0f, 0f, -24f, 2.4f, 10, ref wayX, ref wayY) && wayX == 0f && wayY == -1f, "at right angles");
            wayX = 0f;
            wayY = 1f;
            T.Check(StraightEnd.Turns(0f, 1f, 0f, -24f, 2.4f, 10, ref wayX, ref wayY) && wayY == -1f, "right the other way, and a little behind");
            wayX = 1f;
            wayY = 0f;
            T.Check(StraightEnd.Turns(4.8f, 0f, 0f, -24f, 2.4f, 8, ref wayX, ref wayY), "two steps gone before the word came");
            wayX = 0f;
            wayY = 1f;
            T.Check(!StraightEnd.Turns(0f, 12f, 0f, -24f, 2.4f, 5, ref wayX, ref wayY) && wayY == 1f, "half of it gone: it could not get there");
        }

        [Test]
        private static void NoStepsLeftEndsWhereItIs()
        {
            StraightEnd.EndOf(3f, 4f, 1f, 0f, 1f, -1, out float x, out float y);
            T.Check(x == 3f && y == 4f, "a wave that is through");
        }
    }
}

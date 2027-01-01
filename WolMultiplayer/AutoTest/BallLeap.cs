#if DEBUG
using System;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// How far a ball was put from where it flew, for FinalBoss-ball-touched-later in AttackMeetsProof. In a long picture it flies far past the place before the host's word can be read. Seen with one
    /// of 144 ms (attack-meets-4 2026-12-30_23-02-04). Without Unity, so that a unit test reaches it.
    /// </summary>
    internal static class BallLeap
    {
        private const float UsualPicture = 0.02f; // seconds

        /// <summary>The leap without what the ball flew in the longest picture beyond an ordinary one. Only along its way (wayX, wayY of length 1): what lies beside it counts in full.</summary>
        internal static float Counted(float leapX, float leapY, float wayX, float wayY, float speed, float longestPicture)
        {
            float beside = leapX * wayY - leapY * wayX, along = Math.Abs(leapX * wayX + leapY * wayY);
            along = Math.Max(0f, along - speed * Math.Max(0f, longestPicture - UsualPicture));
            return (float)Math.Sqrt(along * along + beside * beside);
        }
    }
}
#endif

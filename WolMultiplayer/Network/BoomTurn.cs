using System;

namespace WolMultiplayer.Network
{
    // How far a Sonic Boom turns after the aim. The game adds a fifth of the aim to its way in every frame, so at 144 frames a second it turns more than twice as fast as at 60, and
    // a frame that is lost is a turn that is lost. Two screens then let the same boom fly different ways. Here the share goes by the time: at 60 frames it is the game's.
    // Uses no Unity type.
    internal static class BoomTurn
    {
        internal const float GamesShare = 0.2f;
        private const double FramesPerSec = 60.0;

        /// <summary>The share of the aim for a frame of this length. As many seconds turn as far, however many frames they have.</summary>
        internal static float Share(float frameSec) => (float)(Math.Pow(1.0 + GamesShare, Math.Max(0f, frameSec) * FramesPerSec) - 1.0);

        /// <summary>One frame of the game's steering.</summary>
        internal static void Turn(ref float x, ref float y, float aimX, float aimY, float share)
        {
            float newX = x + aimX * share, newY = y + aimY * share;
            float length = (float)Math.Sqrt(newX * newX + newY * newY);
            x = length > 1e-5f ? newX / length : 0f; // Vector2.normalized
            y = length > 1e-5f ? newY / length : 0f;
        }
    }
}

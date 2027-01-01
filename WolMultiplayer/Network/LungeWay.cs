using System;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// A Freezing Lunge begins and ends by its picture, and its way goes by the steps of the physics. A long picture of the game right before the stroke lets the lunge's picture run on by all of it, and the
    /// physics has had its share already: the lunge began and was over in one call, without a step on its way. So the way that belongs to that time is made up for (LungeWays.cs).
    /// </summary>
    internal static class LungeWay
    {
        internal const float UsualSec = 2f / 60f; // so late a stroke comes at 60 pictures a second too: that stays as the game has it

        /// <summary>How much of the lunge's time went by without a step of the physics.</summary>
        /// <param name="now">Where its picture is, as a share, and where the lunge begins and ends in it.</param>
        /// <param name="pictureSec">How long the whole picture lasts.</param>
        /// <param name="frameSec">This frame's own time: the picture is about to run on by it.</param>
        internal static float MissedSec(float now, float begins, float ends, float pictureSec, float frameSec)
        {
            if (!(pictureSec > 0f) || ends <= begins) return 0f;
            float late = Math.Max(0f, now - begins) * pictureSec + Math.Max(0f, frameSec);
            return late <= UsualSec ? 0f : Math.Min(late - UsualSec, (ends - begins) * pictureSec);
        }

        /// <summary>What is left of the speed after that time, as a share. The drag of the physics takes some of it in each step.</summary>
        internal static float Slowed(float drag, float sec, float stepSec) => stepSec <= 0f ? 1f : (float)Math.Pow(1.0 / (1.0 + Math.Max(0f, drag) * stepSec), Math.Max(0f, sec) / stepSec);

        /// <summary>So many units it goes in that time for each unit a second of its speed.</summary>
        internal static float Goes(float drag, float sec, float stepSec) => drag <= 0f ? Math.Max(0f, sec) : (1f - Slowed(drag, sec, stepSec)) / drag;
    }
}

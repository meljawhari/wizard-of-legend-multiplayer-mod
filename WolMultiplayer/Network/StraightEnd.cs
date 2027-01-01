namespace WolMultiplayer.Network
{
    /// <summary>
    /// The last part of a wave that no longer follows anybody. Two screens begin it a little apart, and the host says only where its own comes to an end.
    /// A guest's goes there from where it is, so the two come together and do not run apart. Uses no Unity type.
    /// </summary>
    internal static class StraightEnd
    {
        /// <summary>Host: where the wave ends that goes this way (of length 1) for so many more steps.</summary>
        internal static void EndOf(float x, float y, float wayX, float wayY, float spacing, int steps, out float endX, out float endY)
        {
            float far = spacing * System.Math.Max(0, steps);
            endX = x + wayX * far;
            endY = y + wayY * far;
        }

        // Above 1: it is a step or two behind the host's, or has already gone that many the other way. With 10 steps, up to 2 of them.
        private const float InReach = 1.5f;

        /// <summary>
        /// Guest: the way from its newest piece at (x, y) to that end, of length 1. False: it stays on its way (wayX, wayY), because it is nearly there or already
        /// past it. The word can come after its last steps, and a wave must not turn back. One that has nearly all its steps before it and goes to the other side
        /// (the wizard stood there on this screen) is not past the end: it turns.
        /// </summary>
        /// <param name="steps">How many it still has.</param>
        internal static bool Turns(float x, float y, float endX, float endY, float spacing, int steps, ref float wayX, ref float wayY)
        {
            float toX = endX - x, toY = endY - y;
            float far = (float)System.Math.Sqrt(toX * toX + toY * toY);
            bool ahead = toX * wayX + toY * wayY > 0f;
            if (far <= spacing || !ahead && far > InReach * spacing * steps) return false;
            wayX = toX / far;
            wayY = toY / far;
            return true;
        }
    }
}

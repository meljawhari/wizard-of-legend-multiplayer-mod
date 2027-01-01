using System;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// The rows of the level summary: five lines of one text, then the bonus row, if it is shown, and the total, which hang on the height of the window.
    /// The lines are as high as the window is wide. So in a wide and low one the last line comes down onto the bonus or the total.
    /// All heights go downwards, in any unit. Uses no Unity type.
    /// </summary>
    internal static class RowPlaces
    {
        private const float Closest = 0.72f; // of the game's own step; letters are about half of it high

        /// <summary>False: the game's own places are good. Else one step between all rows, the first stays where it is.</summary>
        /// <param name="bonus">Null: it is not shown.</param>
        /// <param name="bottom">No row may be below this.</param>
        /// <param name="size">How large the letters may be; 1 = as they are.</param>
        internal static bool Squeeze(float first, float last, int lines, float? bonus, float total, float bottom, out float step, out float size)
        {
            float own = lines > 1 ? (last - first) / (lines - 1) : 0f;
            step = own;
            size = 1f;
            if (own <= 0f || total <= first) return false; // not laid out
            if ((bonus ?? total) - last >= own && (bonus == null || total - bonus.Value >= own)) return false;
            int steps = lines - 1 + (bonus == null ? 1 : 2);
            float least = Closest * own;
            step = (total - first) / steps;
            // Only in very wide windows: the total goes down as far as it must and the panel lets it, and then the letters get smaller.
            if (step < least) step = Math.Max(step, Math.Min(least, (bottom - first) / steps));
            if (step < least) size = step / least;
            return true;
        }
    }
}

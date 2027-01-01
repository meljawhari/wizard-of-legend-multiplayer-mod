using System;

namespace WolMultiplayer.Network
{
    /// <summary>A label beside columns: it stays where it is if it can, else moves aside, else gets smaller. Uses no Unity type.</summary>
    internal static class LabelFit
    {
        /// <summary>The part of its size that fits between left and right; 1 = all of it.</summary>
        internal static float Scale(float left, float right, float width) => width <= 0f || right <= left ? 1f : Math.Min(1f, (right - left) / width);

        /// <summary>Where the middle of a label of this width goes: as near to where it was as fits.</summary>
        internal static float Middle(float left, float right, float middle, float width) =>
            width >= right - left ? (left + right) / 2f : Math.Max(left + width / 2f, Math.Min(right - width / 2f, middle));
    }
}

using System;

namespace WolMultiplayer.Network
{
    /// <summary>A pool of the game hands out its things in turn, whether they are free or not. Uses no Unity type.</summary>
    internal static class PoolRoom
    {
        /// <summary>The place of the thing that is handed out after the one at <paramref name="last"/>.</summary>
        internal static int NextOf(int last, int count) => last + 1 < count ? last + 1 : 0;

        /// <summary>The same things and one more, which is the next to be handed out.</summary>
        internal static T[] With<T>(T[] items, int last, T one)
        {
            int at = Math.Min(last + 1, items.Length);
            var more = new T[items.Length + 1];
            Array.Copy(items, more, at);
            more[at] = one;
            Array.Copy(items, at, more, at + 1, items.Length - at);
            return more;
        }
    }
}

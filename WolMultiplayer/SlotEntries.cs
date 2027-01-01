using System;

namespace WolMultiplayer
{
    internal static class SlotEntries
    {
        // The same entries with new ones for the slots that have none. Nothing is ever dropped here.
        internal static T[] Widen<T>(T[] entries, int slots, Func<T> create) where T : class
        {
            if (entries.Length >= slots) return entries;
            var wide = new T[slots];
            for (int i = 0; i < slots; i++)
                wide[i] = i < entries.Length && entries[i] != null ? entries[i] : create();
            return wide;
        }

        /// <summary>The first ones, in an array of their own.</summary>
        internal static T[] First<T>(T[] entries, int count) where T : class
        {
            if (entries.Length <= count) return entries;
            var few = new T[count];
            Array.Copy(entries, few, count);
            return few;
        }
    }
}

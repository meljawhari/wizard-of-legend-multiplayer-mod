using System;

namespace WolMultiplayer.Network
{
    // A name in a place of a given width: smaller letters first, then fewer of them.
    internal static class NameFit
    {
        /// <summary>The largest size in which it fits, or the smallest.</summary>
        internal static int Size(string text, int size, int smallest, float room, Func<string, int, float> width)
        {
            while (size > smallest && width(text, size) > room) size--;
            return size;
        }

        /// <summary>The text to show and its font size. width: how wide a text is at a size.</summary>
        internal static string Fit(string name, int size, int smallest, float room, Func<string, int, float> width, out int fitted)
        {
            fitted = Size(name, size, smallest, room, width);
            int length = name.Length;
            while (length > 1 && width(name.Substring(0, length), fitted) > room) length--;
            return name.Substring(0, length);
        }
    }
}

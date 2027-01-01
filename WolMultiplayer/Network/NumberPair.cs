using System.Globalization;

namespace WolMultiplayer.Network
{
    /// <summary>Two numbers as one text, for relics that remember two (RelicMemory). Exact, and the same in every language.</summary>
    internal static class NumberPair
    {
        internal static string Write(float first, float second) => Text(first) + "/" + Text(second);

        internal static bool Read(string text, out float first, out float second)
        {
            first = second = 0f;
            string[] parts = text.Split('/');
            return parts.Length == 2 && Number(parts[0], out first) && Number(parts[1], out second);
        }

        private static string Text(float number) => number.ToString("R", CultureInfo.InvariantCulture);

        private static bool Number(string text, out float number) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
            && !float.IsNaN(number) && !float.IsInfinity(number);
    }
}

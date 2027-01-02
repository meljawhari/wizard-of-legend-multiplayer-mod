using System.Linq;
using WolMultiplayer.Diagnostics;

namespace WolMultiplayer.Tests
{
    internal static class SpotLooksTests
    {
        [Test]
        private static void OnlyWhatLooksDifferentIsWritten()
        {
            foreach (var (size, turn, colour, layer, another) in new[]
            {
                ("3.00", "20", "4-4-4-2", "Effect", false), ("3.00", "95", "4-4-4-2", "Effect", true), ("2.00", "20", "4-4-4-2", "Effect", true),
                ("3.00", "20", "4-0-0-4", "Effect", true), ("3.00", "20", "4-4-4-2", "Floor", true),
            })
                T.Equal(another, new SpotLooks("3.00", "20", "4-4-4-2", "Effect").Another(size, turn, colour, layer), $"{size} {turn} {colour} {layer}");
        }

        // A hundred at one spot cost no more than sixteen looks and one word that there were more.
        [Test]
        private static void ThereIsAnEnd()
        {
            var spot = new SpotLooks("3.00", "20", "4-4-4-2", "Effect");
            int looked = 0, more = 0;
            foreach (int i in Enumerable.Range(0, 300))
            {
                if (spot.Room) { looked++; spot.Another("3.00", i.ToString(), "4-4-4-2", "Effect"); }
                else if (spot.FirstTooMany()) more++;
            }
            T.Equal(SpotLooks.Most, looked, "looked at");
            T.Equal(1, more, "said that there were more");
        }
    }
}

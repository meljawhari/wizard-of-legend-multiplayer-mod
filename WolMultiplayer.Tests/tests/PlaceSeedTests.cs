// Network/PlaceSeed.cs.
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class PlaceSeedTests
    {
        [Test]
        private static void TheLastDigitsOfAPlaceDoNotMatter()
        {
            foreach (float step in new[] { 0.125f, 0.1f })
                for (int i = -4000; i <= 4000; i++)
                {
                    float at = i * step;
                    int seed = PlaceSeed.Of("RandomizeXY", at, -at);
                    T.Equal(seed, PlaceSeed.Of("RandomizeXY", at + 0.002f, -at - 0.002f), "a little more at " + at);
                    T.Equal(seed, PlaceSeed.Of("RandomizeXY", at - 0.002f, -at + 0.002f), "a little less at " + at);
                }
        }

        [Test]
        private static void PlacesAndScriptsHaveTheirOwnSeeds()
        {
            var seeds = new HashSet<int>();
            for (int x = 200; x < 400; x++)
                for (int y = -400; y < -200; y++) seeds.Add(PlaceSeed.Of("RandomizeXY", x, y));
            T.Check(seeds.Count > 39990, "only " + seeds.Count + " different seeds for 40000 places");
            T.Check(PlaceSeed.Of("RandomizeXY", 5f, 6f) != PlaceSeed.Of("Archway", 5f, 6f), "script");
            T.Check(PlaceSeed.Of("RandomizeXY", 5f, 6f) != PlaceSeed.Of("RandomizeXY", 6f, 5f), "x and y");
        }

        // The first number of UnityEngine.Random (xorshift128) for a seed: about half of a row of
        // plants must face each way, and neighbours independently of each other.
        [Test]
        private static void NeighboursRollDifferently()
        {
            int left = 0, same = 0, closed = 0;
            const int Count = 20000;
            bool before = false;
            for (int i = 0; i < Count; i++)
            {
                double value = FirstValue(PlaceSeed.Of("RandomizeXY", i % 200, -(i / 200)));
                bool now = value < 0.5;
                if (now) left++;
                if (now == before) same++;
                if (value <= 0.33) closed++;
                before = now;
            }
            T.Check(left > 9700 && left < 10300, left + " of 20000 mirrored");
            T.Check(same > 9700 && same < 10300, same + " of 20000 like the one before");
            T.Check(closed > 6300 && closed < 6900, closed + " of 20000 below 0.33");
        }

        private static double FirstValue(int seed)
        {
            uint a = unchecked((uint)seed), b = unchecked(a * 1812433253u + 1), c = unchecked(b * 1812433253u + 1), d = unchecked(c * 1812433253u + 1);
            uint t = a ^ (a << 11);
            uint first = d ^ (d >> 19) ^ t ^ (t >> 8);
            return (first & 0x7FFFFF) / 8388607.0;
        }
    }
}

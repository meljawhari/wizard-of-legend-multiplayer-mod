// Network/SurvivalWire.cs
using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SurvivalWireTests
    {
        [Test]
        private static void RoundTrip()
        {
            foreach (SurvivalNews news in Enum.GetValues(typeof(SurvivalNews)))
                foreach (int key in new[] { 0, 1, 511, ~0, ~100, ~(400 * 100 + 9) })
                {
                    int packed = SurvivalWire.Pack(news, key);
                    T.Check(SurvivalWire.NewsOf(packed) == news && SurvivalWire.KeyOf(packed) == key, $"{news} {key}");
                }
        }
    }
}

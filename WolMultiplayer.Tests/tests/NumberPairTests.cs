using System.Globalization;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // What the relic remembers that balances arcana: more damage and shorter cooldowns.
    internal static class NumberPairTests
    {
        [Test]
        private static void BothComeBackExactlyInEveryLanguage()
        {
            CultureInfo before = CultureInfo.CurrentCulture;
            try
            {
                foreach (string language in new[] { "en-US", "de-DE" })
                {
                    CultureInfo.CurrentCulture = new CultureInfo(language);
                    float shorter = 0f;
                    for (int i = 0; i < 5; i++) shorter -= 0.04f; // as the relic adds it up
                    bool read = NumberPair.Read(NumberPair.Write(0.05f, shorter), out float first, out float second);
                    T.Check(read && first == 0.05f && second == shorter, $"{language}: {first} and {second} instead of 0.05 and {shorter}");
                }
            }
            finally { CultureInfo.CurrentCulture = before; }
        }

        [Test]
        private static void NothingElseIsTaken()
        {
            foreach (string text in new[] { "", "/", "0.1", "0.1/", "/0.1", "0.1/0.2/0.3", "x/0.1", "NaN/0.1", "0.1/Infinity" })
                T.Check(!NumberPair.Read(text, out _, out _), $"\"{text}\" was read");
        }
    }
}

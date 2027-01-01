using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class HeldLancesTests
    {
        // moments-random 2026-12-29_16-50-47, 334.7 s: the host's lances broke at a boss before their first picture, the guests' snowed there.
        [Test]
        private static void ALanceThatWaitsForTheWordHasNoSnowYet()
        {
            var held = new HeldLances();
            object lance = new object(), other = new object();
            T.Check(!held.Waits(lance, 10f), "it has met nobody");
            held.Met(lance, 10f);
            T.Check(held.Waits(lance, 10f) && held.Waits(lance, 10.1f), "it waits for the word");
            T.Check(!held.Waits(other, 10f), "another one does not");
            held.Met(lance, 10.1f); // touches him again
            T.Check(!held.Waits(lance, 10f + HeldLances.LongestSec), "no word came: it flies on, with its snow");
            held.Met(other, 11f);
            T.Check(held.Waits(other, 11f) && !held.Waits(lance, 11f), "one after the other");
            held.Clear();
            T.Check(!held.Waits(other, 11f), "forgotten");
        }
    }
}

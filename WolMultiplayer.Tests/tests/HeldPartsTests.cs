// Network/HeldParts.cs
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class HeldPartsTests
    {
        private static byte[] Said(int id) => new[] { (byte)id };
        private static string Ids(System.Collections.Generic.List<byte[]> parts) => string.Join(",", parts.Select(p => p[0].ToString()).ToArray());

        // enemies-super-2 2026-12-29_16-59-54, 52.8 s: the parts came 158 ms before the copy of the whole blob was gone.
        [Test]
        private static void PartsComeAsTheirWholeDies()
        {
            var held = new HeldParts();
            T.Check(!held.Any, "nothing yet");
            held.Hold(100, 1, Said(1), 5f);
            held.Hold(200, 2, Said(2), 5f);
            held.Hold(100, 3, Said(3), 5f);
            T.Equal("", Ids(held.Of(300)), "another one's death shows none");
            T.Equal("", Ids(held.Overdue(5.3f, new PlayedTime())), "a copy may finish its attack");
            T.Equal("1,3", Ids(held.Of(100)), "its own, in the host's order");
            T.Equal("", Ids(held.Of(100)), "once only");
            T.Check(held.Any, "the other's still wait");
            held.Clear();
            T.Check(!held.Any, "a new floor");
        }

        [Test]
        private static void APartThatDiesFirstIsShownFirst()
        {
            var held = new HeldParts();
            held.Hold(100, 1, Said(1), 5f);
            held.Hold(1, 2, Said(2), 5f);
            T.Check(held.Holds(1) && !held.Holds(100), "it splits before it was shown: its own part waits for it");
            T.Equal("", Ids(held.WithPart(100)), "that is no part");
            T.Equal("1", Ids(held.WithPart(1)), "the host says that it died");
            T.Equal("2", Ids(held.Of(1)), "and then its part comes");
        }

        [Test]
        private static void PartsDoNotWaitForeverForALostDeath()
        {
            var held = new HeldParts();
            held.Hold(100, 1, Said(1), 5f);
            held.Hold(200, 2, Said(2), 5.1f);
            T.Check(HeldParts.LongestSec > LateAttack.LongestShortSec, "longer than a copy may go on");
            T.Equal("1", Ids(held.Overdue(5.01f + HeldParts.LongestSec, new PlayedTime())), "the first is due");
            T.Equal("", Ids(held.Overdue(5.01f + HeldParts.LongestSec, new PlayedTime())), "the second is not yet");
            T.Equal("2", Ids(held.Overdue(6f, new PlayedTime())), "now it is");
            T.Equal("", Ids(held.Overdue(7f, new PlayedTime())), "none left");
        }
    }
}

// Network/RingWords.cs: for which way the Chaos Weapons around a wizard stand (clear-view 2027-01-01_21-54-18, 52.0 s).
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class RingWordsTests
    {
        [Test]
        private static void TheHostTellsATurnAndSaysItAgain()
        {
            var words = new RingWords(4);
            T.Check(!words.Tells(1, 0, 5f), "no way");
            T.Check(words.Tells(1, 10, 5f), "the first");
            T.Check(!words.Tells(1, 12, 5.125f), "the same but for a tremble");
            T.Check(words.Tells(1, 100, 5.25f), "it turned");
            T.Check(words.Tells(2, 100, 5.25f), "each wizard has its own");
            T.Check(!words.Tells(1, 100, 6.2f) && words.Tells(1, 100, 6.25f), "again after a second, for who joins");
            T.Check(words.Tells(1, 1, 6.3f) && !words.Tells(1, Heading.Steps, 6.4f), "once around: the first way and the last lie side by side");
        }

        [Test]
        private static void AGuestTakesItWhileItIsSaidAgain()
        {
            var words = new RingWords(4);
            T.Equal(0, words.Of(3, 5f), "nothing told");
            words.Hear(3, 77, 5f);
            T.Equal(77, words.Of(3, 5f + RingWords.AgainSec), "until the next word");
            T.Equal(0, words.Of(3, 5f + RingWords.HoldsSec), "the host's weapons are gone");
            T.Equal(0, words.Of(2, 5f), "another wizard");
            words.Hear(3, 78, 9f);
            words.Clear();
            T.Equal(0, words.Of(3, 9f), "a new level");
        }

        // What the player's own buttons do is seen at once; what a crowd does to the own wizard is the host's.
        [Test]
        private static void TheOwnRingGoesByItselfWhileItsPlayerWalks()
        {
            var words = new RingWords(4);
            T.Check(!words.GoesByItself(false, 0.1f), "it stands");
            T.Check(words.GoesByItself(true, 1f), "it walks");
            T.Check(words.GoesByItself(false, 1f + 0.5f * RingWords.OwnSec), "the host's word is from before");
            T.Check(!words.GoesByItself(false, 1f + 1.5f * RingWords.OwnSec), "it stands again");
        }

        [Test]
        private static void AWayIsChecked()
        {
            T.Equal(200, RingWayWire.Read(RingWayWire.Write(2, 200), out int slot), "the way");
            T.Equal(2, slot, "whose");
            foreach (var bad in new[] { new byte[0], new byte[] { 2 }, new byte[] { 4, 1 }, new byte[] { 2, 0 }, new byte[] { 2, 1, 1 } })
                T.Throws<InvalidDataException>(() => RingWayWire.Read(bad, out _), "refused");
        }
    }
}

// Network/GhostEmoteWire.cs: which emote the ghost of a fallen wizard shows.
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class GhostEmoteTests
    {
        [Test]
        private static void OnlyWhatAGhostCanShowGoesThrough()
        {
            foreach (byte emote in new byte[] { 1, 3, 8, 9, 12, GhostEmoteWire.Dances, GhostEmoteWire.DanceOver })
            {
                T.Equal((int)emote, GhostEmoteWire.Read(GhostEmoteWire.Write(3, emote), 4, out int slot), "the emote");
                T.Equal(3, slot, "whose ghost");
            }
            foreach (var bad in new[] { new byte[0], new byte[] { 1 }, new byte[] { 1, 9, 0 }, new byte[] { 4, 9 }, new byte[] { 1, 0 }, new byte[] { 1, 2 }, new byte[] { 1, 255 }, new byte[] { 1, 0x42 } })
                T.Throws<InvalidDataException>(() => GhostEmoteWire.Read(bad, 4, out int _), string.Join(",", System.Array.ConvertAll(bad, b => b.ToString())));
            T.Check(!GhostEmoteWire.IsOne(GhostEmoteWire.Dances) && !GhostEmoteWire.IsOne(GhostEmoteWire.DanceOver), "the dance is no emote that goes over a head");
            T.Check(!GhostEmoteWire.IsOne(-1) && !GhostEmoteWire.IsOne(257), "a number that would be cut to one of them");
        }

        [Test]
        private static void ADanceThatWasOverAtOnceIsSeenAllTheSame()
        {
            var told = new ToldDances(4);
            told.Say(1, true, 10f);
            told.Say(1, false, 10f);
            T.Check(told.Asks(1, 10.02f), "both words in one frame: the ghost begins");
            T.Check(told.Asks(1, 10.03f), "and is still there for its notes");
            T.Check(!told.Asks(1, 10.05f), "then it stands");
            T.Check(!told.Asks(2, 10.02f), "another ghost never danced");

            told.Say(1, true, 20f);
            for (int look = 0; look < 5; look++) T.Check(told.Asks(1, 20f + look), "as long as it lasts");
            told.Say(1, true, 24f); // told again
            told.Say(1, false, 24f);
            T.Check(!told.Asks(1, 24.01f), "a dance that was seen is over with its word");

            told.Say(1, true, 30f);
            told.Say(1, false, 30f);
            T.Check(!told.Asks(1, 31f), "a ghost that came later has missed it");

            told.Say(1, true, 40f);
            told.Forget(1);
            T.Check(!told.Asks(1, 40.01f), "another wizard in this place");
            told.Say(3, true, 40f);
            told.Clear();
            T.Check(!told.Asks(3, 40.01f) && !told.Asks(-1, 40f) && !told.Asks(4, 40f), "after the session, and in no place");
        }
    }
}

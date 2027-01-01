// Network/SecondPress.cs: a second press that sets an arcana off counts where it counted on its player's own screen.
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SecondPressTests
    {
        [Test]
        private static void OnlyTheTwoArcanaThatWaitForAPressGoThrough()
        {
            foreach (byte kind in new[] { SecondPressWire.Claymore, SecondPressWire.Swords })
            {
                T.Equal((int)kind, SecondPressWire.Read(SecondPressWire.Write(3, kind), 4, out int slot), "the arcana");
                T.Equal(3, slot, "whose");
            }
            foreach (var bad in new[] { new byte[0], new byte[] { 1 }, new byte[] { 1, 0, 0 }, new byte[] { 4, 0 }, new byte[] { 1, SecondPressWire.Kinds }, new byte[] { 1, 255 } })
                T.Throws<InvalidDataException>(() => SecondPressWire.Read(bad, 4, out int _), string.Join(",", System.Array.ConvertAll(bad, b => b.ToString())));
        }

        [Test]
        private static void ThePressWaitsForACopyThatDoesNotListenYet()
        {
            var press = new ToldPress();
            T.Check(!press.Take(5f), "nobody said anything: the copy's own look at the button does not count");
            press.Hear(5f);
            T.Check(press.Take(5.4f), "the copy began to listen 0.4 s after the word");
            T.Check(!press.Take(5.41f), "one press sets off one");
            press.Hear(6f);
            T.Check(!press.Take(6f + ToldPress.LongestSec + 0.1f), "the arcana had gone off by itself here: the word does not set off the next one");
        }
    }
}

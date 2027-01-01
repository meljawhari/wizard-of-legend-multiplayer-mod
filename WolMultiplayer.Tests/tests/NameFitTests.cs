// Long names in the columns of the summaries.
using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class NameFitTests
    {
        private static float Width(string text, int size) => text.Length * size * 0.5f;

        private static string Fit(string name, float room, out int size) => NameFit.Fit(name, 38, 20, room, Width, out size);

        [Test]
        private static void AShortNameStaysAsItIs()
        {
            T.Equal("Player 1", Fit("Player 1", 200f, out int size), "text");
            T.Equal(38, size, "size");
        }

        [Test]
        private static void ALongNameGetsSmallerLettersThenFewer()
        {
            T.Equal("abcdefghij", Fit("abcdefghij", 130f, out int size), "whole");
            T.Equal(26, size, "smaller");
            T.Equal("WWWWWWWWWWWWWWWWWWWWWWWW", Fit(new string('W', 32), 243f, out size), "cut");
            T.Equal(20, size, "smallest");
        }

        [Test]
        private static void ALineGetsTheLargestLettersThatFit()
        {
            T.Equal(38, NameFit.Size("abc", 38, 19, 57f, Width), "it fits as it is");
            T.Equal(37, NameFit.Size("abc", 38, 19, 56f, Width), "one less");
            T.Equal(19, NameFit.Size("abc", 38, 19, 1f, Width), "never smaller than the smallest");
        }

        [Test]
        private static void OneLetterAlwaysStays()
        {
            T.Equal("W", Fit("WWW", 1f, out _), "no room");
            T.Equal("", Fit("", 1f, out _), "no name");
        }
    }
}

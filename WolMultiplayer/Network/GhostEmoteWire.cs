using System;
using System.IO;

namespace WolMultiplayer.Network
{
    /// <summary>Which picture the ghost of a fallen wizard shows over its head: [slot][the game's number of the emote]. Read refuses any that no ghost makes.
    /// The dance goes on for as long as its button is held, so it has a word for its begin and one for its end.</summary>
    internal static class GhostEmoteWire
    {
        internal const int Length = 2;
        private static readonly byte[] OfAGhost = { 1, 3, 8, 9, 12 }; // Ghost.IdleState.Update

        internal const byte Dances = 0x40, DanceOver = 0x41; // no emotes of the game

        internal static bool IsOne(int emote) => emote >= 0 && emote <= byte.MaxValue && Array.IndexOf(OfAGhost, (byte)emote) >= 0;

        internal static byte[] Write(int slot, int emote) => new[] { (byte)slot, (byte)emote };

        internal static int Read(byte[] data, int slots, out int slot)
        {
            if (data.Length != Length || data[0] >= slots || !IsOne(data[1]) && data[1] != Dances && data[1] != DanceOver) throw new InvalidDataException("GhostEmote");
            slot = data[0];
            return data[1];
        }
    }
}

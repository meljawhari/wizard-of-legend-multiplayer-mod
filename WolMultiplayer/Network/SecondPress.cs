using System.IO;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// A second press that sets an arcana off counted on its player's own screen: [slot][arcana]. No Unity types: the unit tests link this file.
    /// </summary>
    internal static class SecondPressWire
    {
        internal const int Length = 2;
        internal const byte Claymore = 0, Swords = 1, Kinds = 2;

        internal static byte[] Write(int slot, byte kind) => new[] { (byte)slot, kind };

        internal static byte Read(byte[] data, int slots, out int slot)
        {
            if (data.Length != Length || data[0] >= slots || data[1] >= Kinds) throw new InvalidDataException("SecondPress");
            slot = data[0];
            return data[1];
        }
    }

    /// <summary>
    /// What was told about the second press of one wizard's arcana. The word can be here before the copy looks at the button at all, which it does only a quarter of a second after
    /// its own cast; and after the arcana has gone off by itself here. Then it must not set off the next one.
    /// </summary>
    internal struct ToldPress
    {
        internal const float LongestSec = 1f; // the quarter of a second, a long picture, and a copy that began later. No player has cast it again and pressed by then

        private bool _isTold;
        private float _at;

        internal void Hear(float now)
        {
            _isTold = true;
            _at = now;
        }

        internal bool Take(float now)
        {
            bool counts = _isTold && now - _at <= LongestSec;
            _isTold = false;
            return counts;
        }
    }
}

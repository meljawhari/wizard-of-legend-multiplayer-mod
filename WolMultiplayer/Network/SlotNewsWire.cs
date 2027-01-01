using System.IO;

namespace WolMultiplayer.Network
{
    // News that is about one wizard and nothing else, host to guests:
    //   DeathCheated 0x49: a relic has kept this wizard alive, see RelicChance.
    //   [u8 slot][u8 which: 0 = the one that may ignore a death, 1 = the crown that does so once in a level]
    //   PlatFound 0x4D: this wizard's relic has found platinum on the map ("!" over the wizard), see RelicChance.
    //   [u8 slot]
    // Uses no Unity type.
    internal static class SlotNewsWire
    {
        private const int MaxSlot = 3;

        internal static byte[] Write(byte slot) => new[] { slot };

        internal static byte Read(byte[] data)
        {
            if (data.Length != 1 || data[0] > MaxSlot) throw new InvalidDataException("one slot 0..3 expected");
            return data[0];
        }

        internal static byte[] WriteDeath(byte slot, bool crown) => new[] { slot, (byte)(crown ? 1 : 0) };

        internal static byte ReadDeath(byte[] data, out bool crown)
        {
            if (data.Length != 2 || data[0] > MaxSlot || data[1] > 1) throw new InvalidDataException("one slot 0..3 and which relic expected");
            crown = data[1] == 1;
            return data[0];
        }
    }
}

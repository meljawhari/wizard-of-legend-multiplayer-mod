using System.IO;

namespace WolMultiplayer.Network
{
    internal struct VortexCatch
    {
        public byte Slot;    // the wizard that was caught
        public ushort Enemy; // id of the boss
        public byte State;   // the number of his state
    }

    // VortexCatch 0x4A, host to guests: the air boss's vortex has caught this wizard, see VortexSync.
    //   [u8 slot][u16 enemy id][u8 state]
    // Uses no Unity type.
    internal static class VortexCatchWire
    {
        private const int MaxSlot = 3, Size = 4;

        internal static byte[] Write(VortexCatch word) =>
            new[] { word.Slot, (byte)word.Enemy, (byte)(word.Enemy >> 8), word.State };

        internal static VortexCatch Read(byte[] data)
        {
            if (data.Length != Size || data[0] > MaxSlot) throw new InvalidDataException("vortex: slot 0..3, enemy and state expected");
            return new VortexCatch { Slot = data[0], Enemy = (ushort)(data[1] | data[2] << 8), State = data[3] };
        }

        /// <summary>
        /// Guest: whether the boss must first end his wind-up. A catch before the vortex has begun lets go of its picture,
        /// which his state still uses when the wind-up is over.
        /// </summary>
        internal static bool EndsWindupFirst(bool vortexBegun) => !vortexBegun;
    }
}

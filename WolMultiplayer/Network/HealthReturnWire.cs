using System.IO;

namespace WolMultiplayer.Network
{
    // HealthReturn 0x6B, host to guests: what is seen and heard of the health that a wizard gets back by itself (the outfit Fall).
    // [u8 slot][u8 step]. Uses no Unity type.
    internal static class HealthReturnWire
    {
        internal const byte Begins = 0; // the glow, with the sound and the burst of a heal
        internal const byte Rises = 1;  // the sound of every fifth point
        internal const byte Ends = 2;   // the glow goes out: the wizard is full, struck or down
        internal const byte Through = 3; // the count is through before that: it goes out with a sound and a burst
        internal const byte Glows = 4;  // it glows since a while, without a sound or a burst: for who has just joined
        private const int MaxSlot = 3, PointsForASound = 5; // the game's own

        internal static byte[] Write(int slot, byte step) => new[] { (byte)slot, step };

        internal static void Read(byte[] data, out int slot, out byte step)
        {
            if (data.Length != 2) throw new InvalidDataException($"health return: {data.Length} bytes");
            slot = data[0];
            step = data[1];
            if (slot > MaxSlot) throw new InvalidDataException($"slot {slot}");
            if (step > Glows) throw new InvalidDataException($"step {step} of a health return");
        }

        /// <summary>Host: does the game sound now? Its count of the points that came back, before and after a frame. It is put to 0 as the wait begins, which is no sound.</summary>
        internal static bool Sounds(int before, int after) => after > before && after % PointsForASound == 0;
    }
}

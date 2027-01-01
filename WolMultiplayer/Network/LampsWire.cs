using System.IO;

namespace WolMultiplayer.Network
{
    // BossLamps 0x42, host to guests: the lamps of the last boss's room are there, see LastBossLamps.
    //   [u16 which lamps still stand, bit 0 = the room's first]
    // Uses no Unity type.
    internal static class LampsWire
    {
        internal const int MaxLamps = 16;

        internal static byte[] Write(ushort standing) => new[] { (byte)standing, (byte)(standing >> 8) };

        internal static ushort Read(byte[] data)
        {
            if (data.Length != 2) throw new InvalidDataException($"lamps in {data.Length} bytes");
            return (ushort)(data[0] | data[1] << 8);
        }

        internal static bool Stands(ushort standing, int lamp) => lamp >= MaxLamps || (standing >> lamp & 1) != 0;
    }
}

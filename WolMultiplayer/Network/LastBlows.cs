using System.IO;

namespace WolMultiplayer.Network
{
    // LastBlows 0x67, host to one guest that has just joined, and to all a moment after each such hit (HitNews.ToTell): for each slot the number of the last hit
    // that stunned or froze its wizard, 0 = nothing to say.
    // [u16]*4. The names of casts and swings are made with it (HandWord, SwingCount), so a screen without it knows none by its name. Uses no Unity type.
    internal static class LastBlows
    {
        internal static byte[] Write(ushort[] numbers)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                foreach (ushort number in numbers) w.Write(number);
                return ms.ToArray();
            }
        }

        internal static ushort[] Read(byte[] data, int slots)
        {
            if (data.Length != 2 * slots) throw new InvalidDataException($"last blows: {data.Length} bytes");
            var numbers = new ushort[slots];
            for (int i = 0; i < slots; i++) numbers[i] = (ushort)(data[2 * i] | data[2 * i + 1] << 8);
            return numbers;
        }
    }
}

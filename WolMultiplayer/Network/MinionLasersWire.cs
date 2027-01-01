using System;
using System.IO;

namespace WolMultiplayer.Network
{
    // MinionLasers 0x3E, host to guests: the big minion of the chaos signature has fired, see MinionLasers.
    //   [u16 minion id][u8 n]{[u16 direction]}*n        direction: 65536 steps for a full turn
    // Uses no Unity type.
    internal static class MinionLasersWire
    {
        internal const int Most = 32;
        private const double StepsPerTurn = 65536.0;

        internal static ushort Direction(float x, float y) => (ushort)(int)Math.Round(Math.Atan2(y, x) / (2 * Math.PI) * StepsPerTurn);

        internal static void Vector(ushort direction, out float x, out float y)
        {
            double angle = direction / StepsPerTurn * 2 * Math.PI;
            x = (float)Math.Cos(angle);
            y = (float)Math.Sin(angle);
        }

        internal static byte[] Write(int minion, ushort[] directions)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                int count = Math.Min(directions.Length, Most);
                w.Write((ushort)minion);
                w.Write((byte)count);
                for (int i = 0; i < count; i++) w.Write(directions[i]);
                return ms.ToArray();
            }
        }

        internal static ushort[] Read(byte[] data, out int minion)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                minion = r.ReadUInt16();
                int count = r.ReadByte();
                if (count == 0 || count > Most) throw new InvalidDataException($"{count} lasers");
                var directions = new ushort[count];
                for (int i = 0; i < count; i++) directions[i] = r.ReadUInt16();
                if (ms.Position != ms.Length) throw new InvalidDataException("lasers: bytes left over");
                return directions;
            }
        }
    }
}

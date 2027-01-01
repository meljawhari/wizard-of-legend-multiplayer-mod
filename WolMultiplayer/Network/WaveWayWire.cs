using System.IO;

namespace WolMultiplayer.Network
{
    internal struct WavePlace
    {
        public int Number;  // of the wave, see WaveNumbers
        public ushort Step; // which piece of it
        public float X, Y;  // where that came up
        public byte Way;    // SharedRun.Way
        public byte Pace;   // how far it goes with each piece, see PaceOf
    }

    // WaveWay 0x65, host to guests, unreliable: where a piece of a wave that steers, or of a straight one of a wizard, came up, see WaveWays.
    // Also where each piece of a trail came up that an enemy lays as it dashes: way and length are 0 then (TrailPlaces).
    //   [i32 number of the wave][u16 which piece][f32 x][f32 y][u8 which way it goes, a full turn = 256][u8 how long its heading is, 100 = 1]
    // Uses no Unity type.
    internal static class WaveWayWire
    {
        private const int Size = 16;
        private const float PaceSteps = 100f;

        /// <summary>A wave that turns round goes in shorter steps meanwhile: its heading is the mean of several and seldom 1 long.</summary>
        internal static byte PaceOf(float length) => WireFit.Byte("pace of a wave", (int)System.Math.Round(length * PaceSteps));
        internal static float LengthOf(byte pace) => pace / PaceSteps;

        internal static byte[] Write(WavePlace one)
        {
            using (var ms = new MemoryStream(Size))
            using (var w = new BinaryWriter(ms))
            {
                w.Write(one.Number);
                w.Write(one.Step);
                w.Write(one.X);
                w.Write(one.Y);
                w.Write(one.Way);
                w.Write(one.Pace);
                return ms.ToArray();
            }
        }

        internal static WavePlace Read(byte[] data)
        {
            if (data.Length != Size) throw new InvalidDataException($"WaveWay of {data.Length} bytes");
            using (var r = new BinaryReader(new MemoryStream(data)))
                return new WavePlace { Number = r.ReadInt32(), Step = r.ReadUInt16(), X = WireRead.Finite(r), Y = WireRead.Finite(r), Way = r.ReadByte(), Pace = r.ReadByte() };
        }
    }
}

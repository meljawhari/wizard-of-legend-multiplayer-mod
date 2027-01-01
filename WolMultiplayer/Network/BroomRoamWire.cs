using System.IO;

namespace WolMultiplayer.Network
{
    internal struct BroomRoam
    {
        public int Broom;   // which one, by where it stood at first
        public float X, Y;  // where this roam starts
        public int Seed;    // of the dice that say how fast and how long
        public float WayX, WayY; // which way, one unit long
    }

    // BroomRoam 0x48, host to guests: a broom of the hub starts to sweep again, see BroomSync.
    //   [i32 broom][f32 x][f32 y][i32 seed][f32 way x][f32 way y]
    // Uses no Unity type.
    internal static class BroomRoamWire
    {
        internal static byte[] Write(BroomRoam roam)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(roam.Broom);
                w.Write(roam.X);
                w.Write(roam.Y);
                w.Write(roam.Seed);
                w.Write(roam.WayX);
                w.Write(roam.WayY);
                return ms.ToArray();
            }
        }

        internal static BroomRoam Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var roam = new BroomRoam { Broom = r.ReadInt32(), X = WireRead.Finite(r), Y = WireRead.Finite(r), Seed = r.ReadInt32(), WayX = WireRead.Finite(r), WayY = WireRead.Finite(r) };
                if (ms.Position != ms.Length) throw new InvalidDataException("broom: bytes left over");
                return roam;
            }
        }
    }
}

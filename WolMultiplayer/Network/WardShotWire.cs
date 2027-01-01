using System.IO;

namespace WolMultiplayer.Network
{
    internal struct WardShot
    {
        public byte Owner;           // the wizard whose ward it is
        public float X, Y;           // where the ward stands
        public float TargetX, TargetY;
    }

    // WardShot 0x3F, host to guests: a wizard's Chaos Ward has thrown its cluster at somebody, see WardShots.
    //   [u8 owner][f32 x][f32 y][f32 target x][f32 target y]
    // Uses no Unity type.
    internal static class WardShotWire
    {
        private const int MaxSlot = 3;

        internal static byte[] Write(WardShot shot)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(shot.Owner);
                w.Write(shot.X);
                w.Write(shot.Y);
                w.Write(shot.TargetX);
                w.Write(shot.TargetY);
                return ms.ToArray();
            }
        }

        internal static WardShot Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var shot = new WardShot
                {
                    Owner = r.ReadByte(), X = WireRead.Finite(r), Y = WireRead.Finite(r), TargetX = WireRead.Finite(r), TargetY = WireRead.Finite(r)
                };
                if (shot.Owner > MaxSlot) throw new InvalidDataException($"ward of slot {shot.Owner}");
                if (ms.Position != ms.Length) throw new InvalidDataException("ward: bytes left over");
                return shot;
            }
        }
    }
}

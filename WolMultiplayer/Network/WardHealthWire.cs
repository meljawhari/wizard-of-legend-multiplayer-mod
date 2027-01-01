using System.IO;

namespace WolMultiplayer.Network
{
    // What a blow has left of a ward's health, see WardHealth.cs.
    internal struct WardLeft
    {
        public byte Owner;    // the wizard whose it is
        public float X, Y;    // where it stands
        public int Number;    // the same on every screen (AttackDice.SeedOf); 0 or none here (made for somebody who came back): by owner and place
        public ushort Health; // 0: it falls
        public Blows Blows;   // the number over it and how they looked
    }

    // WardHealth 0x63, host to guests.
    //   [u8 owner][f32 x][f32 y][i32 number][u16 health][blows, see BlowsWire]
    // Uses no Unity type.
    internal static class WardHealthWire
    {
        private const int MaxSlot = 3;

        internal static byte[] Write(WardLeft news)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(news.Owner);
                w.Write(news.X);
                w.Write(news.Y);
                w.Write(news.Number);
                w.Write(news.Health);
                BlowsWire.Write(w, news.Blows);
                return ms.ToArray();
            }
        }

        internal static WardLeft Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var news = new WardLeft { Owner = r.ReadByte(), X = WireRead.Finite(r), Y = WireRead.Finite(r), Number = r.ReadInt32(), Health = r.ReadUInt16() };
                if (news.Owner > MaxSlot) throw new InvalidDataException($"ward of slot {news.Owner}");
                news.Blows = BlowsWire.Read(r);
                if (ms.Position != ms.Length) throw new InvalidDataException("ward: bytes left over");
                return news;
            }
        }
    }
}

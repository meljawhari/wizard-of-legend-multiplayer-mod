using System.IO;

namespace WolMultiplayer.Network
{
    internal struct StoreGoods
    {
        public bool Sold, Sale, Empowered;
        public int Price;
        public string Id; // empty for a healing potion, and when sold
    }

    internal sealed class StoreStockNews
    {
        public bool NewFloor;
        public float X, Y;
        public StoreGoods Goods;
    }

    // StoreStock 0x24, host to guests, reliable. Uses no Unity type.
    //   [u8 0]                                                             new floor, forget every shelf
    //   [u8 1][f32 x][f32 y][u8 flags][i32 price][string id <= 64 bytes]   what is on a shelf now
    internal static class StoreStockWire
    {
        internal const int MaxIdLength = 64;
        internal const int MaxPrice = 1000000;
        private const byte KindNewFloor = 0, KindShelf = 1;
        private const byte FlagSold = 1, FlagSale = 2, FlagEmpowered = 4;

        internal static byte[] WriteNewFloor() => new[] { KindNewFloor };

        internal static byte[] Write(float x, float y, StoreGoods g)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(KindShelf);
                w.Write(x);
                w.Write(y);
                w.Write((byte)((g.Sold ? FlagSold : 0) | (g.Sale ? FlagSale : 0) | (g.Empowered ? FlagEmpowered : 0)));
                w.Write(g.Price);
                w.Write(g.Id);
                return ms.ToArray();
            }
        }

        internal static StoreStockNews Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                byte kind = r.ReadByte();
                if (kind > KindShelf) throw new InvalidDataException("unknown kind " + kind);
                var news = new StoreStockNews { NewFloor = kind == KindNewFloor };
                if (!news.NewFloor)
                {
                    news.X = WireRead.Finite(r);
                    news.Y = WireRead.Finite(r);
                    byte flags = r.ReadByte();
                    news.Goods = new StoreGoods
                    {
                        Sold = (flags & FlagSold) != 0,
                        Sale = (flags & FlagSale) != 0,
                        Empowered = (flags & FlagEmpowered) != 0,
                        Price = r.ReadInt32(),
                        Id = WireRead.Name(r, MaxIdLength),
                    };
                    if (flags > (FlagSold | FlagSale | FlagEmpowered) || news.Goods.Price < 0 || news.Goods.Price > MaxPrice)
                        throw new InvalidDataException($"flags {flags}, price {news.Goods.Price}");
                }
                if (ms.Position != ms.Length) throw new InvalidDataException("bytes left over");
                return news;
            }
        }
    }
}

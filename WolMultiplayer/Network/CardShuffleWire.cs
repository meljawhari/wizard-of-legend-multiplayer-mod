using System.IO;

namespace WolMultiplayer.Network
{
    internal enum CardShuffleKind : byte
    {
        NewFloor = 0, // forget every shuffler
        Shuffle = 1,  // a shuffle began, or (Over) is already done
        Pick = 2      // the wizard took one of the cards
    }

    internal sealed class CardShuffleNews
    {
        internal const int Cards = 5;

        public CardShuffleKind Kind;
        public float X, Y;                      // the shuffler
        public byte Slot;                       // the wizard who plays
        public bool Token, Over;                // paid with a token; nothing left to animate
        public byte Picks;                      // cards taken so far
        public byte[] Order = new byte[Cards];  // card i ends up at place Order[i]
        public string Paid = "";                // the arcana taken as payment

        /// <summary>Guest: is this the oldest news of its shuffler? The news of one that is not there yet, or still shuffles, must not
        /// keep another's waiting.</summary>
        internal static bool IsNext(System.Collections.Generic.List<CardShuffleNews> news, int at, float samePlace)
        {
            for (int i = 0; i < at; i++)
            {
                float dx = news[i].X - news[at].X, dy = news[i].Y - news[at].Y;
                if (dx * dx + dy * dy <= samePlace * samePlace) return false;
            }
            return true;
        }
    }

    // CardShuffle 0x34. Uses no Unity type.
    //   guest to host: empty, "my wizard wants to play at the shuffler it stands at"
    //   host to guests: [u8 kind]
    //     Shuffle: [f32 x][f32 y][u8 slot][u8 flags][u8 picks][5 x u8 place][string paid <= 64 bytes]
    //     Pick:    [f32 x][f32 y]
    internal static class CardShuffleWire
    {
        internal const int MaxName = 64; // bytes
        private const byte FlagToken = 1, FlagOver = 2;
        private const int MaxSlot = 3;

        internal static byte[] Write(CardShuffleNews news)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)news.Kind);
                if (news.Kind == CardShuffleKind.NewFloor) return ms.ToArray();
                w.Write(news.X);
                w.Write(news.Y);
                if (news.Kind == CardShuffleKind.Pick) return ms.ToArray();
                w.Write(news.Slot);
                w.Write((byte)((news.Token ? FlagToken : 0) | (news.Over ? FlagOver : 0)));
                w.Write(news.Picks);
                w.Write(news.Order);
                w.Write(news.Paid);
                return ms.ToArray();
            }
        }

        internal static CardShuffleNews Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var news = new CardShuffleNews { Kind = (CardShuffleKind)r.ReadByte() };
                if (news.Kind > CardShuffleKind.Pick) throw new InvalidDataException($"card shuffle kind {news.Kind}");
                if (news.Kind != CardShuffleKind.NewFloor)
                {
                    news.X = WireRead.Finite(r);
                    news.Y = WireRead.Finite(r);
                }
                if (news.Kind == CardShuffleKind.Shuffle) ReadShuffle(r, news);
                if (ms.Position != ms.Length) throw new InvalidDataException("card shuffle: bytes left over");
                return news;
            }
        }

        private static void ReadShuffle(BinaryReader r, CardShuffleNews news)
        {
            news.Slot = r.ReadByte();
            byte flags = r.ReadByte();
            news.Picks = r.ReadByte();
            if (news.Slot > MaxSlot || flags > (FlagToken | FlagOver) || news.Picks > CardShuffleNews.Cards)
                throw new InvalidDataException($"card shuffle of slot {news.Slot}, flags {flags}, {news.Picks} picks");
            news.Token = (flags & FlagToken) != 0;
            news.Over = (flags & FlagOver) != 0;
            var taken = new bool[CardShuffleNews.Cards];
            for (int i = 0; i < news.Order.Length; i++)
            {
                byte place = r.ReadByte();
                if (place >= taken.Length || taken[place]) throw new InvalidDataException("card shuffle order");
                taken[place] = true;
                news.Order[i] = place;
            }
            news.Paid = WireRead.Name(r, MaxName);
        }
    }
}

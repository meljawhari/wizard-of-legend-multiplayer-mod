using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    // A likeness of ice that blows have broken, or met without breaking it, see IceDecoys.cs.
    internal struct DecoyFell
    {
        internal const byte Nobody = 0xFF; // an enemy's

        public byte Owner;         // the wizard whose it is, or Nobody
        public float X, Y;         // where it stood
        public int Number;         // the same on every screen (AttackDice.SeedOf), by which it is told apart; 0: by the place (the shark's bait)
        public bool Struck;        // by a blow that came from a place
        public float FromX, FromY; // it strikes back there
        public bool Stands;        // these blows did not break it (the shark's bait has 9999 health); then Struck is false
        public Blows Blows;        // the number over it and how they looked
    }

    // DecoyFell 0x58, host to guests.
    //   [u8 owner][f32 x][f32 y][i32 number][u8 1: struck, 2: it stands], struck [f32 from x][f32 from y]; [blows, see BlowsWire]
    // Uses no Unity type.
    internal static class DecoyFellWire
    {
        private const int MaxSlot = 3;
        private const byte WasStruck = 1, StandsOn = 2;

        internal static byte[] Write(DecoyFell news)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(news.Owner);
                w.Write(news.X);
                w.Write(news.Y);
                w.Write(news.Number);
                w.Write(news.Stands ? StandsOn : news.Struck ? WasStruck : (byte)0);
                if (news.Struck && !news.Stands)
                {
                    w.Write(news.FromX);
                    w.Write(news.FromY);
                }
                BlowsWire.Write(w, news.Blows);
                return ms.ToArray();
            }
        }

        internal static DecoyFell Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var news = new DecoyFell { Owner = r.ReadByte(), X = WireRead.Finite(r), Y = WireRead.Finite(r), Number = r.ReadInt32() };
                if (news.Owner > MaxSlot && news.Owner != DecoyFell.Nobody) throw new InvalidDataException($"decoy of slot {news.Owner}");
                byte struck = r.ReadByte();
                if (struck > StandsOn) throw new InvalidDataException("decoy: neither struck nor not: " + struck);
                news.Struck = struck == WasStruck;
                news.Stands = struck == StandsOn;
                if (news.Struck)
                {
                    news.FromX = WireRead.Finite(r);
                    news.FromY = WireRead.Finite(r);
                }
                news.Blows = BlowsWire.Read(r);
                if (ms.Position != ms.Length) throw new InvalidDataException("decoy: bytes left over");
                return news;
            }
        }
    }

    /// <summary>Which of the decoys here the host means. Uses no Unity type.</summary>
    internal static class DecoyChoice
    {
        internal const float Reach = 2.5f; // the two of an upgraded Ice Dash stand five units apart

        internal struct One
        {
            public byte Owner;
            public float X, Y;
            public int Number; // see DecoyFell.Number
        }

        /// <returns>Its index, or -1: none of this owner stands near that place.</returns>
        internal static int Find(List<One> here, DecoyFell news)
        {
            int best = -1, its = 0;
            foreach (var one in here)
                if (one.Owner == news.Owner) its++;
            float most = Closest.Limit(its, Reach);
            double least = most * most;
            for (int i = 0; i < here.Count; i++)
            {
                float dx = here[i].X - news.X, dy = here[i].Y - news.Y;
                double away = Closest.Between(here[i].Number, news.Number, dx * dx + dy * dy);
                if (here[i].Owner != news.Owner || away >= least) continue;
                least = away;
                best = i;
            }
            return best;
        }
    }
}

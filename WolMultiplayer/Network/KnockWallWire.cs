using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    // The numbers go over the wire.
    internal enum WallEvent : byte
    {
        Struck, // somebody's blow sends it another way
        Met,    // it touched somebody: slower from here, and harmless
        Bursts, // here, at the end of its time
        Broken, // here, before that and without a burst: blows used up its health
        Course  // it flies here, so fast and this way: said when it has met a wall, a wizard or another one, and ten times a second
    }

    // A wall of the earth boss (EarthBossWallWave), see KnockWallSync.
    internal struct KnockWall
    {
        public WallEvent What;
        public ushort Enemy; // whose wave
        public byte Number;  // which one of the wave
        public float Age;    // of the wave, in its game's time
        public float X, Y;
        public float SincePunch;    // struck, met, course: so long after the boss sent it off
        public float DirX, DirY;    // struck: this way; met, course: its speed from here
        public string? Category;    // struck: whose blow
        public int Damage;
        public float Force;
        public bool Dust;    // broken: it was still flying, and leaves some behind

        internal bool HasWay => What <= WallEvent.Met || What == WallEvent.Course;
    }

    // KnockWall 0x55, host to guests: what happened to a flying wall of the earth boss.
    //   [u8 what][u16 enemy][u8 number][f32 age][f32 x][f32 y], struck, met and course [f32 since the punch][f32 way x][f32 way y], struck [str whose][i32 damage][f32 force], broken [bool dust]
    // Uses no Unity type.
    internal static class KnockWallWire
    {
        private const int MostOfName = 40;

        internal static byte[] Write(KnockWall news)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)news.What);
                w.Write(news.Enemy);
                w.Write(news.Number);
                w.Write(news.Age);
                w.Write(news.X);
                w.Write(news.Y);
                if (news.HasWay)
                {
                    w.Write(news.SincePunch);
                    w.Write(news.DirX);
                    w.Write(news.DirY);
                }
                if (news.What == WallEvent.Struck)
                {
                    w.Write(news.Category ?? "");
                    w.Write(news.Damage);
                    w.Write(news.Force);
                }
                if (news.What == WallEvent.Broken) w.Write(news.Dust);
                return ms.ToArray();
            }
        }

        internal static KnockWall Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var news = new KnockWall
                {
                    What = (WallEvent)r.ReadByte(), Enemy = r.ReadUInt16(), Number = r.ReadByte(),
                    Age = WireRead.Finite(r), X = WireRead.Finite(r), Y = WireRead.Finite(r)
                };
                if (news.What > WallEvent.Course) throw new InvalidDataException($"wall event {news.What}");
                if (news.HasWay)
                {
                    news.SincePunch = WireRead.Finite(r);
                    news.DirX = WireRead.Finite(r);
                    news.DirY = WireRead.Finite(r);
                }
                if (news.What == WallEvent.Struck)
                {
                    news.Category = WireRead.Name(r, MostOfName);
                    news.Damage = r.ReadInt32();
                    news.Force = WireRead.Finite(r);
                }
                if (news.What == WallEvent.Broken) news.Dust = r.ReadBoolean();
                if (ms.Position != ms.Length) throw new InvalidDataException("wall: bytes left over");
                return news;
            }
        }
    }

    /// <summary>
    /// Between its events each screen flew a wall by its own physics. Three wizards stood in the way of a row at once: the walls glanced off them and off each other, each
    /// screen's another way, and a wall was up to 10 units from the host's and pushed the copy of a wizard aside (playthrough-loop 2026-12-29_21-47-35, 1992 s).
    /// Uses no Unity type.
    /// </summary>
    internal static class WallCourse
    {
        internal const float EverySec = 0.1f;
        internal const float Turned = 0.985f; // cosine of 10 degrees
        internal const float Slow = 1f;       // units a second: it lies as good as still, and its way means nothing
        internal const float Off = 0.5f;      // what one frame makes at 30 units a second

        /// <summary>Host: whether to say how it flies, so long after the last word, in which it flew that way.</summary>
        internal static bool IsDue(float saidX, float saidY, float x, float y, float sinceSec)
        {
            float speed = Length(x, y), said = Length(saidX, saidY);
            if (speed < Slow) return said >= Slow; // it has stopped, once
            return sinceSec >= EverySec || said < Slow || (saidX * x + saidY * y) / (said * speed) < Turned;
        }

        /// <summary>Guest: where the host's is by now, so long after the word.</summary>
        internal static void Now(KnockWall news, float lateSec, out float x, out float y)
        {
            float late = lateSec < 0f ? 0f : lateSec > EverySec ? EverySec : lateSec;
            x = news.X + news.DirX * late;
            y = news.Y + news.DirY * late;
        }

        /// <summary>Guest: whether its own flies elsewhere or otherwise. Else it is left alone and does not tremble.</summary>
        internal static bool Differs(float x, float y, float wayX, float wayY, float hostX, float hostY, float hostWayX, float hostWayY) =>
            Length(x - hostX, y - hostY) > Off || IsDue(wayX, wayY, hostWayX, hostWayY, 0f);

        private static float Length(float x, float y) => (float)System.Math.Sqrt(x * x + y * y);
    }

    /// <summary>
    /// Guest: what the host said about one wall, in order. The guest's boss is a little behind the host's, so each waits until the
    /// guest's wave is as old as the host's was. A blow and a touch wait until the wall has flown as long as the host's had: the two bosses
    /// do not punch at quite the same age, and a wall that flew on for one frame more threw the guest's own wizard 5 units
    /// (attack-meets 2026-12-28_04-33-27, 395.4 s). Uses no Unity type.
    /// </summary>
    internal sealed class WallStory
    {
        internal const float LateSec = 0.3f; // so long after that without the punch: the guest's boss will not punch any more

        private const float MostLate = 1f;

        /// <summary>Whether news of this age can be about a wall of a wave that is so old here. If not, that wave is the one before.</summary>
        internal static bool CanBeOf(float waveAge, float newsAge) => waveAge <= newsAge + MostLate;

        private readonly Queue<KnockWall> _told = new Queue<KnockWall>();

        internal void Add(KnockWall news) => _told.Enqueue(news);

        /// <param name="age">Of the guest's wave.</param>
        /// <param name="sincePunch">How long ago the guest's boss sent the wall off; null: not yet. A blow or a touch comes only after that.</param>
        internal bool Next(float age, float? sincePunch, out KnockWall news)
        {
            news = default(KnockWall);
            if (_told.Count == 0) return false;
            var first = _told.Peek();
            bool waits = !first.HasWay ? age < first.Age
                : sincePunch != null ? sincePunch.Value < first.SincePunch : age < first.Age + LateSec;
            if (waits) return false;
            news = _told.Dequeue();
            return true;
        }
    }
}

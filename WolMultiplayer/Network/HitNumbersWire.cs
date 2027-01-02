using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    internal enum NumberColor : byte { White, Grey, Wizard, Boosted, Reduced, Heal, HealOnArrival }

    // What stands over an enemy or a wizard after a hit. Uses no Unity type.
    internal struct HitNumber
    {
        internal const ushort Wizards = 0xFF00; // the target of slot n is Wizards + n; below it is an enemy's id

        public ushort Target;
        public bool Guard;      // the word "Guard" instead of a number
        public bool Blank;      // nothing at all: only Sum needs it, it is never sent
        public int Damage;
        public NumberColor Color;
        public bool Shielded, Critical, FromLeft;
        public byte Icon;       // 0 none, 1 more, 2 less
        public byte Size;       // 0 to 255: the game shows it 1 to 1.5 times as large
        public bool Partner;    // over the one that fights beside this enemy and has no health of its own (HitLook.Partner). Never a heal
        // Of a heal (color Heal, of a wizard or an enemy that heals itself, or HealOnArrival: a wizard's as the floor began, so it waits for a guest
        // that still loads): Critical it was doubled, Shielded it is at full health now, FromLeft drawn with the green star.
        internal bool IsHeal => Color >= NumberColor.Heal;

        // Of a heal, in Icon: a blow in the same frame has the number, but the game sounds the heal all the same.
        private const byte OnlyHeard = 1;
        internal bool IsOnlyHeard => IsHeal && Icon == OnlyHeard;

        internal static ushort OfWizard(int slot) => (ushort)(Wizards + slot);
        internal bool IsWizard => Target >= Wizards;

        /// <summary>A number is seen for half a second: after that the host's is gone, and one that comes later would tell of an old hit.</summary>
        internal const float SeenSec = 0.5f;

        /// <summary>Guest: whether news of a hit still belongs to a death that this screen showed so long ago.</summary>
        internal static bool StillBelongs(float sinceItsDeath) => sinceItsDeath >= 0f && sinceItsDeath <= SeenSec;

        /// <summary>
        /// Guest: whether the one over whom a hit is shown stands here. The partner of the lightning boss is made only as his statue bursts, on each screen by its own
        /// clock, so the word of the first blow on her can be here before she is: it waits for her.
        /// </summary>
        internal static Arrival ArrivalOver(Arrival enemy, bool onPartner, bool partnerIsHere) =>
            enemy == Arrival.Here && onPartner && !partnerIsHere ? Arrival.ToCome : enemy;

        /// <summary>
        /// The game shows one number for each target and frame (OverheadNumberPool.SumAllNumbers): those of the first
        /// one's color are added up, the others are not shown. A heal after a blow stays for its sound: the friends heard none
        /// (moments-2 2026-12-28_13-30-48, shot.strike.heal.guest).
        /// </summary>
        internal static void Sum(List<HitNumber> frame, HitNumber next)
        {
            int i = frame.FindIndex(n => n.Target == next.Target && n.Partner == next.Partner);
            if (i < 0) { frame.Add(next); return; }
            var sum = frame[i];
            if (next.IsHeal && !sum.IsHeal)
            {
                next.Icon = OnlyHeard;
                int heard = frame.FindIndex(n => n.Target == next.Target && n.IsHeal);
                if (heard < 0) { frame.Add(next); return; }
                var both = frame[heard];
                both.Damage += next.Damage;
                both.Critical |= next.Critical;
                both.Shielded |= next.Shielded;
                frame[heard] = both;
                return;
            }
            if (sum.Color != next.Color || sum.Guard || sum.Blank || next.Guard || next.Blank) return;
            sum.Damage += next.Damage;
            if (next.Size > sum.Size) sum.Size = next.Size;
            sum.Critical |= next.Critical;
            if (sum.IsHeal) sum.Shielded |= next.Shielded;
            frame[i] = sum;
        }
    }

    internal enum SparkSize : byte { None, Small, Medium, Large }

    // What else a hit on an enemy looks and sounds like. Uses no Unity type.
    internal struct HitLook
    {
        internal const byte MostElement = 9; // of the game's ElementType
        internal const int Directions = 64;

        public ushort Enemy;
        public byte Element;   // of a hit that a shield took, which looks alike with every element: 1 if some of the shield is left, else 0
        public bool Critical, Guarded, Shielded, FromStatus; // FromStatus: burning, poison and the like
        public bool Armored;   // an enemy that is not coloured by a blow, as a boss with his armor on. Not in Bits: a thing of the room knows that itself
        public bool Partner;   // on the one that fights beside this enemy and has no health of its own. Not in Bits either
        public SparkSize Spark;
        public byte From; // where the attacker is, one of 64 directions
        public short X, Y; // where the one that was hit stood on the host, in 1/16 of a unit. Not in Bits: a thing of the room stands still

        public BlowBurst Burst; // the fire that a Fire Arc or a fire orb made there. Not in Bits: for a thing of the room see PropSync.BurstOfAnArc

        internal const float PerUnit = 16f; // so up to 2047 units from the middle; the largest floors have some hundred

        internal static short Told(float place) => (short)System.Math.Round(WireFit.Within("place of a hit", place * PerUnit, short.MinValue, short.MaxValue));

        internal enum Spot : byte { AsTheNewsCame, Now, Hosts }

        private const float SameUnits = 1f; // a walk is less than that behind the host's

        /// <summary>
        /// Guest: where spark and sound of the host's hit belong. At the body if it was where the host's stood, as the news came or by now; the copy can have
        /// gone on since, or may still have to make the jump that the host's made just before the blow. Else at the host's place.
        /// </summary>
        /// <param name="offThen">Units from the host's place as the news came; below 0: it did not stand here yet.</param>
        internal static Spot WhereShown(float offThen, float offNow)
        {
            if (offThen >= 0f && offThen <= SameUnits && offThen <= offNow) return Spot.AsTheNewsCame;
            return offNow <= SameUnits ? Spot.Now : Spot.Hosts;
        }

        /// <summary>The game has a sound of its own for each blow that a shield outlasts.</summary>
        internal bool ShieldHolds => Shielded && Element != 0;

        /// <summary>The look in two bytes, never 0. Without whom it is on.</summary>
        internal ushort Bits => (ushort)((Element | (Critical ? 16 : 0) | (Guarded ? 32 : 0) | (Shielded ? 64 : 0) | (FromStatus ? 128 : 0)
                                          | (int)Spark << 8 | From << 10) ^ Unused);

        internal static HitLook Of(ushort bits)
        {
            int what = bits ^ Unused;
            if ((what & 15) > MostElement) throw new InvalidDataException($"look of a hit with element {what & 15}");
            return new HitLook
            {
                Element = (byte)(what & 15), Critical = (what & 16) != 0, Guarded = (what & 32) != 0, Shielded = (what & 64) != 0,
                FromStatus = (what & 128) != 0, Spark = (SparkSize)(what >> 8 & 3), From = (byte)(what >> 10)
            };
        }

        private const int Unused = 15; // no element has this number

        internal static byte DirectionOf(float x, float y) =>
            (byte)((int)System.Math.Round(System.Math.Atan2(y, x) / (2 * System.Math.PI) * Directions) & Directions - 1);

        internal static double AngleOf(byte direction) => direction * 2 * System.Math.PI / Directions;

        /// <summary>By the game's own limits.</summary>
        internal static SparkSize SparkOf(int damage) => damage > 49 ? SparkSize.Large : damage > 24 ? SparkSize.Medium : SparkSize.Small;
    }

    // HitNumbers 0x46, host to guests, unreliable, sent 4 times within 0.3 s (RepeatedNews): the numbers of one frame.
    //   [u16 number][u8 bits 0-6 n, 7 the host's time stood still for a moment (CritStops)] n x [u16 target][u8 look: bits 0-2 color, 3 shield, 4 critical, 5 from the left, 6-7 icon;
    //                          of a heal 1 = only its sound. Color 7: over the enemy's partner, and its color follows: [u8 color]]
    //                          [u8 size, 1 to 255; 0 = the word "Guard"][var damage, unless "Guard"]
    //   [u8 m], then m x, one for each hit on an enemy: [u16 enemy][u8 bits 0-3 element, 4 critical, 5 guarded, 6 shielded,
    //                          7 from a status effect][u8 bits 0-1 spark, 2-7 from where][u8 bit 0 armored, 1 on its partner, 2-3 its burst (BlowBurst.Kind)]
    //                          [s16 x][s16 y] where it was hit, in 1/16 of a unit ([s8 x][s8 y][s32 shot][u8 nth] of its burst, if any)
    internal static class HitNumbersWire
    {
        // As HitNews: the spark and the sound of a hit or a heal come with it too, and a line can pause for longer than 0.1 s.
        internal static readonly float[] RepeatSec = { 0.03f, 0.1f, 0.3f };
        internal const int Most = 43; // of each in one message, which has to fit into one packet, also with a burst at every one
        private const int StopsBit = 0x80; // n is never that large
        private const int MaxSlot = 3, OnPartner = 7, ShieldBit = 8, CriticalBit = 16, LeftBit = 32, IconShift = 6;
        private static readonly WireReader _reader = new WireReader(); // a fight has a message in nearly every frame, and each comes four times
        private static readonly WireWriter _writer = new WireWriter();

        internal static byte[] Write(ushort number, List<HitNumber> hits, List<HitLook> looks, bool stops = false)
        {
            var w = _writer.Begin();
            w.Write(number);
            w.Write((byte)(hits.Count | (stops ? StopsBit : 0)));
            foreach (var hit in hits)
            {
                w.Write(hit.Target);
                w.Write((byte)((hit.Partner ? OnPartner : (int)hit.Color) | (hit.Shielded ? ShieldBit : 0) | (hit.Critical ? CriticalBit : 0)
                               | (hit.FromLeft ? LeftBit : 0) | hit.Icon << IconShift));
                if (hit.Partner) w.Write((byte)hit.Color);
                w.Write(hit.Guard ? (byte)0 : hit.Size == 0 ? (byte)1 : hit.Size);
                if (hit.Guard) continue;
                uint left = (uint)hit.Damage;
                for (; left >= 0x80; left >>= 7) w.Write((byte)(left | 0x80));
                w.Write((byte)left);
            }
            w.Write((byte)looks.Count);
            foreach (var look in looks)
            {
                w.Write(look.Enemy);
                w.Write((byte)(look.Element | (look.Critical ? 16 : 0) | (look.Guarded ? 32 : 0) | (look.Shielded ? 64 : 0) | (look.FromStatus ? 128 : 0)));
                w.Write((byte)((int)look.Spark | look.From << 2));
                w.Write((byte)((look.Armored ? 1 : 0) | (look.Partner ? 2 : 0) | look.Burst.Kind << 2));
                w.Write(look.X);
                w.Write(look.Y);
                if (look.Burst.Kind != BlowBurst.None) look.Burst.Write(w);
            }
            return _writer.Message();
        }

        internal static List<HitNumber> Read(byte[] data, out ushort number, out List<HitLook> looks) => Read(data, out number, out looks, out _);

        internal static List<HitNumber> Read(byte[] data, out ushort number, out List<HitLook> looks, out bool stops)
        {
            var r = _reader.Over(data);
            number = r.ReadUInt16();
            int count = r.ReadByte();
            stops = (count & StopsBit) != 0;
            count &= ~StopsBit;
            if (count > Most) throw new InvalidDataException($"{count} hit numbers");
            var hits = new List<HitNumber>(count);
            for (int i = 0; i < count; i++)
            {
                ushort target = r.ReadUInt16();
                int look = r.ReadByte();
                bool partner = (look & 7) == OnPartner;
                int color = partner ? r.ReadByte() : look & 7;
                if (partner && (color >= (int)NumberColor.Heal || target >= HitNumber.Wizards)) throw new InvalidDataException($"hit number over the partner of {target}, color {color}");
                byte size = r.ReadByte();
                var hit = new HitNumber
                {
                    Target = target, Guard = size == 0, Size = size, Color = (NumberColor)color, Partner = partner,
                    Shielded = (look & ShieldBit) != 0, Critical = (look & CriticalBit) != 0, FromLeft = (look & LeftBit) != 0,
                    Icon = (byte)(look >> IconShift)
                };
                if (target > HitNumber.Wizards + MaxSlot || hit.Color > NumberColor.HealOnArrival || hit.Color == NumberColor.HealOnArrival && !hit.IsWizard || hit.Icon > 2)
                    throw new InvalidDataException($"hit number of {target}, look {look}");
                if (!hit.Guard) hit.Damage = Damage(r);
                hits.Add(hit);
            }
            count = r.ReadByte();
            if (count > Most) throw new InvalidDataException($"{count} looks of hits");
            looks = new List<HitLook>(count);
            for (int i = 0; i < count; i++)
            {
                ushort enemy = r.ReadUInt16();
                int what = r.ReadByte(), spark = r.ReadByte(), who = r.ReadByte();
                var look = new HitLook
                {
                    Enemy = enemy, Element = (byte)(what & 15), Critical = (what & 16) != 0, Guarded = (what & 32) != 0,
                    Shielded = (what & 64) != 0, FromStatus = (what & 128) != 0, Spark = (SparkSize)(spark & 3), From = (byte)(spark >> 2), Armored = (who & 1) != 0,
                    Partner = (who & 2) != 0, X = r.ReadInt16(), Y = r.ReadInt16()
                };
                if (enemy >= HitNumber.Wizards || look.Element > HitLook.MostElement || who >> 2 > BlowBurst.Last)
                    throw new InvalidDataException($"look of a hit on {enemy}, element {look.Element}");
                if (who >> 2 != BlowBurst.None) look.Burst = BlowBurst.Read(r, who >> 2);
                looks.Add(look);
            }
            if (!_reader.AtEnd) throw new InvalidDataException("hit numbers: bytes left over");
            if (hits.Count + looks.Count == 0 && !stops) throw new InvalidDataException("no hit");
            _reader.Done();
            return hits;
        }

        private static int Damage(BinaryReader r)
        {
            long value = 0;
            for (int shift = 0; shift < 35; shift += 7)
            {
                byte part = r.ReadByte();
                value |= (long)(part & 0x7F) << shift;
                if (part >= 0x80) continue;
                if (value > int.MaxValue) break;
                return (int)value;
            }
            throw new InvalidDataException("hit number too large");
        }
    }
}

using System;
using System.IO;
using System.Text;

namespace WolMultiplayer.Network
{
    [Flags]
    internal enum HitFlags : ushort
    {
        None = 0,
        Invulnerable = 1,     // the wizard could not be hurt at that moment
        Guarded = 2,          // it blocked this one hit
        Stunned = 4,          // it was put into Hurt
        CanStun = 8,
        Critical = 16,
        ShowNumber = 32,
        ShowEffect = 64,
        ShowSpark = 128,
        FromStatus = 256,     // burning, poison and the like
        FixedDamage = 512,
        Parried = 1024,       // guarded by a parry; push is then the way the parry moves
        CastFired = 2048,     // the cast that this hit cuts had done its work on the host: thrown, fired, struck
        IceFollows = 4096,    // a freeze from the same frame had not begun yet, and does after this
        Thaws = 8192,         // the wizard stood in ice, and this hit broke it
        RelicParry = 16384,   // with Parried: EarthArcanaCountItem began it, which looks and sounds otherwise
        Shielded = 32768,     // the wizard's shield took it whole
        All = 65535
    }

    // What the hit started, which the game decides at random.
    [Flags]
    internal enum HitOutcome : byte
    {
        None = 0, Burn = 1, Freeze = 2, Slow = 4, Shock = 8, Poison = 16, Chaos = 32, Root = 64,
        SignatureFollows = 128, // not by chance: this stun ends in the same frame, for the wizard's signature begins out of it (StunnedInput)
        All = 255
    }

    // One hit a wizard took on the host.
    internal sealed class WizardHit
    {
        internal const byte NoAttacker = 0xFF, EnemyAttacker = 0xFE, NoCast = 0xFF, GoesOn = 0xFF; // GoesOn: the blow does not end what the cast began

        public ushort Number;              // counts the host's hits, see HitNews
        public byte Slot;
        public byte Attacker = NoAttacker; // a player's slot, or one of the two above
        public ushort EnemyId;             // with EnemyAttacker
        public ushort Met;                 // the newest input of its player that the wizard had met, see StunnedInput
        public ushort Begun;               // the newest press with which the wizard had begun a cast, see NeverCast.NeverBegan
        public byte Basics;                // the basic casts that the wizard had begun by then, see UncastBasics
        public byte Cut = NoCast;          // the button of the arcana that it was hit out of
        public byte Made;                  // with Cut: the shots that this cast had made by then, or GoesOn
        public byte Held;                  // with Cut: those that it had made too, and that never left the hand
        public float HeldX, HeldY;         // with Held: where the first of those ended, see HandBursts
        public byte Cast;                  // with Cut: which cast since the press, from 1
        public ushort Press;               // with Cut: the input with that press, 0 = not known
        public float CutX, CutY;           // with Cut: where the wizard was, or what it held, see DashEndPlace
        public HitFlags Flags;
        public HitOutcome Effects;
        public HitOutcome Without;         // those of them that did nothing, for a stronger one ran already, see StrongerStatus
        public byte SetOff;                // the relics that it set off, see SetOffRelics.cs
        public byte Element, SubElement;   // ElementType
        public byte EffectLevel;           // of the effect that started
        public byte SkillLevel;
        public byte Faces;                 // FacingDirection of the wizard after the hit, see WizardFacing.cs
        public int Damage;
        public float FromX, FromY, PushX, PushY, Push, Stun, RootSec, FreezeSec;
        public float IceX, IceY;           // with Ices: where the wizard stood on the host, see BeginPlaces
        public bool IceFlies;              // with Ices: it was in the middle of a leap there, which goes on in the ice
        public float ParryX, ParryY;       // with Parried: where the wizard's relics let their answer burst
        public BlowBurst Burst;            // the fire that a Fire Arc or a fire orb made at it, see BlowBursts
        public string Category = "", Skill = "";

        /// <summary>Ice comes of it in the wizard's next picture.</summary>
        internal static bool Ices(HitFlags flags, HitOutcome effects) => (effects & HitOutcome.Freeze) != 0 || (flags & HitFlags.IceFollows) != 0;

        /// <summary>The shield that the copy has while this hit is shown: the game says by it whether the hit sounds, looks and hurts as one on a shield. A guest whose signature
        /// had begun before the news of the blow had its shield up already, and heard the shield take what had hurt it on the host.</summary>
        internal static int ShieldWhileShown(HitFlags flags, int shield, int damage)
        {
            if ((flags & (HitFlags.Invulnerable | HitFlags.Guarded)) != 0) return shield; // the shield has no say
            bool holdsHere = shield > 0 && shield >= damage, held = (flags & HitFlags.Shielded) != 0;
            return holdsHere == held ? shield : held ? Math.Max(damage, 1) : 0;
        }

        /// <summary>Whether Health.TakeDamage turned the wizard to its attacker on the host: each blow that counts, can stun and shows its effects does, also one that freezes
        /// or stuns nobody.</summary>
        internal static bool TurnsWhomItHits(HitFlags flags) =>
            (flags & (HitFlags.CanStun | HitFlags.ShowEffect)) == (HitFlags.CanStun | HitFlags.ShowEffect)
            && (flags & (HitFlags.Invulnerable | HitFlags.Guarded | HitFlags.Shielded)) == 0;

        /// <summary>Whether the ice of this hit keeps the wizard as it looked when it was hit: one that froze it. One that stuns first says it with the stun.</summary>
        internal static bool FreezesAsItLooks(HitFlags flags, HitOutcome effects) =>
            (effects & HitOutcome.Freeze) != 0 && (flags & (HitFlags.Stunned | HitFlags.Parried)) == 0;

        /// <summary>The damage that the host's TakeDamage made of a blow. It multiplies only if it rolled the critical hit itself: not one whose attacker had
        /// rolled before, nor one that DoctorPlacebo makes sure of.</summary>
        internal static int DamageOf(int given, float multiplier, bool cameCritical, bool critical, bool rolledBefore, bool sure) =>
            critical && !cameCritical && !rolledBefore && !sure ? (int)Math.Floor(multiplier * given) : given;
    }

    // Wire format of WizardHit. Uses no Unity type.
    //   [u16 number][u8 slot][u8 attacker][u16 enemyId][u16 met][u16 begun][u8 basics][u8 cut]([u8 made][u8 held][u8 cast][u16 press][f32 cutX, cutY]([f32 heldX, heldY], if any was held), unless cut is 0xFF)[u16 flags][u8 effects][u8 without][u8 setOff][u8 element][u8 subElement]
    //   [u8 effectLevel][u8 skillLevel][u8 bits 0-5 faces, 6-7 its burst (BlowBurst.Kind)][i32 damage]
    //   [f32 fromX, fromY, pushX, pushY, push, stun, rootSec, freezeSec]([f32 parryX, parryY], only if Parried)([f32 iceX, iceY], only if Ices)([s8 x][s8 y][s32 shot][u8 nth] of its burst, if any)[str category][str skill]
    internal static class WizardHitWire
    {
        internal const int MaxName = 96; // bytes
        private const int MaxMessage = 299;
        private const int BurstShift = 6;
        private const byte ElementCount = 10;

        internal static byte[] Write(WizardHit hit)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(hit.Number);
                w.Write(hit.Slot);
                w.Write(hit.Attacker);
                w.Write(hit.EnemyId);
                w.Write(hit.Met);
                w.Write(hit.Begun);
                w.Write(hit.Basics);
                w.Write(hit.Cut);
                if (hit.Cut != WizardHit.NoCast)
                {
                    w.Write(hit.Made);
                    w.Write(hit.Held);
                    w.Write(hit.Cast);
                    w.Write(hit.Press);
                    w.Write(hit.CutX);
                    w.Write(hit.CutY);
                    if (hit.Held > 0)
                    {
                        w.Write(hit.HeldX);
                        w.Write(hit.HeldY);
                    }
                }
                w.Write((ushort)hit.Flags);
                w.Write((byte)hit.Effects);
                w.Write((byte)hit.Without);
                w.Write(hit.SetOff);
                w.Write(hit.Element);
                w.Write(hit.SubElement);
                w.Write(hit.EffectLevel);
                w.Write(hit.SkillLevel);
                w.Write((byte)(hit.Faces | hit.Burst.Kind << BurstShift));
                w.Write(hit.Damage);
                foreach (float value in new[] { hit.FromX, hit.FromY, hit.PushX, hit.PushY, hit.Push,
                                                hit.Stun, hit.RootSec, hit.FreezeSec })
                    w.Write(value);
                if ((hit.Flags & HitFlags.Parried) != 0)
                {
                    w.Write(hit.ParryX);
                    w.Write(hit.ParryY);
                }
                if (WizardHit.Ices(hit.Flags, hit.Effects))
                {
                    w.Write(hit.IceX);
                    w.Write(hit.IceY);
                    w.Write(hit.IceFlies);
                }
                if (hit.Burst.Kind != BlowBurst.None) hit.Burst.Write(w);
                w.Write(hit.Category);
                w.Write(hit.Skill);
                return ms.ToArray();
            }
        }

        // Throws on a message that is not valid as a whole.
        internal static WizardHit Read(byte[] data)
        {
            if (data.Length > MaxMessage) throw new InvalidDataException("wizard hit too long");
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var hit = new WizardHit
                {
                    Number = r.ReadUInt16(),
                    Slot = r.ReadByte(),
                    Attacker = r.ReadByte(),
                    EnemyId = r.ReadUInt16(),
                    Met = r.ReadUInt16(),
                    Begun = r.ReadUInt16(),
                    Basics = r.ReadByte(),
                    Cut = r.ReadByte()
                };
                if (hit.Cut != WizardHit.NoCast)
                {
                    hit.Made = r.ReadByte();
                    hit.Held = r.ReadByte();
                    hit.Cast = r.ReadByte();
                    hit.Press = r.ReadUInt16();
                    hit.CutX = Finite(r);
                    hit.CutY = Finite(r);
                    if (hit.Held > 0)
                    {
                        hit.HeldX = Finite(r);
                        hit.HeldY = Finite(r);
                    }
                }
                hit.Flags = (HitFlags)r.ReadUInt16();
                hit.Effects = (HitOutcome)r.ReadByte();
                hit.Without = (HitOutcome)r.ReadByte();
                hit.SetOff = r.ReadByte();
                hit.Element = r.ReadByte();
                hit.SubElement = r.ReadByte();
                hit.EffectLevel = r.ReadByte();
                hit.SkillLevel = r.ReadByte();
                int faces = r.ReadByte(), burst = faces >> BurstShift;
                hit.Faces = (byte)(faces & ((1 << BurstShift) - 1));
                hit.Damage = r.ReadInt32();
                hit.FromX = Finite(r);
                hit.FromY = Finite(r);
                hit.PushX = Finite(r);
                hit.PushY = Finite(r);
                hit.Push = Finite(r);
                hit.Stun = Finite(r);
                hit.RootSec = Finite(r);
                hit.FreezeSec = Finite(r);
                if ((hit.Flags & HitFlags.Parried) != 0)
                {
                    hit.ParryX = Finite(r);
                    hit.ParryY = Finite(r);
                }
                if (WizardHit.Ices(hit.Flags, hit.Effects))
                {
                    hit.IceX = Finite(r);
                    hit.IceY = Finite(r);
                    hit.IceFlies = r.ReadBoolean();
                }
                if (burst != BlowBurst.None) hit.Burst = BlowBurst.Read(r, burst);
                hit.Category = Name(r);
                hit.Skill = Name(r);
                if (hit.Flags > HitFlags.All || (hit.Without & ~hit.Effects) != 0 || hit.SetOff > SetOffRelics.All
                    || (hit.Cut != WizardHit.NoCast && hit.Cut >= InputState.Skills) || hit.Element >= ElementCount || hit.SubElement >= ElementCount
                    || hit.Faces >= CopyFacing.Ways || ms.Position != ms.Length)
                    throw new InvalidDataException("wizard hit");
                return hit;
            }
        }

        private static float Finite(BinaryReader r)
        {
            float value = r.ReadSingle();
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new InvalidDataException("wizard hit number");
            return value;
        }

        private static string Name(BinaryReader r)
        {
            int length = r.ReadByte(); // the string's own prefix: one byte up to 127
            if (length > MaxName) throw new InvalidDataException("wizard hit name");
            byte[] bytes = r.ReadBytes(length);
            if (bytes.Length != length) throw new EndOfStreamException();
            return Encoding.UTF8.GetString(bytes);
        }
    }
}

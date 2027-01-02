using System.IO;

namespace WolMultiplayer.Network
{
    internal enum ShotMetKind : byte
    {
        Ends,       // it met another shot and is over, or, a chaos weapon, burst at somebody
        EndsBright, // the same, and the spark of the two shows with this one
        Negated,    // a blade or a shield took it away
        Reflected,  // somebody threw it back: it is theirs now
        ShieldBreaks, // the shield of this wizard or enemy has thrown back as many as it can
        ShieldGone,   // the shield that an enemy was still raising has gone with the blow that stopped it, without a sight
        Bursts,       // a ball of wind of the air boss met its arrow, see ArrowBalls
        WaveHits,     // a wave of rocks hit somebody and stops there, see WavesMeet
        WaveTaken,    // a shield or a fire took a wave away
        WaveLoses,    // a wave met a stronger one
        WaveStops,    // a blow ended the wizard's dash that made it
        Weaker        // a ball lightning won against another shot and lost some of its strikes by it
    }

    internal struct ShotMet
    {
        internal const byte Enemy = 0xFF, Nobody = 0xFF;
        internal const float LongestSec = 60f;

        public ShotMetKind Kind;
        public int Flight;     // the seed of its dice, the same on every screen; of a wave its number; 0 for a shield
        public byte Wizard;    // whose it is now, or whose shield; Enemy: that of EnemyId. Of a shot taken away: who wears the shield that circles a wizard; Nobody: something else took it
        public ushort EnemyId;
        public float X, Y;     // where it met
        public float BladeX, BladeY; // of a shot taken away: where the blade or shield is, which sounds there
        public byte Way;       // where to it flies on, see Heading
        public byte Step;      // how many of its rocks had come up; of a ball lightning: how many strikes it lost; of a shot that is over: 1 = InHand, 2 = Outward, 3 and more: AtCorner, also for the one turn of a wind rogue's shuriken
        public float BackSec;  // a shield that was broken before: in how many seconds it is back; 0: it breaks now

        /// <summary>Whether another shot can end one, as Projectile.OnProjectileCollision has it. One that always wins, as a Chaos Lunge, loses only to another such.</summary>
        internal static bool CanLose(bool always, bool otherAlways) => !always || otherAlways;

        /// <summary>A wizard's blade or shield takes a shot only if that shot can hit wizards: one of a friend flies through it, in co-op.</summary>
        /// <param name="begun">The game asks this first (NegateProjectiles.initialized). Many things have a blade that is switched off, such as each stone of a Boulder Shield. Touches
        /// come there all the same, and it has not even a name.</param>
        internal static bool BladeMinds(bool begun, string bladeCategory, bool shotHitsWizards) => begun && (shotHitsWizards || !bladeCategory.Contains("Player"));

        /// <summary>Guest: so long after an own shot has met something here the host's word about it can still come.</summary>
        internal static float DoubtSec(int rttMs) => AwaitWord.Patience(rttMs);

        /// <summary>Guest: so long the host's shot has flown on since the own blade took it here: until its flight was over, at most.</summary>
        internal static float FlownSec(float since, float flightLeft) => System.Math.Max(0f, System.Math.Min(since, flightLeft));

        /// <summary>What is left of a shot's strength when it has met another one. always: it loses to nobody.</summary>
        internal static int DamageLeft(int mine, bool always, int others, bool otherAlways) =>
            otherAlways ? 0 : always ? mine : System.Math.Max(0, mine - others);

        /// <summary>It was over before its wizard had thrown it. A Blazing Combo gets the attack of its burst only as it is thrown, so the host's burst strikes nobody then.</summary>
        internal const byte InHand = 1;

        /// <summary>A boomerang that a shield took on its way out. It goes straight home: nothing of its ordinary turn comes, above all not the spin of an Earth Boomerang.
        /// Or one that met another shot on its way out: a copy that has turned already is past the place, and ends as it hears of it.</summary>
        internal const byte Outward = 2;

        /// <summary>
        /// A strike of a Lightning X-Strike that is over flies on to its next corner and bursts there. A guest's copy may still have the corner before it that the host's had just passed
        /// as the word comes, and burst at that one, 2.3 units short (BOMBPLACE's trial, shots-meet 2026-12-30_12-14-38, two of six). So the host says how many it had passed.
        /// </summary>
        internal static byte AtCorner(int passed) => (byte)(FirstCorner + WireFit.Byte("corners of a shot", passed, MostCorners));
        internal static bool IsBeforeCorner(byte step, int passed) => step >= FirstCorner && passed < step - FirstCorner;
        internal static bool IsAtCorner(byte step, int passed) => step >= FirstCorner && passed == step - FirstCorner;
        /// <summary>It has passed one that the host's had not: it is a turn ahead, and the place lies on a way that it has left.</summary>
        internal static bool IsPastCorner(byte step, int passed) => step >= FirstCorner && passed > step - FirstCorner;
        private const byte FirstCorner = Outward + 1, MostCorners = 60;
        internal const byte LastStep = FirstCorner + MostCorners;
        internal bool IsOver => Kind <= ShotMetKind.Negated;

        /// <summary>Guest: the host's boomerang was over on its way out, and this one has turned already. Its way has turned with it, so by that the place lies ahead again.</summary>
        internal bool IsPast(bool turnedHere) => IsOver && Step == Outward && turnedHere;

        internal bool HasOwner => Kind >= ShotMetKind.Reflected && Kind <= ShotMetKind.ShieldGone;
        internal bool IsBall => Kind == ShotMetKind.Bursts;
        internal bool IsShot => Kind < ShotMetKind.ShieldBreaks || IsBall || IsWave || Kind == ShotMetKind.Weaker;
        internal bool IsWave => Kind >= ShotMetKind.WaveHits && Kind <= ShotMetKind.WaveStops;
    }

    // ShotMet 0x57, host to guests: a shot met another one, a blade or a shield, see ShotsMeet, ShieldCount and ArrowBalls. Or a wave ended, see WavesMeet.
    //   [u8 kind] of a shot [i32 flight][f32 x][f32 y], if thrown back also [u8 heading], if taken away also [u8 who wears the shield, or 0xFF], of one that is over also [u8 1: still in the hand, 2: a boomerang on its way out, 3 and more: a strike had passed so many corners less three], of a wave and of a weaker ball also [u8 step]
    //   taken away, at the end: [f32 x][f32 y] of the blade or shield
    //   thrown back and shields: [u8 wizard or 0xFF][u16 enemy id, 0 for a wizard], a shield that breaks: [f32 seconds]
    // Uses no Unity type.
    internal static class ShotMetWire
    {
        private const int MaxSlot = 3;

        internal static byte[] Write(ShotMet met)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)met.Kind);
                if (met.IsShot)
                {
                    w.Write(met.Flight);
                    w.Write(met.X);
                    w.Write(met.Y);
                }
                if (met.Kind == ShotMetKind.Reflected) w.Write(met.Way);
                if (met.Kind == ShotMetKind.Negated) w.Write(met.Wizard);
                if (met.IsWave || met.IsOver || met.Kind == ShotMetKind.Weaker) w.Write(met.Step);
                if (met.Kind == ShotMetKind.Negated)
                {
                    w.Write(met.BladeX);
                    w.Write(met.BladeY);
                }
                if (met.HasOwner)
                {
                    w.Write(met.Wizard);
                    w.Write(met.EnemyId);
                }
                if (met.Kind == ShotMetKind.ShieldBreaks) w.Write(met.BackSec);
                return ms.ToArray();
            }
        }

        internal static ShotMet Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var met = new ShotMet { Kind = (ShotMetKind)r.ReadByte() };
                if (met.Kind > ShotMetKind.Weaker) throw new InvalidDataException($"shot met, kind {met.Kind}");
                if (met.IsShot)
                {
                    met.Flight = r.ReadInt32();
                    met.X = WireRead.Finite(r);
                    met.Y = WireRead.Finite(r);
                    if (met.Flight == 0) throw new InvalidDataException("shot met: no shot");
                }
                if (met.Kind == ShotMetKind.Reflected)
                {
                    met.Way = r.ReadByte();
                    if (met.Way == 0) throw new InvalidDataException("shot thrown back nowhere");
                }
                if (met.Kind == ShotMetKind.Negated)
                {
                    met.Wizard = r.ReadByte();
                    if (met.Wizard > MaxSlot && met.Wizard != ShotMet.Nobody) throw new InvalidDataException($"shot taken away by the shield of {met.Wizard}");
                }
                if (met.IsWave || met.IsOver || met.Kind == ShotMetKind.Weaker) met.Step = r.ReadByte();
                if (met.IsOver && met.Step > ShotMet.LastStep) throw new InvalidDataException($"shot met: over in state {met.Step}");
                if (met.Kind == ShotMetKind.Weaker && met.Step == 0) throw new InvalidDataException("shot met: weaker by nothing");
                if (met.Kind == ShotMetKind.Negated)
                {
                    met.BladeX = WireRead.Finite(r);
                    met.BladeY = WireRead.Finite(r);
                }
                if (met.HasOwner)
                {
                    met.Wizard = r.ReadByte();
                    met.EnemyId = r.ReadUInt16();
                    if (met.Wizard > MaxSlot && met.Wizard != ShotMet.Enemy || met.Wizard <= MaxSlot && met.EnemyId != 0)
                        throw new InvalidDataException($"shot met: owner {met.Wizard}, {met.EnemyId}");
                }
                if (met.Kind == ShotMetKind.ShieldBreaks)
                {
                    met.BackSec = WireRead.Finite(r);
                    if (met.BackSec < 0f || met.BackSec > ShotMet.LongestSec) throw new InvalidDataException($"shield back in {met.BackSec} s");
                }
                if (ms.Position != ms.Length) throw new InvalidDataException("shot met: bytes left over");
                return met;
            }
        }
    }
}

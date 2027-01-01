using System.IO;

namespace WolMultiplayer.Network
{
    // What caught somebody. The numbers go over the wire.
    internal enum Catcher : byte
    {
        Eraser, Prison, Ball, Rock,
        // What a wizard's cast goes on with once it has met somebody (ArcanaMeets).
        PiercingShock, TeleStrike, ShockWhip, EarthRebound, FlameWolf, TornadoKick, ShieldCharge, ExplosiveCharge, EarthDrill, FrostSurf,
        BlazingBlitz, HeroicLeap, CupidArrow,
        // Things that a cast made and that do something else from their first touch on.
        ReboundRock, Boulder, WindBall, VacuumFlame, Twister, ChargedArrow, WaterBall, CurrentBurst, ChaosBall, Rogue, Bolas, ChaosPillar, LightningSword,
        // Babylon Scales gives this wizard speed and takes time off its cooldowns, or slows this one.
        ScalesHelp, ScalesSlow,
        // A Chaos Lunge marks each one that it touches.
        Lunge,
        // Ion Spike puts three more around each one it strikes; a flame trap goes off; a falcon dives at whom it met; the next tendril grows
        // from whom the last one met; a Dragon Stomp slows down at one that cannot be pushed.
        IonSpike, FlameTrap, Falcon, Tendril, DragonStomp,
        // An Earth Wheel stops rolling and grinds on there; a Bolt Claymore and an air trap go off; a sword of the Sword Storm has struck its last.
        EarthWheel, Claymore, AirTrap, StormSword,
        // A beam and a circle of chaos count their blows anew from their first touch on.
        ChaosBeam, ChaosCircle,
        // A Flame Punch stops at whom it met and leaps from there; a Vine Jump leaps to whom its vine touched last, and to nobody if it touched none.
        FlamePunch, Vine,
        // A Blazing Combo stops at one that cannot be carried along, and its fists burst right there; each lunge of the signature of Freezing Lunge
        // stops at whom it met.
        BlazingCombo, FreezingLunge,
        // One vacuum shot of several side by side carries this one along (VacuumLanes).
        Vacuum,
        // Not caught by anything: where the leap that this cast has begun comes down on the host (LeapPlaces). Its target is Nobody.
        Leap,
        // The way of the first and of the second strike of a phantom rogue, as x and y, at the one that it met (RogueTurns).
        RogueStrikes, RogueStrikesAgain,
        // A Vine Wave sets its vines 1.4 units apart, and with two in reach of somebody the first that touches closes.
        VineTrap
    }

    internal struct TargetCaught
    {
        internal const byte Enemy = 0xFF, Nobody = 0xFE;

        public byte Caster;   // the wizard who cast it, or Enemy for what an enemy made (ByEnemies)
        public Catcher By;
        public byte Target;   // the wizard it caught, or Enemy. Nobody: that cast is over on the host and met nobody (CastEnds)
        public ushort EnemyId; // 0 for a wizard
        public float X, Y;    // where that was. Of Nobody: where the leap that follows lands on the host (LeapPlaces), 0 and 0: it is on none
        public float FromX, FromY; // only of a Leap: where that cast began on the host
        public CastId Cast;   // only of what IsCast names
        public int Thing;     // only of what HasNumber names: its number, the same on every screen (AttackDice.SeedOf); 0: it has none

        /// <summary>Enemies make these too, and outside the last boss's arena no other message says whom one of theirs met (AttackTouchSync). tools/PatchCheck/Named.cs looks for more.</summary>
        internal static bool ByEnemies(Catcher by) => by == Catcher.Twister || by == Catcher.Bolas || by == Catcher.WaterBall || by == Catcher.ChargedArrow;

        public byte Rests;    // only of ScalesHelp: bit n = the cooldown of arcana n ran as the host's scales took time off it (TimeOffs)
        public ushort[]? RestOf; // and for each arcana the cast that began it, as AttackDice.CastNumber; 0 = not known
        public bool Upgraded; // only of a Rock: it holds longer and strikes faster (GripSync)

        public byte Lashes;   // only of a Shock Whip: how many its slam had made when it met this one (WhipLashes)

        /// <summary>Told apart by its cast; all others by the place.</summary>
        internal static bool IsCast(Catcher by) => by >= Catcher.PiercingShock && by <= Catcher.CupidArrow || by >= Catcher.FlamePunch && by <= Catcher.FreezingLunge || by == Catcher.Leap;

        /// <summary>Several of one cast are there together: told apart by their number. All but a cast has a place for one, and of a Freezing Lunge it says which of its lunges.</summary>
        internal static bool HasNumber(Catcher by) => !IsCast(by) || by == Catcher.FreezingLunge;
    }

    // TargetCaught 0x3D, host to guests: an arcana has met somebody, and what it does next hangs on that, see
    // TargetCaughtSync, GripSync and ArcanaMeets.
    //   [u8 caster, 0xFF only and always for a twister][u8 what caught][u8 wizard, 0xFF or, of a cast that is over, 0xFE: nobody][u16 enemy id][f32 x][f32 y], and of a cast [u8 skill button][u16 press][u8 cast], of all others [i32 number], of a Freezing Lunge also [i32 which one, from 1]
    // A Shock Whip ends with [u8 lashes made by then], the rock of Grasping Earth with [u8 1: an upgraded one].
    // Babylon Scales that help end with [u8 the arcana whose cooldowns they shortened, a bit each], and for each of these [u16 the cast that began it].
    // A Leap ends with [f32 x][f32 y] of where its cast began.
    // Uses no Unity type.
    internal static class TargetCaughtWire
    {
        private const int MaxSlot = 3;

        internal static byte[] Write(TargetCaught touch)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(touch.Caster);
                w.Write((byte)touch.By);
                w.Write(touch.Target);
                w.Write(touch.EnemyId);
                w.Write(touch.X);
                w.Write(touch.Y);
                if (TargetCaught.IsCast(touch.By))
                {
                    w.Write((byte)touch.Cast.Skill);
                    w.Write(touch.Cast.Press);
                    w.Write(touch.Cast.Number);
                }
                if (TargetCaught.HasNumber(touch.By)) w.Write(touch.Thing);
                if (touch.By == Catcher.ShockWhip) w.Write(touch.Lashes);
                if (touch.By == Catcher.Rock) w.Write(touch.Upgraded);
                if (touch.By == Catcher.ScalesHelp)
                {
                    w.Write(touch.Rests);
                    for (int i = 0; i < InputState.Skills; i++)
                        if ((touch.Rests & 1 << i) != 0) w.Write(touch.RestOf != null ? touch.RestOf[i] : (ushort)0);
                }
                if (touch.By == Catcher.Leap)
                {
                    w.Write(touch.FromX);
                    w.Write(touch.FromY);
                }
                return ms.ToArray();
            }
        }

        internal static TargetCaught Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var touch = new TargetCaught
                {
                    Caster = r.ReadByte(), By = (Catcher)r.ReadByte(), Target = r.ReadByte(), EnemyId = r.ReadUInt16(), X = WireRead.Finite(r), Y = WireRead.Finite(r)
                };
                if (touch.Caster == TargetCaught.Enemy ? !TargetCaught.ByEnemies(touch.By) : touch.Caster > MaxSlot || touch.By == Catcher.Twister) throw new InvalidDataException($"caught by slot {touch.Caster}");
                if (touch.By > Catcher.VineTrap) throw new InvalidDataException($"caught by a {touch.By}");
                if (touch.Target > MaxSlot && touch.Target != TargetCaught.Enemy && !(touch.Target == TargetCaught.Nobody && TargetCaught.IsCast(touch.By))) throw new InvalidDataException($"caught slot {touch.Target}");
                if (touch.By == Catcher.Leap && touch.Target != TargetCaught.Nobody) throw new InvalidDataException("a leap that caught somebody");
                if (TargetCaught.IsCast(touch.By))
                {
                    touch.Cast = new CastId { Skill = r.ReadByte(), Press = r.ReadUInt16(), Number = r.ReadByte() };
                    if (touch.Cast.Skill >= InputState.Skills) throw new InvalidDataException($"caught by skill {touch.Cast.Skill}");
                }
                if (TargetCaught.HasNumber(touch.By)) touch.Thing = r.ReadInt32();
                if (touch.By == Catcher.ShockWhip) touch.Lashes = r.ReadByte();
                if (touch.By == Catcher.Rock) touch.Upgraded = r.ReadBoolean();
                if (touch.By == Catcher.ScalesHelp)
                {
                    touch.Rests = r.ReadByte();
                    if (touch.Rests >> InputState.Skills != 0) throw new InvalidDataException($"scales that shorten {touch.Rests}");
                    touch.RestOf = new ushort[InputState.Skills];
                    for (int i = 0; i < InputState.Skills; i++)
                        if ((touch.Rests & 1 << i) != 0) touch.RestOf[i] = r.ReadUInt16();
                }
                if (touch.By == Catcher.Leap)
                {
                    touch.FromX = WireRead.Finite(r);
                    touch.FromY = WireRead.Finite(r);
                }
                if (ms.Position != ms.Length) throw new InvalidDataException("caught: bytes left over");
                return touch;
            }
        }
    }
}

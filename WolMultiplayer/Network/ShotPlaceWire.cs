using System.IO;

namespace WolMultiplayer.Network
{
    // The numbers go over the wire.
    internal enum ShotEvent : byte
    {
        SwordGoesOff, // a chaos sword that is stuck in somebody: here its cluster falls
        OrbAims,      // an orb of the ice boss is let go: at this place, and DirX and DirY: from there
        OrbBursts,    // here
        LanceBursts,  // the lance of a wind lancer: here
        EnemyAims,    // what an enemy lets come down where a wizard stands: here, see GroundAims
        StreamGoesOn, // the piercing shock of a thunder lancer met somebody: the stream that follows, from here this way
        EnemyAimsAtNobody, // as EnemyAims, but it had no target: here it stands itself
        SeekerLeaps,  // an upgraded thunder seeker goes on to its next target: lightning from here to there, see SeekerSync
        BossAims,     // a boss picked his target: it stands here, or he aims here; see Network/BossAims.cs
        TurretShoots, // the turret of an enemy lets its ball fly: (X, Y) is the way, no place; see IsBallOf
        MimicShakes,  // a mimic that waits as a chest; no place: X says how much of the shake is over, more than 0 only for who joins in the middle of it
        CaltropLands, // one of an earth rogue's caltrops comes down here; Number says which of the volley, see CaltropLanding
        DragonDrops,  // the dragon of Shock Dragon comes down: here. Enemy is the press, Number which cast of it, for Dragon Grade's and a signature's see OfDragonGrade
        AuraStrikes,  // the lightning of Electric Aura goes for somebody beside its wizard: (X, Y) is the way there from the wizard, no place. Enemy and Number as of a dragon
        WallPlaces,   // at which places around a cast no wall stands: a bit for each in State and Heading, see WallPlaces.cs. Enemy and Number as of a dragon, no place
        DummyGoesHome, // a practice dummy goes back to its place: it lay here, and DirX is the damage that it has taken
        Reached,      // how far a way to a wall reached, see WallReach.cs: X is the length, Enemy, Number and State the seed of the cast or thing, Heading which question of it
        SetDown,      // what a wizard sets down began here, see SetDowns.cs: Enemy and Number as of a dragon, State the button of the cast, Heading which one of it
        MinionStrikes, // a minion strikes from here; DirX and DirY: lightning goes there, water and fire that way, see MinionStrikes.cs: Enemy and State as of an aim
        DragonAtWall  // the dragon of Shock Dragon touched a wall in its first turn, and rises: here. Enemy and Number as it comes down
    }

    internal struct ShotPlace
    {
        internal const byte Boss = 0xFF;

        public ShotEvent What;
        public byte By;     // the wizard whose shot it is, or Boss; of a boss's aim: the wizard at whom, Boss = no wizard
        public byte Number; // which one of the cast or volley; of a turret's ball: the number of the state in which the turret made it
        public ushort Enemy; // of a sword its cast (see HasEnemy); else whose lance, aim, stream, ball or caltrop, or which mimic; 0 for a seeker's leap, for a dragon the number of the press
        public byte State;   // the number of the enemy's state in which it aims or throws; of the burst of an orb whom it touched, see TouchedBy
        public byte Heading; // which way the target of a boss's aim moves (Network/Heading.cs)
        public float X, Y;
        public float DirX, DirY; // which way a stream goes; where a leap ends; from where an orb is let go; where the boss himself stands as he aims
        public bool AtWall; // an orb or a lance bursts there at a wall, with a spark

        /// <summary>A sword's word names its cast (of the boss's the number of his state) as well as its place in the cast.</summary>
        internal bool HasEnemy => What >= ShotEvent.LanceBursts || What == ShotEvent.SwordGoesOff;

        internal bool IsSwordOf(byte by, ushort cast, byte number) => What == ShotEvent.SwordGoesOff && By == by && Enemy == cast && Number == number;

        internal bool IsAim => What == ShotEvent.EnemyAims || What == ShotEvent.EnemyAimsAtNobody;
        internal bool HasState => IsAim || What == ShotEvent.OrbBursts || What == ShotEvent.BossAims || What == ShotEvent.CaltropLands || What == ShotEvent.WallPlaces || IsReachedToStrike;
        internal bool HasHeading => What == ShotEvent.BossAims || What == ShotEvent.WallPlaces || IsReachedToStrike;
        private bool IsReachedToStrike => What >= ShotEvent.Reached && What <= ShotEvent.MinionStrikes;
        internal bool HasWall => What == ShotEvent.OrbBursts || What == ShotEvent.LanceBursts;
        internal bool HasSecond => What == ShotEvent.OrbAims || What == ShotEvent.StreamGoesOn || What == ShotEvent.SeekerLeaps || What == ShotEvent.BossAims
            || What == ShotEvent.DummyGoesHome || What == ShotEvent.MinionStrikes;

        /// <summary>
        /// The word about the ball that this turret made in this state. It makes one in each. A copy can make one more than the host's turret, and
        /// for that one no word comes: told apart by the turret alone, it took the word of the next ball, and so on for good.
        /// </summary>
        internal bool IsBallOf(int turret, byte state) => What == ShotEvent.TurretShoots && Enemy == turret && Number == state;

        /// <summary>The word about this one of the caltrops that an earth rogue throws in this state.</summary>
        internal bool IsCaltropOf(int rogue, byte state, byte number) =>
            What == ShotEvent.CaltropLands && Enemy == rogue && State == state && Number == number;

        /// <summary>The word about the dragon of this cast: a button that is held makes several with one press.</summary>
        internal bool IsDragonOf(byte wizard, ushort press, byte cast) => (What == ShotEvent.DragonDrops || What == ShotEvent.DragonAtWall) && By == wizard && Enemy == press && Number == cast;

        internal bool IsAuraOf(byte wizard, ushort press, byte cast) => What == ShotEvent.AuraStrikes && By == wizard && Enemy == press && Number == cast;

        internal bool IsWallsOf(byte wizard, ushort press, byte cast) => What == ShotEvent.WallPlaces && By == wizard && Enemy == press && Number == cast;
        /// <summary>Two things that one cast set down.</summary>
        internal bool IsSameCast(ShotPlace other) => By == other.By && Enemy == other.Enemy && Number == other.Number && State == other.State;
        internal bool IsSetDown(ShotPlace thing) => What == ShotEvent.SetDown && IsSameCast(thing) && Heading == thing.Heading;
        internal bool IsStrikeOf(int minion, byte state) => What == ShotEvent.MinionStrikes && Enemy == minion && State == state;
        internal int Walls => State | Heading << 8;

        /// <summary>The orb that burst there had touched this wizard: a bit for each slot.</summary>
        internal bool HasTouched(int slot) => What == ShotEvent.OrbBursts && (State >> slot & 1) != 0;
        internal static byte WithTouch(byte touched, int slot) => (byte)(touched | 1 << slot);

        /// <summary>Which of a cast's orbitals (OrbitalFlights): each has a word as it flies off and one as it has come to rest.</summary>
        internal static byte OfOrbital(int which, bool atRest) => (byte)(which & 7 | (atRest ? 8 : 0));

        /// <summary>Dragon Grade lets two of them fly at once.</summary>
        internal static byte OfDragonGrade(byte cast, int which) => (byte)(0x80 | (cast << 1 & 0x7E) | which & 1);

        /// <summary>The signature of Shock Dragon sends eight, which come down one after the other.</summary>
        internal static byte OfSignature(byte cast, int which) => (byte)(0x40 | (cast << 3 & 0x38) | which & 7);
    }

    // ShotPlace 0x51, host to guests: where something happens to a shot that follows or aims at somebody, see ShotPlaceSync.
    //   [u8 what][u8 wizard or 0xFF][u8 number][f32 x][f32 y], for a sword and all from a lance on [u16 enemy], for an aim, a caltrop, the walls, a way and what is set down [u8 state], for the burst of an orb [u8 a bit for each wizard that it touched], for a boss's aim, the walls, a way and what is set down also [u8 heading],
    //   for a stream [f32 way x][f32 way y], for a leap and the strike of a minion [f32 end x][f32 end y], for an orb that is let go [f32 from x][f32 from y], for a boss's aim [f32 x][f32 y] of himself, for the burst of an orb or a lance [bool at a wall]
    //   For a dummy that goes home [f32 damage][f32 0].
    //   Of the lightning of an aura x and y are its way. Of a turret's ball x and y are its way, and the number is that of the turret's state.
    // Uses no Unity type.
    internal static class ShotPlaceWire
    {
        private const int MaxSlot = 3;

        internal static byte[] Write(ShotPlace shot)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)shot.What);
                w.Write(shot.By);
                w.Write(shot.Number);
                w.Write(shot.X);
                w.Write(shot.Y);
                if (shot.HasEnemy) w.Write(shot.Enemy);
                if (shot.HasState) w.Write(shot.State);
                if (shot.HasHeading) w.Write(shot.Heading);
                if (shot.HasSecond)
                {
                    w.Write(shot.DirX);
                    w.Write(shot.DirY);
                }
                if (shot.HasWall) w.Write(shot.AtWall);
                return ms.ToArray();
            }
        }

        internal static ShotPlace Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var shot = new ShotPlace
                {
                    What = (ShotEvent)r.ReadByte(), By = r.ReadByte(), Number = r.ReadByte(), X = WireRead.Finite(r), Y = WireRead.Finite(r)
                };
                if (shot.What > ShotEvent.DragonAtWall) throw new InvalidDataException($"shot event {shot.What}");
                if (shot.By > MaxSlot && shot.By != ShotPlace.Boss) throw new InvalidDataException($"shot of slot {shot.By}");
                if (shot.HasEnemy) shot.Enemy = r.ReadUInt16();
                if (shot.HasState) shot.State = r.ReadByte();
                if (shot.What == ShotEvent.OrbBursts && shot.State >> (MaxSlot + 1) != 0) throw new InvalidDataException($"an orb that touched {shot.State}");
                if (shot.HasHeading) shot.Heading = r.ReadByte();
                if (shot.HasSecond)
                {
                    shot.DirX = WireRead.Finite(r);
                    shot.DirY = WireRead.Finite(r);
                }
                if (shot.HasWall) shot.AtWall = r.ReadBoolean();
                if (ms.Position != ms.Length) throw new InvalidDataException("shot: bytes left over");
                return shot;
            }
        }

        /// <summary>For how long a shot that ended on this screen waits for the word of where the host's ends.</summary>
        /// <param name="restOfFlight">So long could the host's still fly; below 0 = it is over.</param>
        /// <param name="patience">What the word may take after that.</param>
        internal static float WaitSec(float restOfFlight, float patience) => System.Math.Max(0f, restOfFlight) + patience;

        /// <summary>
        /// A volley was let go at (fromX, fromY) towards (wayX, wayY), and the host's where and which way its word says. One of its shots is at (x, y) and flies towards (flyX, flyY):
        /// both are turned and moved with the volley, so that its shots stay as far apart. Without a way on either side it is only moved.
        /// </summary>
        internal static void PutRight(ShotPlace word, float fromX, float fromY, float wayX, float wayY, ref float x, ref float y, ref float flyX, ref float flyY)
        {
            float cos = wayX * word.DirX + wayY * word.DirY, sin = wayX * word.DirY - wayY * word.DirX;
            float both = (float)System.Math.Sqrt(cos * cos + sin * sin);
            cos = both < 0.0001f ? 1f : cos / both;
            sin = both < 0.0001f ? 0f : sin / both;
            float dx = x - fromX, dy = y - fromY, fx = flyX;
            x = word.X + dx * cos - dy * sin;
            y = word.Y + dx * sin + dy * cos;
            flyX = fx * cos - flyY * sin;
            flyY = fx * sin + flyY * cos;
        }

        /// <summary>An orb left its ring at (fromX, fromY), the host's where its word says: it goes on from there, as far on its way as it is, towards what the host's aimed at.</summary>
        internal static bool LetGo(ShotPlace word, float fromX, float fromY, ref float x, ref float y, out float wayX, out float wayY)
        {
            x += word.DirX - fromX;
            y += word.DirY - fromY;
            return Turn(word.DirX, word.DirY, word.X, word.Y, ref x, ref y, out wayX, out wayY);
        }

        /// <summary>
        /// A shot was let go at (fromX, fromY), has flown to (x, y) and should have been aimed at (toX, toY): where it is then
        /// and its way, of length 1. False if it was aimed at the place where it began.
        /// </summary>
        internal static bool Turn(float fromX, float fromY, float toX, float toY, ref float x, ref float y, out float wayX, out float wayY)
        {
            wayX = toX - fromX;
            wayY = toY - fromY;
            float far = (float)System.Math.Sqrt(wayX * wayX + wayY * wayY);
            if (far < 0.001f) return false;
            wayX /= far;
            wayY /= far;
            float flown = (float)System.Math.Sqrt((x - fromX) * (x - fromX) + (y - fromY) * (y - fromY));
            x = fromX + wayX * flown;
            y = fromY + wayY * flown;
            return true;
        }
    }
}

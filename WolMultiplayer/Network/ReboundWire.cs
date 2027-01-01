using System.IO;

namespace WolMultiplayer.Network
{
    internal struct Rebound
    {
        internal const byte Enemy = 0xFF, Nobody = 0xFE;
        internal const int MostCounted = 255;
        internal const ushort Leap = 1, Landing = 2, Throw = 3, Gone = 4, Spark = 5, AtWall = 6, LastWall = 7, Stop = 8, NotThrown = 9, Room = 10;
        internal const ushort EndedHere = 11, Axe = 13, Row = 14; // 12: RailWord
        internal const int MostLandings = 0x7F;
        private const byte Last = 0x80;

        public int Flight;     // the seed of its dice, the same on every screen
        public byte Nth;       // 0: its flight out is over; else which touch, as the game counts them, or which bounce off a wall; of a wind rogue's shuriken 1: it touched before its gust of wind, 2: after it (WindShurikens)
        public byte Target;    // the wizard it touched, or Enemy; Nobody where it turned and for a wall
        public ushort EnemyId; // 0 for a wizard; of a shot that ended at an enemy which one, 0 if that is not said; at the end of a flight at Nobody Leap, Landing, Throw, Gone, Spark, AtWall, LastWall, Stop, NotThrown, Room, EndedHere, Axe, Row or 0; for a wall how many touches and walls the game has counted; of the first touch of a homing missile how long it still flies (MissileEnd.Say)
        public float X, Y;     // where that was
        public byte Way;       // where to it flies on, see Heading; of the turn of a fire archer's boomerang the way it flew then; 0: back to its wizard, also after a touch or a bounce of a splinter that found nobody to go on to. Of a landing: which one, from 1 on, and Last. Of a Row: where to each of its hops goes

        internal bool IsLeap => Nth == 0 && EnemyId == Leap && Target == Nobody; // an earth axe has come down and leaps on to X, Y (AxeLanding)
        internal bool IsThrow => Nth == 0 && EnemyId == Throw && Target == Nobody; // an earth axe is thrown and comes down at X, Y for the first time (AxeLanding)
        internal bool IsLanding => Nth == 0 && EnemyId == Landing && Target == Nobody; // a super coffin's block has come down at X, Y (CoffinBlocks)
        internal bool IsRow => Nth == 0 && EnemyId == Row && Target == Nobody; // a super coffin's block is thrown, comes down at X, Y for the first time, and hops on Way (CoffinBlocks)
        internal bool IsGone => Nth == 0 && EnemyId == Gone && Target == Nobody; // a boomerang of an enemy has burst at X, Y, or an arrow found nobody to go on to (ReboundSync)
        internal bool IsSpark => Nth == 0 && EnemyId == Spark && Target == Nobody; // the wall that ended a water shot was counted, with its spark, before the shot could bounce off it
        internal bool IsAtWall => Nth == 0 && EnemyId == AtWall && Target == Nobody; // a boomerang turned at a wall, or a dart, splinter, spear or orb met one there, flying Way (ReboundSync)
        internal bool IsLastWall => Nth == 0 && EnemyId == LastWall && Target == Nobody; // a shot that nobody else tells of met a wall there just before its flight was over (LastWalls)
        internal bool IsStop => Nth == 0 && EnemyId == Stop && Target == Nobody; // something thrown that stops at what is in its way comes down at X, Y (ThrowLanding)
        internal bool IsBurst => IsStop && Way == Here; // no goal: something thrown went off at X, Y, on its way or where it lay (ThrowLanding)
        internal bool IsNotThrown => Nth == 0 && EnemyId == NotThrown && Target == Nobody; // a boulder left this place of its ring empty (BoulderRing)
        internal bool IsEndedHere => Nth == 0 && EnemyId == EndedHere && Target == Nobody; // a shot that bursts at its end has ended there, at nobody (FarBursts)
        internal bool IsRoom => Nth == 0 && EnemyId == Room && Target == Nobody; // a chaos shot has come to a stand there, and will strike once more or not (RoomForStroke)
        internal bool IsAxe => Nth == 0 && EnemyId == Axe && Target == Nobody; // a whirling axe is held by a wall at X, Y, or came down there, or is free again: which one says Way, an AxeSays (AxeSticks)
        internal bool HadRoom => Way == Free;
        private const byte Free = 1;
        internal int NthLanding => Way & MostLandings;
        internal bool IsLastLanding => (Way & Last) != 0;
        private const byte Here = 1;
        internal const byte Wall = 1; // Way at the end of a shot: it ended at a wall inside a thing
        internal bool IsEnd => Nth == 0 && Target != Nobody; // a shot that goes no further than whom it touches has touched this wizard, or an enemy (PropSync)
        internal bool IsBounce => Nth > 0 && Target == Nobody;
        internal int Whom => Target == Enemy ? Enemy + 1 + EnemyId : Target;

        internal static Rebound OfAxe(int flight, AxeSays says, float x, float y) =>
            new Rebound { Flight = flight, Target = Nobody, EnemyId = Axe, X = x, Y = y, Way = (byte)says };

        internal static Rebound Stands(int flight, bool hasRoom, float x, float y) =>
            new Rebound { Flight = flight, Target = Nobody, EnemyId = Room, X = x, Y = y, Way = hasRoom ? Free : (byte)0 };

        internal static Rebound HopsOn(int flight, float x, float y, float wayX, float wayY) =>
            new Rebound { Flight = flight, Target = Nobody, EnemyId = Row, X = x, Y = y, Way = Heading.Of(wayX, wayY) };

        internal static Rebound Bursts(int flight, float x, float y) =>
            new Rebound { Flight = flight, Target = Nobody, EnemyId = Stop, X = x, Y = y, Way = Here };

        internal static Rebound Lands(int flight, int nth, bool isLast, float x, float y) =>
            new Rebound { Flight = flight, Target = Nobody, EnemyId = Landing, X = x, Y = y, Way = (byte)(nth | (isLast ? Last : 0)) };
    }

    // Rebound 0x4B, host to guests: where something that flies turned, and at whom, see ReboundSync.
    //   [i32 flight][u8 nth][u8 wizard, 0xFF an enemy or 0xFE nobody][u16 enemy id or count][f32 x][f32 y][u8 heading]
    // Uses no Unity type.
    internal static class ReboundWire
    {
        private const int MaxSlot = 3;

        internal static byte[] Write(Rebound turn)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(turn.Flight);
                w.Write(turn.Nth);
                w.Write(turn.Target);
                w.Write(turn.EnemyId);
                w.Write(turn.X);
                w.Write(turn.Y);
                w.Write(turn.Way);
                return ms.ToArray();
            }
        }

        internal static Rebound Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var turn = new Rebound
                {
                    Flight = r.ReadInt32(), Nth = r.ReadByte(), Target = r.ReadByte(), EnemyId = r.ReadUInt16(),
                    X = WireRead.Finite(r), Y = WireRead.Finite(r), Way = r.ReadByte()
                };
                if (turn.Flight == 0) throw new InvalidDataException("rebound of nothing");
                if (RailWord.Is(turn))
                {
                    if (!RailWord.IsPossible(turn)) throw new InvalidDataException($"a rail burst by {turn.Way}");
                    if (ms.Position != ms.Length) throw new InvalidDataException("rail burst: bytes left over");
                    return turn;
                }
                if (turn.Target > MaxSlot && turn.Target < Rebound.Nobody) throw new InvalidDataException($"rebound from slot {turn.Target}");
                if (turn.IsEnd && (turn.EnemyId != 0 && (turn.Target != Rebound.Enemy || turn.Way != 0) || turn.Way > (turn.Target == Rebound.Enemy ? Rebound.Wall : 0))) throw new InvalidDataException($"the end of a flight at {turn.Target}, {turn.EnemyId}, way {turn.Way}");
                if (turn.Nth == 0 && turn.Target == Rebound.Nobody && (turn.EnemyId > Rebound.Row || turn.IsRow && turn.Way == 0 || turn.IsAxe && (turn.Way == 0 || turn.Way > (byte)AxeSays.Free) || turn.IsRoom && turn.Way > 1 || (turn.IsLeap || turn.IsThrow || turn.IsGone || turn.IsSpark || turn.IsLastWall || turn.IsNotThrown || turn.IsEndedHere) && turn.Way != 0 || turn.IsStop && turn.Way > 1 || turn.IsLanding && turn.NthLanding == 0)) throw new InvalidDataException($"the end of a flight, kind {turn.EnemyId}");
                if (turn.IsBounce && turn.EnemyId > Rebound.MostCounted) throw new InvalidDataException($"bounce {turn.EnemyId} way {turn.Way}");
                if (ms.Position != ms.Length) throw new InvalidDataException("rebound: bytes left over");
                return turn;
            }
        }
    }
}

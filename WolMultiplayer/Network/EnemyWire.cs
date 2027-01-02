using System;
using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    internal struct EnemyStateEntry
    {
        public ushort Id;
        public float X, Y;
        public byte Facing;
        public int Hp, MaxHp;
        public int Shield;      // what is left of its shield
        public int MaxShield;   // the most it can have, 0: UsualMaxShield. A shield that it called up once can have changed that for good
        public byte StateSeq;
        public ushort LastedMs; // the state before this one; 65535: at least that long
        public byte AgeMs;      // how long ago the state began, or OldState
        public byte Pieces;     // how many pieces of its wave had come up as an attack was left (WavePieces.cs)
        public byte Shots;      // how many projectiles the enemy made in the state before this one, see EnemyShots.cs
        public bool Ultimate;   // a boss does its state's stronger variant; a frost knight has its ice barrier (KnightBarrier.cs), a seeker hurries (SeekerSync.cs)
        public bool ArmorOff;   // a boss, large or small, can be stunned now, see EnemyArmor
        public bool Choice;   // what the enemy had decided when the state began, see EnemyStateSync.ChoiceOf
        public byte Target;     // player the enemy is after, NamedTarget, PlaceTarget or NoTarget
        public ushort TargetId; // NamedTarget: the number of a helper of a wizard, or of another enemy
        public float TargetX, TargetY; // PlaceTarget: where that stands. A decoy, a stone wall or a barricade has no number
        public string State;
        public bool HasGoal;    // while a dash is new: where it goes. A boss's attack: his last aim. An archer that holds its bow: which way (x 100); a super archer's strafe too. A stun: x = how long, as the game counts it
        public float GoalX, GoalY;
        public byte GoalNumber; // the how manieth pick of a target in this state that aim belongs to, 0 for a dash
        public byte GoalHeading; // which way that target moved then (Heading.cs), for a boss that aims ahead of it. An ordinary enemy: which of its aims in this state (Aimed). A stun: how far the mage's or archer's volley was that it ended (MageVolley.cs, ArcherVolley.cs)

        /// <summary>What GoalHeading counts: how far the mage's or archer's volley was in the state that this one ended.</summary>
        internal const byte StunGoal = 3, VolleyGoal = 7; // GoalNumber of a blow, and of any other state after an archer's attack. Beside VolleyGoal the place is the state's first aim (AimBesideVolley)

        /// <summary>GoalNumber of a seeker that went off: where it was, and GoalHeading says which way it flew (SeekerSync).</summary>
        internal const byte TouchGoal = 8;

        /// <summary>GoalNumber of a state with whose beginning the game put the enemy somewhere else: a super summoner calls its orbs (SummonerOrbs). GoalHeading: how
        /// far the attack was that it cut off (EnemyStateSync.RushNotes).</summary>
        internal const byte PutGoal = 9;

        /// <summary>GoalNumber of a minion that has just gone to its summoner or its wizard at once: where that one stood (WizardHelpers).</summary>
        internal const byte HomeGoal = 10;

        /// <summary>GoalNumber of a stun with which a small boss's armor broke for all to see though it was off already (EnemyArmor).</summary>
        internal const byte ArmorGoal = 11;

        /// <summary>GoalNumber of a blow that has nothing else to say, at one whose stun has a clock of its own (BossStars): GoalX is the clock's length, and below 0 the host's has no stars
        /// (StunShows). With StunGoal and ArmorGoal such a blow says the same in GoalX.</summary>
        internal const byte ClockGoal = 12;

        internal static bool TellsAClock(byte goalNumber) => goalNumber == ClockGoal || goalNumber == StunGoal || goalNumber == ArmorGoal;

        /// <summary>Of a boss, a small boss, a pinata or a boss dummy in its stun: GoalX is that clock. 0: nobody has said.</summary>
        internal bool SaysAClock => HasGoal && TellsAClock(GoalNumber) && GoalX != 0f;

        internal bool BreaksArmorAgain => HasGoal && GoalNumber == ArmorGoal;

        internal bool IsPut => HasGoal && GoalNumber == PutGoal;

        /// <summary>Whether this one tells of a way home that the entry before did not know of yet.</summary>
        internal bool TellsOfAWayHome(EnemyStateEntry before) => HasGoal && GoalNumber == HomeGoal
            && !(before.HasGoal && before.GoalNumber == HomeGoal && before.GoalX == GoalX && before.GoalY == GoalY);

        /// <summary>
        /// Whether a minion that is far from its last place can have gone home, though nothing says so. Not in its attack or right after it: a wind minion dashes 5 units
        /// in one, and after a long picture of the host all of that lay between two messages. The guest showed two whirls of a way home and put it at the end of the dash
        /// (relic-kinds-2 2026-12-29_20-52-19, 142.6 s).
        /// </summary>
        internal bool MayHaveGoneHome(EnemyStateEntry before, string attack) => State != attack && before.State != attack;

        /// <summary>How far the host's volley went in the state before, 0: nothing was let off, or it was no volley.</summary>
        internal int HostSteps => HasGoal && (GoalNumber == StunGoal || GoalNumber == VolleyGoal) ? GoalHeading & ~BowHeard : 0;

        internal const byte BowHeard = 0x80; // beside the steps of VolleyGoal: an archer's bow, or an ordinary enemy's swing, had sounded. A blow says it as a note, in GoalY

        /// <summary>Whether the bow of the host's archer had been heard in the attack that this state ended.</summary>
        internal bool HeardTheBow => HasGoal && (GoalNumber == VolleyGoal && (GoalHeading & BowHeard) != 0 || GoalNumber == StunGoal && GoalY == 1f);

        // Whether a boss that picks a target for the nth time in a state aims where the host's boss did. With nobody
        // left a guest finds no target, but the host's boss may have picked one just before the last wizard fell.
        internal bool IsAimOf(int stateSeq, int pick, bool nobodyLeft)
        {
            if (!HasGoal || GoalNumber == 0 || StateSeq != stateSeq) return false;
            return GoalNumber == (byte)pick || (nobodyLeft && (sbyte)(byte)(GoalNumber - pick) > 0);
        }
    }

    // Wire format of EnemyState and EnemySpawn. Uses no Unity type.
    internal static class EnemyWire
    {
        internal const int MaxMessage = 1000;   // less where the line takes less: LiteNetLib begins with some 500 and tries larger ones
        internal const int LeastMessage = 256;  // room for one enemy whatever it does
        internal const int MaxStateName = 64;
        internal const int MaxKey = 128;
        internal const int MaxPath = 512;
        internal const byte NoTarget = 0xFF, NamedTarget = 6, PlaceTarget = 5;
        internal const byte OldState = 0xFF;    // began at least that many milliseconds ago
        internal const int LongMs = 0x1FFF;     // the state before lasted at least that long: how long follows. An enemy stays frozen for 11 s, and some attack for 15
        internal const int UsualMaxShield = 100; // of every enemy that never called up a shield (Health.Awake)
        private const int AgeFollows = 0x8000, GoalFollows = 0x4000, ShotsFollow = 0x2000;
        private const byte FacingCount = 5;
        private const int PlayerCount = 4;
        private const byte FacingBits = 0x07, UltimateBit = 0x08, TargetBits = 0x70, NoTargetBits = 0x70, ChoiceBit = 0x80;
        private const byte ArmorBit = 0x80, PiecesBit = 0x40; // in the byte of the name
        private const int MostNames = PiecesBit; // so no name's number reaches those bits
        private const int TargetShift = 4;
        private const int HeaderSize = 3;
        private const int LongestEntry = 45;    // without a state name and LongMs, and without a target that is no wizard
        private const float StepsPerUnit = 128f;
        private const int MaxSteps = 0x7FFFFF;  // 24 bits, 65536 units

        // [u16 tick][u8 count] { [u16 id][i24 x][i24 y][u8 facing, ultimate, target, choice][u16 target's id, or i24 x, i24 y][var hp][var maxHp][var shield x 2, +1: its maximum follows][var maxShield]
        //                        [u8 stateSeq][u16 lastedMs, goal follows, age follows, shots follow][u16 all of lastedMs, only if it is LongMs or more][u8 ageMs][u8 shots][i24 goal x][i24 goal y][u8 goal number][u8 goal heading]
        //                        [u8 name, top bit: armor off, next: pieces follow][str state][u8 pieces] }
        // The age is only there while a state is new, the goal while a dash is, during a boss's attack or a stun and once an archer has drawn. x and y in 1/128 unit. var: 7 bits a byte, lowest first. name: the how manieth state name of this
        // message it is; the string follows only where the name is new.
        /// <param name="room">The longest message the line takes as one packet, NetManager.UnreliableRoom.</param>
        internal static List<byte[]> WriteState(ushort tick, List<EnemyStateEntry> entries, int room = MaxMessage)
        {
            int longest = Math.Max(LeastMessage, Math.Min(MaxMessage, room));
            var messages = new List<byte[]>();
            int next = 0;
            while (next < entries.Count)
            {
                var w = _writer.Begin();
                w.Write(tick);
                w.Write((byte)0);
                byte count = 0;
                _names.Clear();
                while (next < entries.Count && count < byte.MaxValue)
                {
                    var e = entries[next];
                    if (e.State.Length > MaxStateName)
                        throw new InvalidDataException("enemy state name too long: " + e.State);
                    int name = _names.IndexOf(e.State);
                    int size = LongestEntry + (e.LastedMs >= LongMs ? 2 : 0) + (e.Target == PlaceTarget ? 6 : e.Target == NamedTarget ? 2 : 0) + (name < 0 ? 2 + System.Text.Encoding.UTF8.GetByteCount(e.State) : 0);
                    if (count > 0 && (_writer.Length + size > longest || name < 0 && _names.Count == MostNames)) break;
                    w.Write(e.Id);
                    WriteSteps(w, Steps(e.X));
                    WriteSteps(w, Steps(e.Y));
                    w.Write((byte)(e.Facing | (e.Ultimate ? UltimateBit : 0) | (e.Choice ? ChoiceBit : 0)
                                   | (e.Target == NoTarget ? NoTargetBits : e.Target << TargetShift)));
                    if (e.Target == NamedTarget) w.Write(e.TargetId);
                    else if (e.Target == PlaceTarget)
                    {
                        WriteSteps(w, Steps(e.TargetX));
                        WriteSteps(w, Steps(e.TargetY));
                    }
                    WriteVar(w, e.Hp);
                    WriteVar(w, e.MaxHp);
                    WriteVar(w, e.Shield << 1 | (e.MaxShield != 0 ? 1 : 0));
                    if (e.MaxShield != 0) WriteVar(w, e.MaxShield);
                    w.Write(e.StateSeq);
                    w.Write((ushort)(Math.Min(e.LastedMs, (ushort)LongMs) | (e.AgeMs == OldState ? 0 : AgeFollows) | (e.HasGoal ? GoalFollows : 0) | (e.Shots > 0 ? ShotsFollow : 0)));
                    if (e.LastedMs >= LongMs) w.Write(e.LastedMs);
                    if (e.AgeMs != OldState) w.Write(e.AgeMs);
                    if (e.Shots > 0) w.Write(e.Shots);
                    if (e.HasGoal)
                    {
                        WriteSteps(w, Steps(e.GoalX));
                        WriteSteps(w, Steps(e.GoalY));
                        w.Write(e.GoalNumber);
                        w.Write(e.GoalHeading);
                    }
                    w.Write((byte)((name < 0 ? _names.Count : name) | (e.ArmorOff ? ArmorBit : 0) | (e.Pieces > 0 ? PiecesBit : 0)));
                    if (name < 0)
                    {
                        w.Write(e.State);
                        _names.Add(e.State);
                    }
                    if (e.Pieces > 0) w.Write(e.Pieces);
                    count++;
                    next++;
                }
                byte[] message = _writer.Message();
                message[HeaderSize - 1] = count;
                messages.Add(message);
            }
            return messages;
        }

        internal const int TimeSize = 2;

        /// <summary>A message of the stream ends with the host's time in milliseconds, its last 16 bits (StreamClock). One inside another message does not.</summary>
        internal static byte[] WithTime(byte[] message, ushort ms)
        {
            var timed = new byte[message.Length + TimeSize];
            message.CopyTo(timed, 0);
            timed[message.Length] = (byte)ms;
            timed[message.Length + 1] = (byte)(ms >> 8);
            return timed;
        }

        /// <summary>One of the stream, with its time.</summary>
        internal static ushort ReadState(byte[] data, List<EnemyStateEntry> entries, out ushort ms)
        {
            ushort tick = ReadState(data, entries);
            if (data.Length < _readTo + TimeSize) throw new EndOfStreamException("enemy state without its time"); // or cut
            ms = (ushort)(data[_readTo] | data[_readTo + 1] << 8);
            return tick;
        }

        /// <summary>A tick in which there is nothing to tell of any enemy (RollCall).</summary>
        internal static byte[] WriteNobody(ushort tick)
        {
            var w = _writer.Begin();
            w.Write(tick);
            w.Write((byte)0);
            return _writer.Message();
        }

        // Throws on a message that is not valid as a whole; entries must not be used then.
        internal static ushort ReadState(byte[] data, List<EnemyStateEntry> entries)
        {
            entries.Clear();
            _names.Clear();
            var r = _reader.Over(data);
            ushort tick = r.ReadUInt16();
            int count = r.ReadByte();
            for (int i = 0; i < count; i++)
            {
                var e = new EnemyStateEntry
                {
                    Id = r.ReadUInt16(),
                    X = ReadSteps(r) / StepsPerUnit,
                    Y = ReadSteps(r) / StepsPerUnit
                };
                int flags = r.ReadByte();
                e.Facing = (byte)(flags & FacingBits);
                e.Ultimate = (flags & UltimateBit) != 0;
                e.Choice = (flags & ChoiceBit) != 0;
                int target = (flags & TargetBits) >> TargetShift;
                e.Target = target == NoTargetBits >> TargetShift ? NoTarget : (byte)target;
                if (e.Facing >= FacingCount) throw new InvalidDataException("enemy facing out of range: " + e.Facing);
                if (e.Target != NoTarget && e.Target != NamedTarget && e.Target != PlaceTarget && target >= PlayerCount) throw new InvalidDataException("enemy target out of range: " + target);
                if (e.Target == NamedTarget) e.TargetId = r.ReadUInt16();
                else if (e.Target == PlaceTarget)
                {
                    e.TargetX = ReadSteps(r) / StepsPerUnit;
                    e.TargetY = ReadSteps(r) / StepsPerUnit;
                }
                e.Hp = ReadVar(r);
                e.MaxHp = ReadVar(r);
                int shield = ReadVar(r);
                e.Shield = (int)((uint)shield >> 1);
                e.MaxShield = (shield & 1) != 0 ? ReadVar(r) : 0;
                e.StateSeq = r.ReadByte();
                int lasted = r.ReadUInt16();
                e.LastedMs = (ushort)(lasted & LongMs);
                if (e.LastedMs == LongMs && (e.LastedMs = r.ReadUInt16()) < LongMs) throw new InvalidDataException("enemy state time told long: " + e.LastedMs);
                e.AgeMs = (lasted & AgeFollows) != 0 ? r.ReadByte() : OldState;
                e.Shots = (lasted & ShotsFollow) != 0 ? r.ReadByte() : (byte)0;
                e.HasGoal = (lasted & GoalFollows) != 0;
                if (e.HasGoal)
                {
                    e.GoalX = ReadSteps(r) / StepsPerUnit;
                    e.GoalY = ReadSteps(r) / StepsPerUnit;
                    e.GoalNumber = r.ReadByte();
                    e.GoalHeading = r.ReadByte();
                }
                int name = r.ReadByte();
                e.ArmorOff = (name & ArmorBit) != 0;
                bool pieces = (name & PiecesBit) != 0;
                name &= ~(ArmorBit | PiecesBit);
                if (name > _names.Count) throw new InvalidDataException("unknown enemy state name: " + name);
                if (name == _names.Count) _names.Add(ReadString(r, MaxStateName));
                e.State = _names[name];
                e.Pieces = pieces ? r.ReadByte() : (byte)0;
                entries.Add(e);
            }
            _readTo = (int)r.BaseStream.Position;
            _reader.Done();
            return tick;
        }

        // Main thread only, like all enemy messages.
        private static readonly List<string> _names = new List<string>();
        private static readonly WireReader _reader = new WireReader();
        private static int _readTo; // where the last enemy of the last message ended
        private static readonly WireWriter _writer = new WireWriter();

        // True if a guest would be told the same about both. The age alone is no news.
        internal static bool LooksSame(EnemyStateEntry a, EnemyStateEntry b) =>
            Steps(a.X) == Steps(b.X) && Steps(a.Y) == Steps(b.Y) && a.Facing == b.Facing && a.Hp == b.Hp && a.MaxHp == b.MaxHp && a.Shield == b.Shield && a.MaxShield == b.MaxShield
            && a.StateSeq == b.StateSeq && a.LastedMs == b.LastedMs && a.Shots == b.Shots && a.Pieces == b.Pieces && a.Ultimate == b.Ultimate && a.ArmorOff == b.ArmorOff && a.Choice == b.Choice && a.Target == b.Target && a.TargetId == b.TargetId && Steps(a.TargetX) == Steps(b.TargetX) && Steps(a.TargetY) == Steps(b.TargetY) && a.State == b.State
            && a.GoalNumber == b.GoalNumber && a.GoalHeading == b.GoalHeading
            // That a goal is no longer sent is no news either.
            && (!a.HasGoal || !b.HasGoal || (Steps(a.GoalX) == Steps(b.GoalX) && Steps(a.GoalY) == Steps(b.GoalY)));

        /// <summary>A part of a place or a way as a guest reads it.</summary>
        internal static float AsTold(float units) => Steps(units) / StepsPerUnit;

        private static int Steps(float units) =>
            (int)Math.Round(WireFit.Within("place of an enemy", units, -MaxSteps / StepsPerUnit, MaxSteps / StepsPerUnit) * (double)StepsPerUnit);

        private static void WriteSteps(BinaryWriter w, int steps)
        {
            w.Write((ushort)steps);
            w.Write((byte)(steps >> 16));
        }

        private static int ReadSteps(BinaryReader r)
        {
            int low = r.ReadUInt16();
            return low | (sbyte)r.ReadByte() << 16;
        }

        private static void WriteVar(BinaryWriter w, int value)
        {
            uint rest = (uint)value;
            for (; rest > 0x7F; rest >>= 7) w.Write((byte)(rest | 0x80));
            w.Write((byte)rest);
        }

        private static int ReadVar(BinaryReader r)
        {
            uint value = 0;
            for (int shift = 0; shift < 35; shift += 7)
            {
                byte b = r.ReadByte();
                value |= (uint)(b & 0x7F) << shift;
                if (b < 0x80) return (int)value;
            }
            throw new InvalidDataException("number too long");
        }

        /// <summary>The kind of parent that marks a part of the enemy with the id Index, which split (0-3 are real parents, 4 is SceneEnemySync's).</summary>
        internal const byte PartOf = 5;

        /// <summary>How a part of an enemy that split is thrown: from where, and how high.</summary>
        internal struct Throw
        {
            public float FromX, FromY, Height;
        }

        private const byte CardBit = 1, StateBit = 2;
        private const byte HealthBit = 8; // its most health and what it has of it follow (WithHealth)
        private const byte CalledBit = 4; // an orb that a super summoner called (SummonerOrbs), or the last boss in his ultimate (LaserOrbs)

        // [u16 id][str key][f32 x][f32 y][ParentRef][u8 card, state follows]. card: a summoning card is shown
        // first and the enemy stands there once it has turned. The state is an EnemyState message of its own (WithState).
        /// <param name="thrown">Goes with a part only.</param>
        internal static byte[] WriteSpawn(int id, string key, float x, float y, ParentRef parent, bool card, Throw thrown = default,
                                          bool called = false)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((ushort)id);
                w.Write(key);
                w.Write(x);
                w.Write(y);
                SpawnData.WriteParent(w, parent);
                w.Write((byte)((card ? CardBit : 0) | (called ? CalledBit : 0)));
                if (parent.Kind == PartOf)
                {
                    w.Write(thrown.FromX);
                    w.Write(thrown.FromY);
                    w.Write(thrown.Height);
                }
                return ms.ToArray();
            }
        }

        /// <summary>The same spawn with what the enemy does now. Not for a part of an enemy that split: the flags are not the last byte there.</summary>
        internal static byte[] WithState(byte[] spawn, ushort tick, EnemyStateEntry state)
        {
            byte[] told = WriteState(tick, new List<EnemyStateEntry> { state })[0];
            var message = new byte[spawn.Length + told.Length];
            spawn.CopyTo(message, 0);
            told.CopyTo(message, spawn.Length);
            message[spawn.Length - 1] |= StateBit;
            return message;
        }

        /// <summary>The same spawn with the health that the host's has. Neither for a part nor together with a state, which has the health in it.</summary>
        internal static byte[] WithHealth(byte[] spawn, int max, int hp)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(spawn);
                WriteVar(w, max);
                WriteVar(w, hp);
                byte[] message = ms.ToArray();
                message[spawn.Length - 1] |= HealthBit;
                return message;
            }
        }

        internal static void ReadSpawn(byte[] data, out int id, out string key, out float x, out float y,
                                       out ParentRef parent, out bool card, out Throw thrown) =>
            ReadSpawn(data, out id, out key, out x, out y, out parent, out card, out thrown, out _, out _);

        internal static void ReadSpawn(byte[] data, out int id, out string key, out float x, out float y,
                                       out ParentRef parent, out bool card, out Throw thrown, out EnemyStateEntry? state, out ushort tick) =>
            ReadSpawn(data, out id, out key, out x, out y, out parent, out card, out thrown, out state, out tick, out _, out _, out _);

        /// <param name="state">Null: it is not told.</param>
        /// <param name="maxHp">0: the health is not told.</param>
        internal static void ReadSpawn(byte[] data, out int id, out string key, out float x, out float y,
                                       out ParentRef parent, out bool card, out Throw thrown, out EnemyStateEntry? state, out ushort tick,
                                       out bool called, out int maxHp, out int hp)
        {
            thrown = default;
            called = false;
            maxHp = hp = 0;
            state = null;
            tick = 0;
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                id = r.ReadUInt16();
                key = ReadString(r, MaxKey);
                x = ReadFinite(r);
                y = ReadFinite(r);
                parent = SpawnData.ReadParent(r);
                if (parent.ChildPath.Length > MaxPath) throw new InvalidDataException("enemy parent path too long");
                byte flags = r.ReadByte();
                card = (flags & CardBit) != 0;
                called = (flags & CalledBit) != 0;
                if (parent.Kind == PartOf) thrown = new Throw { FromX = ReadFinite(r), FromY = ReadFinite(r), Height = ReadFinite(r) };
                if ((flags & HealthBit) != 0)
                {
                    maxHp = ReadVar(r);
                    hp = ReadVar(r);
                    if (maxHp <= 0 || hp < 0) throw new InvalidDataException($"health of a new enemy: {hp} of {maxHp}");
                }
                if ((flags & StateBit) == 0) return;
                var one = new List<EnemyStateEntry>();
                tick = ReadState(r.ReadBytes(data.Length), one);
                if (one.Count != 1 || one[0].Id != id) throw new InvalidDataException("the state of a new enemy is not its own");
                state = one[0];
            }
        }

        internal static float ReadFinite(BinaryReader r)
        {
            float v = r.ReadSingle();
            if (float.IsNaN(v) || float.IsInfinity(v)) throw new InvalidDataException("position is not a number");
            return v;
        }

        internal static string ReadString(BinaryReader r, int max)
        {
            string s = WireRead.Text(r);
            if (s.Length > max) throw new InvalidDataException("string too long: " + s.Length);
            return s;
        }
    }
}

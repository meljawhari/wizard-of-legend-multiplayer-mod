using System;
using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    // The message EnemyDied: an enemy or minion of the host is dead or gone. An empty message says instead that
    // everything before it was about the floor before. Uses no Unity type.
    // [u16 id][u8 flags][u8 element of the last blow, +128 if a summoner had brought it, +64 if its armor had just fallen,
    // +32 if the picture of its last attack had made its sound][u8 number of the state in which it
    // died][u8 shots that it made in that one], only if it is still there: [f32 x][f32 y] of its body [i16 x][i16 y] of its speed in 1/100 unit a second, only for a seeker that went off: [u8 which way it flew (Heading.cs)], only if it attacked just before: [u8 number of that state][u16 ms that
    // it lasted][u8 how far a mage's volley or a boss's attack was][u8 what a boss's attack had noted], only if a wizard gave the blow: [u8 slot][str arcana], and only if a short state had
    // just ended: [u8 length][that state as an EnemyState message of its own]. It is in no other message if the enemy died before the next.
    internal struct EnemyDeath
    {
        internal const int MaxArcana = 64;
        private const byte KilledBit = 1, VanishedBit = 2, StruckBit = 4, LetOffBit = 8, ByWizardBit = 16, AttackBit = 32, PlacedBit = 64, StateBit = 128;
        private const byte LastElement = 9; // ElementType.Poison
        private const byte SummonedBit = 128, ArmorBit = 64, SoundedBit = 32; // in the byte of the element: the flags are full

        public ushort Id;
        public bool Killed;   // it had no health left; a minion can also go because its time is up
        public bool Vanished; // it did not die, it is gone
        public bool Struck;   // a seeker that went off; X and Y are where it did
        public byte Heading;  // of that seeker: which way it flew (Heading.cs)
        public bool LetOff;   // its last attack had come off
        public byte? Attack;  // number of the state in which it last attacked (EnemyStateEntry.StateSeq), null = not just before
        public ushort AttackMs; // how long that lasted
        public byte AttackSteps; // how far a mage's or an archer's volley was (MageVolley.cs, ArcherVolley.cs) or a boss's attack (AttackBeats.cs), 0 = another attack
        public byte AttackNotes; // of a boss's attack: what it had noted by then; of an archer's: 1 = its bow was heard
        /// <summary>What a blow says of an orb's rush or an earth mage's rock (EnemyStateSync.RushNotes): it is over, it is thrown. Not told from AttackNotes, which counts
        /// for those attacks too: a rock that was thrown had two notes, and no guest saw it fly (last-shots 2026-12-28_23-41-39, EarthMage-throw-killed).</summary>
        public bool AttackDone;
        private const byte DoneBit = 0x80; // of the byte with the notes
        public bool Placed;   // where its body was is told: a guest's copy of one that died in a dash ran on for a moment
        public float X, Y;
        public float SpeedX, SpeedY; // of that body: the last blow pushed it, and it slides on
        public byte LastState; // number of the state in which it died, and the shots that it made in it (EnemyShots.cs)
        public byte Shots;
        public byte Pieces;    // of its wave that had come up (WavePieces.cs); of a thunder archer: how often its anchors had sent lightning (AnchorBeats.cs)
        public byte Element;  // of the last blow
        // A summoner had brought it: the game counts no defeat of it for relics and the outfit that grow with defeats.
        public bool Summoned;
        public bool ArmorFell; // so shortly before that a guest may not have seen it
        public bool Sounded;  // the picture of its last attack had made its sound (EnemySwings.cs)
        public byte? Killer;  // the wizard to whom the game counts the defeat, null = nobody
        public string? Arcana; // of that wizard's blow, may be empty
        public EnemyStateEntry? Before; // its last short state, see EndedStates.LastBeforeDeath

        internal byte[] Write()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(Id);
                w.Write((byte)((Killed ? KilledBit : 0) | (Vanished ? VanishedBit : 0) | (Struck ? StruckBit : 0)
                               | (LetOff ? LetOffBit : 0) | (Killer.HasValue ? ByWizardBit : 0) | (Attack.HasValue ? AttackBit : 0)
                               | (Placed ? PlacedBit : 0) | (Before.HasValue ? StateBit : 0)));
                w.Write((byte)(Element | (Summoned ? SummonedBit : 0) | (ArmorFell ? ArmorBit : 0) | (Sounded ? SoundedBit : 0)));
                w.Write(LastState);
                w.Write(Shots);
                w.Write(Pieces);
                if (Placed)
                {
                    w.Write(X);
                    w.Write(Y);
                    w.Write(Hundredths(SpeedX));
                    w.Write(Hundredths(SpeedY));
                }
                if (Struck) w.Write(Heading);
                if (Attack.HasValue)
                {
                    w.Write(Attack.Value);
                    w.Write(AttackMs);
                    w.Write(AttackSteps);
                    w.Write((byte)(WireFit.Byte("notes of an attack", AttackNotes, DoneBit - 1) | (AttackDone ? DoneBit : 0)));
                }
                if (Killer.HasValue)
                {
                    w.Write(Killer.Value);
                    w.Write(Arcana ?? "");
                }
                if (Before.HasValue)
                {
                    byte[] state = EnemyWire.WriteState(0, new List<EnemyStateEntry> { Before.Value })[0];
                    w.Write((byte)state.Length);
                    w.Write(state);
                }
                return ms.ToArray();
            }
        }

        private static short Hundredths(float speed) => (short)Math.Round(WireFit.Within("speed of a dying enemy", speed, -300f, 300f) * 100f);

        internal static EnemyDeath Read(byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                var death = new EnemyDeath { Id = r.ReadUInt16() };
                byte flags = r.ReadByte();
                death.Killed = (flags & KilledBit) != 0;
                death.Vanished = (flags & VanishedBit) != 0;
                death.Struck = (flags & StruckBit) != 0;
                death.LetOff = (flags & LetOffBit) != 0;
                byte element = r.ReadByte();
                death.Summoned = (element & SummonedBit) != 0;
                death.ArmorFell = (element & ArmorBit) != 0;
                death.Sounded = (element & SoundedBit) != 0;
                death.Element = (byte)(element & ~(SummonedBit | ArmorBit | SoundedBit));
                if (death.Element > LastElement) throw new InvalidDataException("unknown element: " + death.Element);
                death.LastState = r.ReadByte();
                death.Shots = r.ReadByte();
                death.Pieces = r.ReadByte();
                if ((flags & PlacedBit) != 0)
                {
                    death.Placed = true;
                    death.X = WireRead.Finite(r);
                    death.Y = WireRead.Finite(r);
                    death.SpeedX = r.ReadInt16() / 100f;
                    death.SpeedY = r.ReadInt16() / 100f;
                }
                if (death.Struck) death.Heading = r.ReadByte();
                if ((flags & AttackBit) != 0)
                {
                    death.Attack = r.ReadByte();
                    death.AttackMs = r.ReadUInt16();
                    death.AttackSteps = r.ReadByte();
                    byte notes = r.ReadByte();
                    death.AttackNotes = (byte)(notes & ~DoneBit);
                    death.AttackDone = (notes & DoneBit) != 0;
                }
                if ((flags & ByWizardBit) != 0)
                {
                    death.Killer = r.ReadByte();
                    if (death.Killer >= NetManager.MaxSlots) throw new InvalidDataException("no such wizard: " + death.Killer);
                    death.Arcana = WireRead.Name(r, MaxArcana);
                }
                if ((flags & StateBit) != 0)
                {
                    byte[] state = r.ReadBytes(r.ReadByte());
                    var one = new List<EnemyStateEntry>();
                    EnemyWire.ReadState(state, one);
                    if (one.Count != 1 || one[0].Id != death.Id) throw new InvalidDataException("the last state of a dead enemy is not its own");
                    death.Before = one[0];
                }
                if (r.BaseStream.Position != data.Length) throw new InvalidDataException("an enemy's death of " + data.Length + " bytes");
                return death;
            }
        }
    }

    // Guest: the last way of an enemy that died. Its body is shown up to a fourth of a second behind the host's (EnemyStateSync.ShowBody).
    // It glides to where it belongs. Put there at once, a lancer that was killed in its leap jumped over four units.
    internal struct LastWay
    {
        internal const float Sec = 0.2f; // one that is as far behind then goes at about twice its speed

        public float X, Y; // where it shows
        private readonly float _behindX, _behindY; // how far it was from where it belongs
        private float _left;

        internal LastWay(float x, float y, float toX, float toY)
        {
            X = x;
            Y = y;
            _behindX = x - toX;
            _behindY = y - toY;
            _left = Sec;
        }

        /// <summary>Only what has passed since the news. One frame of 184 ms was counted, and a ghoul that a barrel had thrown was 5.8 units further in the next picture (rooms-earth-2
        /// 2026-12-29_20-23-38, 236.8 s). If the game stands still before the news within the same frame, the engine has that in the length of the next one
        /// (last-shots 2026-12-30_16-26-00, 437 s: the whole glide in one picture).</summary>
        /// <param name="heardAt">Real time, as now.</param>
        internal static float Passed(float heardAt, float now, float frameSec) => Math.Min(frameSec, Math.Max(0f, now - heardAt));

        /// <param name="toX">Where it belongs now. An enemy that died in a leap flies on.</param>
        /// <returns>False: it is there.</returns>
        internal bool Step(float dt, float toX, float toY)
        {
            _left = Math.Max(0f, _left - dt);
            X = toX + _behindX * _left / Sec;
            Y = toY + _behindY * _left / Sec;
            return _left > 0f;
        }
    }
}

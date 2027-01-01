using System.IO;

namespace WolMultiplayer.Network
{
    // One wizard in a PlayerState message.
    internal struct PlayerRow
    {
        public byte Slot;
        public float X, Y;
        public byte Heading;     // which way it moves, see Heading.cs
        public int Hp;
        public int Shield;       // what is left of its shield, at most 65535
        public bool Dead, Held;  // Held: by a grab
        public bool Shoved;      // something that rushed into it takes it along, see BodyShoves.cs
        public bool Free;        // stands or walks
        public bool Falling;     // into a pit, see OwnFall.cs
        public int Casting;      // the slot of the arcana that it is casting, or -1
        public byte Faces;       // FacingDirection, see WizardFacing.cs
        public byte Moves;       // counts how often the host put it somewhere else at once, see HostMoves
        public float MoveX, MoveY;
        public ushort Applied;   // the last input this state already includes
        public float Charge;     // of the signature arcana
        public bool Charged;
        public bool Uses;        // changes with each use of the signature, see SpentMeter.MissedFull
        public ushort Met;       // see StunnedInput.cs
        public uint MetStunned;
        public ulong MetByButton; // StunnedInput.ByButton
        public ushort Shot;      // the input of its last shot, see LastShot
        public bool Pulled;      // flies to a place by itself: into a room that locks, or back out of a pit
        public CutCast FallCut;  // while it falls, is pulled or lies dead: the cast that this ended (LateShots.cs)

        // One bad number in the physics body would break this wizard for good.
        internal bool IsUsable(int slots) => Slot < slots && Faces < CopyFacing.Ways && IsFinite(X) && IsFinite(Y) && IsFinite(MoveX) && IsFinite(MoveY) && IsFinite(Charge);

        internal static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }

    // PlayerState 0x08, host to guests, 60 times a second:
    //   [u16 number][u8 n]{[u8 slot][f32 x][f32 y][u8 heading][i32 hp][u16 shield][u8 flags][f32 move x][f32 move y]
    //                      [u16 applied][f32 charge][u8 1 charged, then two bits: moves, then three: faces, 64 pulled, 128 uses][u16 met][u32 met stunned][u8 bit n: button n of an input began nothing though another one of it counts]{[u8 how many inputs ago]}*those[charges, see SkillCharges]
    //                      [u16 shot], and while it falls, is pulled or is dead [u8 the slot of the arcana that this cut short, 128 more if it had fired, 255 none]
    //                      (unless none: [u8 shots made][u8 held][u8 cast][u16 press][f32 x][f32 y]([f32 held x][f32 held y], if any was held))}*n
    // Uses no Unity type.
    internal static class PlayerStateWire
    {
        internal const int CountOffset = sizeof(ushort);
        private const byte DeadFlag = 1, HeldFlag = 2, FreeFlag = 4, FallFlag = 64, ShoveFlag = 128;
        private const byte FiredFlag = 128;
        private const int CastShift = 3; // the three bits after them: 1 + the slot of the arcana, or 0
        private const int MovesShift = 1; // beside "charged"
        private const int FacesShift = 3; // beside those
        private const byte PulledFlag = 64, UsesFlag = 128;

        internal static void Write(BinaryWriter w, PlayerRow p, byte[] charges)
        {
            w.Write(p.Slot);
            w.Write(p.X);
            w.Write(p.Y);
            w.Write(p.Heading);
            w.Write(p.Hp);
            w.Write(WireFit.UShort("shield of a wizard", p.Shield));
            w.Write((byte)((p.Dead ? DeadFlag : 0) | (p.Held ? HeldFlag : 0) | (p.Free ? FreeFlag : 0) | (p.Falling ? FallFlag : 0) | (p.Shoved ? ShoveFlag : 0) | (p.Casting + 1) << CastShift));
            w.Write(p.MoveX);
            w.Write(p.MoveY);
            w.Write(p.Applied);
            w.Write(p.Charge);
            w.Write((byte)((p.Charged ? 1 : 0) | p.Moves << MovesShift | (p.Faces & 7) << FacesShift | (p.Pulled ? PulledFlag : 0) | (p.Uses ? UsesFlag : 0)));
            w.Write(p.Met);
            w.Write(p.MetStunned);
            WriteByButton(w, p.MetByButton);
            SkillCharges.Write(w, charges);
            w.Write(p.Shot);
            if (p.Falling || p.Pulled || p.Dead) Write(w, p.FallCut);
        }

        // Nearly always one byte, a 0.
        private static void WriteByButton(BinaryWriter w, ulong all)
        {
            int which = 0;
            for (int skill = 0; skill < InputState.Skills; skill++) if ((all >> 8 * skill & 255) != 0) which |= 1 << skill;
            w.Write((byte)which);
            for (int skill = 0; skill < InputState.Skills; skill++) if ((which & 1 << skill) != 0) w.Write((byte)((all >> 8 * skill & 255) - 1));
        }

        private static ulong ReadByButton(BinaryReader r)
        {
            int which = r.ReadByte();
            if (which >> InputState.Skills != 0) throw new InvalidDataException($"PlayerState: buttons {which:X} began nothing");
            ulong all = 0;
            for (int skill = 0; skill < InputState.Skills; skill++)
            {
                if ((which & 1 << skill) == 0) continue;
                int behind = r.ReadByte();
                if (behind >= StunnedInput.LetGoKnown) throw new InvalidDataException($"PlayerState: a press {behind} inputs ago");
                all |= (ulong)(behind + 1) << 8 * skill;
            }
            return all;
        }

        private static void Write(BinaryWriter w, CutCast cut)
        {
            w.Write(cut.Met);
            w.Write(cut.Begun);
            if (!cut.Cast.IsKnown)
            {
                w.Write(WizardHit.NoCast);
                return;
            }
            w.Write((byte)(cut.Cast.Skill | (cut.Fired ? FiredFlag : 0)));
            w.Write(cut.Made);
            w.Write(cut.Held);
            w.Write(cut.Cast.Number);
            w.Write(cut.Cast.Press);
            w.Write(cut.X);
            w.Write(cut.Y);
            if (cut.Held == 0) return;
            w.Write(cut.HeldX);
            w.Write(cut.HeldY);
        }

        private static CutCast ReadCut(BinaryReader r)
        {
            ushort met = r.ReadUInt16(), begun = r.ReadUInt16();
            byte first = r.ReadByte();
            if (first == WizardHit.NoCast) return new CutCast { Met = met, Begun = begun };
            int skill = first & ~FiredFlag;
            if (skill >= SkillCharges.Slots) throw new InvalidDataException($"PlayerState: a fall or a death cut arcana {skill} short");
            var cut = new CutCast
            {
                Fired = (first & FiredFlag) != 0, Made = r.ReadByte(), Held = r.ReadByte(),
                Cast = new CastId { Skill = skill, Number = r.ReadByte(), Press = r.ReadUInt16() },
                X = r.ReadSingle(), Y = r.ReadSingle(), Met = met, Begun = begun
            };
            if (cut.Held > 0)
            {
                cut.HeldX = r.ReadSingle();
                cut.HeldY = r.ReadSingle();
            }
            if (!PlayerRow.IsFinite(cut.X) || !PlayerRow.IsFinite(cut.Y) || !PlayerRow.IsFinite(cut.HeldX) || !PlayerRow.IsFinite(cut.HeldY)) throw new InvalidDataException("PlayerState: a cast was cut short nowhere");
            return cut;
        }

        // Reads the number and says how many wizards follow.
        internal static int ReadCount(BinaryReader r, int slots)
        {
            r.ReadUInt16(); // used on arrival
            int count = r.ReadByte();
            if (count > slots) throw new InvalidDataException($"PlayerState for {count} players");
            return count;
        }

        internal static PlayerRow Read(BinaryReader r, byte[] charges)
        {
            var p = new PlayerRow { Slot = r.ReadByte(), X = r.ReadSingle(), Y = r.ReadSingle(), Heading = r.ReadByte(), Hp = r.ReadInt32(), Shield = r.ReadUInt16() };
            byte flags = r.ReadByte();
            p.Dead = (flags & DeadFlag) != 0;
            p.Held = (flags & HeldFlag) != 0;
            p.Free = (flags & FreeFlag) != 0;
            p.Falling = (flags & FallFlag) != 0;
            p.Shoved = (flags & ShoveFlag) != 0;
            p.Casting = (flags >> CastShift & 7) - 1;
            p.MoveX = r.ReadSingle();
            p.MoveY = r.ReadSingle();
            p.Applied = r.ReadUInt16();
            p.Charge = r.ReadSingle();
            byte more = r.ReadByte();
            p.Charged = (more & 1) != 0;
            p.Moves = (byte)(more >> MovesShift & HostMoves.Counts - 1);
            p.Faces = (byte)(more >> FacesShift & 7);
            p.Pulled = (more & PulledFlag) != 0;
            p.Uses = (more & UsesFlag) != 0;
            p.Met = r.ReadUInt16();
            p.MetStunned = r.ReadUInt32();
            p.MetByButton = ReadByButton(r);
            SkillCharges.Read(r, charges);
            p.Shot = r.ReadUInt16();
            if (p.Falling || p.Pulled || p.Dead) p.FallCut = ReadCut(r);
            return p;
        }
    }
}

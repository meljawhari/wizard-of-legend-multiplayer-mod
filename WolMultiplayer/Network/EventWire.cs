using System.IO;

namespace WolMultiplayer.Network
{
    // Short messages from the host to the guests about one thing that happened. No Unity types.
    // The readers throw on a message that is not valid as a whole.
    internal static class EventWire
    {
        internal static T Whole<T>(BinaryReader r, T message)
        {
            if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException("bytes left over");
            return message;
        }
    }

    // EntitySpawn 0x1B: a summoner's minion.
    internal struct MinionSpawn
    {
        public int Id, SummonerId;
        public string Prefab;
        public float X, Y; // a seeker's throw target
        public int Hp;
        public bool Signature, Upgraded; // of the cast, for the helper of a wizard

        // [u16 id][u16 summoner id][str prefab][f32 x][f32 y][i32 hp][bool signature][bool upgraded]
        internal byte[] Write()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((ushort)Id);
                w.Write((ushort)SummonerId);
                w.Write(Prefab);
                w.Write(X);
                w.Write(Y);
                w.Write(Hp);
                w.Write(Signature);
                w.Write(Upgraded);
                return ms.ToArray();
            }
        }

        internal static MinionSpawn Read(byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data)))
                return EventWire.Whole(r, new MinionSpawn
                {
                    Id = r.ReadUInt16(), SummonerId = r.ReadUInt16(), Prefab = EnemyWire.ReadString(r, EnemyWire.MaxKey),
                    X = WireRead.Finite(r), Y = WireRead.Finite(r), Hp = r.ReadInt32(), Signature = r.ReadBoolean(), Upgraded = r.ReadBoolean(),
                });
        }
    }

    // SkillPickup 0x0C: a wizard took an arcana.
    internal struct SkillTaken
    {
        public byte Slot;
        public string Skill;
        public bool Signature, Empowered;
        public bool FromFloor; // taken from a drop that lay at (X, Y)
        public float X, Y;

        // [u8 slot][str skill][bool signature][bool empowered][bool from the floor], then [f32 x][f32 y]
        internal byte[] Write()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(Slot);
                w.Write(Skill);
                w.Write(Signature);
                w.Write(Empowered);
                w.Write(FromFloor);
                if (FromFloor)
                {
                    w.Write(X);
                    w.Write(Y);
                }
                return ms.ToArray();
            }
        }

        internal static SkillTaken Read(byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                var taken = new SkillTaken
                {
                    Slot = r.ReadByte(), Skill = EnemyWire.ReadString(r, EnemyWire.MaxKey),
                    Signature = r.ReadBoolean(), Empowered = r.ReadBoolean(), FromFloor = r.ReadBoolean(),
                };
                if (taken.FromFloor)
                {
                    taken.X = WireRead.Finite(r);
                    taken.Y = WireRead.Finite(r);
                }
                return EventWire.Whole(r, taken);
            }
        }
    }

    // PvpSkillDrop 0x0A: an arcana lies in the arena.
    internal struct ArenaDrop
    {
        public float X, Y; // where it comes to lie
        public float FromX, FromY; // where it appears: it hops up to 1.5 units from there
        public bool Hops;
        public bool Portal; // the arena gave it, through a portal; not one that a wizard put down for another
        public string Skill; // with the game's own endings for signature, empowered and new
        public bool TimesOut;

        // [f32 x][f32 y][str skill][bool times out][f32 from x][f32 from y][bool hops][bool portal]
        internal byte[] Write()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(X);
                w.Write(Y);
                w.Write(Skill);
                w.Write(TimesOut);
                w.Write(FromX);
                w.Write(FromY);
                w.Write(Hops);
                w.Write(Portal);
                return ms.ToArray();
            }
        }

        internal static ArenaDrop Read(byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data)))
                return EventWire.Whole(r, new ArenaDrop
                {
                    X = WireRead.Finite(r), Y = WireRead.Finite(r),
                    Skill = EnemyWire.ReadString(r, EnemyWire.MaxKey), TimesOut = r.ReadBoolean(),
                    FromX = WireRead.Finite(r), FromY = WireRead.Finite(r), Hops = r.ReadBoolean(), Portal = r.ReadBoolean(),
                });
        }
    }

    // SurvivalPull 0x39: a room that locked pulls this wizard to a place.
    internal struct RoomPull
    {
        private const float FarthestPlace = 1e5f;
        public byte Slot;
        public float X, Y;
        public byte Number; // of this wizard's pulls (PullsMet); in FallPlace 0 as the fall begins, PitReturn.ComesBack as it ends, PitReturn.FallsAnew as it begins once more, PitReturn.IsDown as the flight back does
        public byte Faces;  // which way it looks on its way there; 0 in FallPlace, where nobody reads it
        public ushort Blow; // the last blow that stunned or froze it before (HitNews.LastBlow); 0 = none. In FallPlace with IsDown the flight, as CameDown counts
        public float FromX, FromY; // where the flight began on the host, see BeginPlaces; 0 in FallPlace

        // [u8 slot][f32 x][f32 y][u8 number][u8 faces][u16 blow][f32 fromX][f32 fromY]
        internal byte[] Write()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(Slot);
                w.Write(X);
                w.Write(Y);
                w.Write(Number);
                w.Write(Faces);
                w.Write(Blow);
                w.Write(FromX);
                w.Write(FromY);
                return ms.ToArray();
            }
        }

        internal static RoomPull Read(byte[] data, int slots)
        {
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                var pull = new RoomPull { Slot = r.ReadByte(), X = WireRead.Finite(r), Y = WireRead.Finite(r), Number = r.ReadByte(), Faces = r.ReadByte(), Blow = r.ReadUInt16(),
                    FromX = WireRead.Finite(r), FromY = WireRead.Finite(r) };
                if (pull.Slot >= slots || pull.Faces >= CopyFacing.Ways || System.Math.Abs(pull.X) >= FarthestPlace || System.Math.Abs(pull.Y) >= FarthestPlace
                    || System.Math.Abs(pull.FromX) >= FarthestPlace || System.Math.Abs(pull.FromY) >= FarthestPlace)
                    throw new InvalidDataException("not a place in a room");
                return EventWire.Whole(r, pull);
            }
        }
    }

    // ExitPortal 0x2E: the portal that was taken.
    internal struct PortalTaken
    {
        public float X, Y;

        // [f32 x][f32 y]
        internal byte[] Write()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(X);
                w.Write(Y);
                return ms.ToArray();
            }
        }

        internal static PortalTaken Read(byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data)))
                return EventWire.Whole(r, new PortalTaken { X = WireRead.Finite(r), Y = WireRead.Finite(r) });
        }
    }
}

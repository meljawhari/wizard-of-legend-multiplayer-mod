using System;
using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    internal enum PropEnd : byte
    {
        Broken,  // the game broke it: part of something else, a chest, a script
        Touched, // somebody ran into it
        Killed,  // hits used up its health
        Fell,    // pushed into a pit
        Moved,   // not broken: a barrel that blows have pushed lies there now
        Slides   // a broken barrel, on its way until it explodes (BarrelSlide.cs)
    }

    // One crate, pot, barrel, chest or other thing that can be broken.
    internal struct PropBroken
    {
        public PropEnd End;
        public ushort Type;       // PropBrokenWire.TypeOf its class name
        public float HomeX, HomeY; // where it stood when the floor was ready: with Type, what it is known by
        public float X, Y;        // where it broke, or lies now
        public byte Count;        // how many are broken there with this one: plants can stand at the same place twice
        public ushort Look;       // which of those: what it was made of and in which room (PropSync.LookOf)
        public byte OfLook;       // as Count, of those with that look. 0: nothing broke (Moved, Slides)
        public float PushX, PushY; // how the blow pushes it: a barrel slides on until it explodes. Slides: how fast it goes there
        public int Shot;           // the shot that ended on it (AttackDice.SeedOf), 0 = none. A guest's report: its own wizard's
        public float ShotX, ShotY; // where that ended; of one that was run into (Touched): where the one who did it stood. Slides: X is the time since it broke
        public bool AtWall;        // that shot ended at the wall inside of it, as a tree has one
        public ushort Blow;        // how the blow that broke it looked (HitLook.Bits), 0 = not at all
    }

    internal sealed class PropBrokenMessage
    {
        public bool NewFloor; // forget everything before this
        public bool Earlier;  // broken before this guest came: no effect, no sound
        public List<PropBroken> Props = new List<PropBroken>();
    }

    // PropBroken 0x38. Uses no Unity type.
    //   host to guests: what is broken, and where a barrel lies that was pushed. Guest to host: the one that its own wizard just broke.
    //   [u8 flags: 1 new floor, 2 earlier][u8 n]{[u8 end, +0x80 the shot ended at a wall][u16 type][f32 homeX,homeY][f32 x,y][f32 pushX,pushY][u8 count][u16 look][u8 of that look][i32 shot][f32 shotX,shotY][u16 blow]}*n
    internal static class PropBrokenWire
    {
        internal const int MaxProps = 22;  // fits a guest message, see MsgPolicy
        private const int HeadSize = 2, PropSize = 45;
        private const byte FlagNewFloor = 1, FlagEarlier = 2, WallBit = 0x80;

        internal static ushort TypeOf(string className)
        {
            uint hash = 2166136261; // FNV-1a
            foreach (char c in className) hash = unchecked((hash ^ c) * 16777619);
            return (ushort)(hash ^ (hash >> 16));
        }

        internal static byte[] Write(PropBrokenMessage message)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)((message.NewFloor ? FlagNewFloor : 0) | (message.Earlier ? FlagEarlier : 0)));
                w.Write((byte)message.Props.Count);
                foreach (var prop in message.Props)
                {
                    w.Write((byte)((byte)prop.End | (prop.AtWall ? WallBit : 0)));
                    w.Write(prop.Type);
                    w.Write(prop.HomeX);
                    w.Write(prop.HomeY);
                    w.Write(prop.X);
                    w.Write(prop.Y);
                    w.Write(prop.PushX);
                    w.Write(prop.PushY);
                    w.Write(prop.Count);
                    w.Write(prop.Look);
                    w.Write(prop.OfLook);
                    w.Write(prop.Shot);
                    w.Write(prop.ShotX);
                    w.Write(prop.ShotY);
                    w.Write(prop.Blow);
                }
                return ms.ToArray();
            }
        }

        // Throws on a message that is not valid as a whole.
        internal static PropBrokenMessage Read(byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                byte flags = r.ReadByte();
                int count = r.ReadByte();
                if (flags > (FlagNewFloor | FlagEarlier) || count > MaxProps || data.Length != HeadSize + count * PropSize)
                    throw new InvalidDataException($"broken props: flags {flags}, {count} in {data.Length} bytes");
                var message = new PropBrokenMessage
                {
                    NewFloor = (flags & FlagNewFloor) != 0, Earlier = (flags & FlagEarlier) != 0
                };
                for (int i = 0; i < count; i++)
                {
                    byte first = r.ReadByte(), end = (byte)(first & ~WallBit);
                    if (end > (byte)PropEnd.Slides) throw new InvalidDataException($"prop end {end}");
                    var prop = new PropBroken
                    {
                        End = (PropEnd)end, AtWall = first != end, Type = r.ReadUInt16(),
                        HomeX = WireRead.Finite(r), HomeY = WireRead.Finite(r),
                        X = WireRead.Finite(r), Y = WireRead.Finite(r),
                        PushX = WireRead.Finite(r), PushY = WireRead.Finite(r),
                        Count = r.ReadByte(), Look = r.ReadUInt16(), OfLook = r.ReadByte(),
                        Shot = r.ReadInt32(), ShotX = WireRead.Finite(r), ShotY = WireRead.Finite(r), Blow = r.ReadUInt16()
                    };
                    if (prop.AtWall && prop.Shot == 0) throw new InvalidDataException("at a wall, but no shot");
                    if (prop.Blow != 0) HitLook.Of(prop.Blow); // throws
                    if (prop.Count == 0) throw new InvalidDataException("a broken prop that does not count itself");
                    if (prop.OfLook > prop.Count) throw new InvalidDataException("more of one look than of all");
                    message.Props.Add(prop);
                }
                return message;
            }
        }

        // The strongest push that the game's tables give a blow is 75, and a cursed relic triples it.
        internal const float StrongestPush = 225f;

        // A guest may only report one prop, as broken by its own wizard, and the shot of that wizard which ended there. Whose it is the host checks (PropSync.IsOver).
        internal static PropBroken ReadReport(byte[] data)
        {
            var message = Read(data);
            if (message.NewFloor || message.Earlier || message.Props.Count != 1 || message.Props[0].Shot != 0 && message.Props[0].End != PropEnd.Killed
                || message.Props[0].End != PropEnd.Touched && message.Props[0].End != PropEnd.Killed)
                throw new InvalidDataException("not a report of one broken prop");
            var report = message.Props[0];
            double push = Math.Sqrt((double)report.PushX * report.PushX + (double)report.PushY * report.PushY);
            if (push > StrongestPush)
            {
                report.PushX = (float)(report.PushX / push * StrongestPush);
                report.PushY = (float)(report.PushY / push * StrongestPush);
            }
            return report;
        }
    }
}

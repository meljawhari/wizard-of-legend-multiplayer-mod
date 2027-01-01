using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    internal enum StruckKind : byte { Chest, Candle, Heavy, Leaves, Blow }

    internal struct Struck
    {
        public StruckKind Kind;
        public byte State; // chest: how many elements are solved, 0 = a wrong one. Candle: 1 = out. Heavy: 0. Leaves: see StruckWire.Leaves. Blow: see StruckWire.Blow
        public ushort Look; // Blow: HitLook.Bits, never 0. Else 0
        public float X, Y;
    }

    internal sealed class StruckMessage
    {
        public bool NewFloor; // forget everything before this
        public bool Earlier;  // it was so before this guest came: no effect, no sound
        public List<Struck> Things = new List<Struck>();
    }

    // StruckThings 0x56, host to guests: elemental chests and candles that a blow has changed, in the order of the blows, and where a critical
    // blow hit a prop that outlasts it (Heavy), and trees that a blow made drop some leaves (Leaves), and every other blow that a prop outlasts (Blow).
    // Uses no Unity type.
    //   [u8 flags: 1 new floor, 2 earlier][u8 n]{[u8 kind][u8 state][u16 look][f32 x,y]}*n
    internal static class StruckWire
    {
        internal const int MaxThings = 100;
        private const int HeadSize = 2, ThingSize = 12;
        private const byte FlagNewFloor = 1, FlagEarlier = 2;

        internal static byte[] Write(StruckMessage message)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)((message.NewFloor ? FlagNewFloor : 0) | (message.Earlier ? FlagEarlier : 0)));
                w.Write((byte)message.Things.Count);
                foreach (var thing in message.Things)
                {
                    w.Write((byte)thing.Kind);
                    w.Write(thing.State);
                    w.Write(thing.Look);
                    w.Write(thing.X);
                    w.Write(thing.Y);
                }
                return ms.ToArray();
            }
        }

        // Throws on a message that is not valid as a whole.
        internal static StruckMessage Read(byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                byte flags = r.ReadByte();
                int count = r.ReadByte();
                if (flags > (FlagNewFloor | FlagEarlier) || count > MaxThings || data.Length != HeadSize + count * ThingSize)
                    throw new InvalidDataException($"struck things: flags {flags}, {count} in {data.Length} bytes");
                var message = new StruckMessage { NewFloor = (flags & FlagNewFloor) != 0, Earlier = (flags & FlagEarlier) != 0 };
                for (int i = 0; i < count; i++)
                {
                    var thing = new Struck { Kind = (StruckKind)r.ReadByte(), State = r.ReadByte(), Look = r.ReadUInt16(), X = WireRead.Finite(r), Y = WireRead.Finite(r) };
                    if (thing.Kind > StruckKind.Blow || !CanBe(thing.Kind, thing.State) || (thing.Look != 0) != (thing.Kind == StruckKind.Blow))
                        throw new InvalidDataException($"struck thing {thing.Kind}, state {thing.State}");
                    if (thing.Look != 0) HitLook.Of(thing.Look); // throws at an element that the game does not have
                    message.Things.Add(thing);
                }
                return message;
            }
        }

        private static bool CanBe(StruckKind kind, byte state)
        {
            if (kind == StruckKind.Blow) return (state & OtherBits) == 0 && state >> SlotShift <= NetManager.MaxSlots;
            if (kind != StruckKind.Leaves) return state <= (kind == StruckKind.Chest ? ChestWire.MaxElements : kind == StruckKind.Candle ? 1 : 0);
            return (state & ColorBits) < Colors && state >> SlotShift <= NetManager.MaxSlots;
        }

        // The state of Leaves: bits 0-2 their color, bit 3 a small tree, from bit 4 on whose blow it was (slot + 1, 0 = no wizard's).
        private const int Colors = 5; // LeafEmitter.LeafColor
        private const byte ColorBits = 7, SmallBit = 8;
        private const int SlotShift = 4;

        internal static byte Leaves(int color, bool small, int slot) => (byte)(color | (small ? SmallBit : 0) | (slot + 1) << SlotShift);

        internal static void ReadLeaves(byte state, out int color, out bool small, out int slot)
        {
            color = state & ColorBits;
            small = (state & SmallBit) != 0;
            slot = (state >> SlotShift) - 1;
        }

        // The state of Blow: bit 0 the prop turns red for a moment, from bit 4 on whose it was, as with Leaves.
        private const byte FlashBit = 1, OtherBits = 14;

        internal static byte Blow(bool flashes, int slot) => (byte)((flashes ? FlashBit : 0) | (slot + 1) << SlotShift);

        internal static void ReadBlow(byte state, out bool flashes, out int slot)
        {
            flashes = (state & FlashBit) != 0;
            slot = (state >> SlotShift) - 1;
        }

        // What a guest's chest, which shows some elements as solved, does to show the host's number of them.
        // A wrong blow is shown even if nothing was solved.
        internal static int Steps(int shown, int told, out bool startsOver)
        {
            startsOver = told < shown || told == 0;
            return startsOver ? told : told - shown;
        }
    }
}

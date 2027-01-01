using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    // A group of traps that is switched as one: the game's HazardRoom.
    internal struct TrapGroup
    {
        public ushort Room;  // index in Level.GridRoomTupleList, the same on every instance
        public byte Index;   // which one inside that room
        // Where the round of its timed traps stood on the host just after it was switched on: two bits (a Hazard.ActivationState) for each
        // clock, in the order of TrapClock. 0: they wait for a round to begin.
        public ushort Rounds;

        internal const int Clocks = 5;

        internal int RoundOf(int clock) => Rounds >> 2 * clock & 3;

        internal void Begun(int clock, int state) => Rounds = (ushort)(Rounds | (state & 3) << 2 * clock);
    }

    // HazardRooms 0x3A, host to guests: all trap groups of the floor that are switched on.
    //   [u8 n]{[u16 room][u8 index][u16 rounds]}*n
    // Uses no Unity type.
    internal static class HazardRoomWire
    {
        internal const int MaxGroups = 64;
        private const int GroupSize = 5;

        internal static byte[] Write(List<TrapGroup> groups)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)groups.Count);
                foreach (var group in groups)
                {
                    w.Write(group.Room);
                    w.Write(group.Index);
                    w.Write(group.Rounds);
                }
                return ms.ToArray();
            }
        }

        internal static List<TrapGroup> Read(byte[] data)
        {
            if (data.Length == 0 || data[0] > MaxGroups || data.Length != 1 + data[0] * GroupSize)
                throw new InvalidDataException($"trap groups in {data.Length} bytes");
            var groups = new List<TrapGroup>();
            using (var r = new BinaryReader(new MemoryStream(data, 1, data.Length - 1)))
                for (int i = 0; i < data[0]; i++)
                    groups.Add(new TrapGroup { Room = r.ReadUInt16(), Index = r.ReadByte(), Rounds = RoundsOf(r.ReadUInt16()) });
            return groups;
        }

        private static ushort RoundsOf(ushort rounds)
        {
            var group = new TrapGroup { Rounds = rounds };
            for (int clock = 0; clock < TrapGroup.Clocks; clock++)
                if (group.RoundOf(clock) == 3) throw new InvalidDataException("trap state 3");
            if (rounds >> 2 * TrapGroup.Clocks != 0) throw new InvalidDataException($"trap rounds {rounds}");
            return rounds;
        }
    }
}

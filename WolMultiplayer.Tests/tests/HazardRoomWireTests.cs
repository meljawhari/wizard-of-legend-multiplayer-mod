// Network/HazardRoomWire.cs
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class HazardRoomWireTests
    {
        private static List<TrapGroup> Groups(int count) =>
            Enumerable.Range(0, count).Select(i => new TrapGroup { Room = (ushort)(300 + i), Index = (byte)i, Rounds = (ushort)(i % 3 << 2 * (i % TrapGroup.Clocks)) }).ToList();

        [Test]
        private static void RoundTrip()
        {
            foreach (int count in new[] { 0, 1, HazardRoomWire.MaxGroups })
                T.Check(HazardRoomWire.Read(HazardRoomWire.Write(Groups(count))).SequenceEqual(Groups(count)), $"{count} groups");
        }

        [Test]
        private static void SaysWhereEachClocksTrapsStood()
        {
            var group = new TrapGroup();
            for (int clock = 0; clock < TrapGroup.Clocks; clock++) T.Equal(0, group.RoundOf(clock), "they wait");
            group.Begun(3, 2);
            group.Begun(4, 1);
            group.Begun(3, 2); // a second trap of the same clock
            group = HazardRoomWire.Read(HazardRoomWire.Write(new List<TrapGroup> { group }))[0];
            for (int clock = 0; clock < TrapGroup.Clocks; clock++) T.Equal(clock == 3 ? 2 : clock == 4 ? 1 : 0, group.RoundOf(clock), "clock " + clock);
            foreach (int bad in new[] { 3, 3 << 8, 1 << 10, 1 << 15 })
                T.Throws<InvalidDataException>(() => HazardRoomWire.Read(HazardRoomWire.Write(new List<TrapGroup> { new TrapGroup { Rounds = (ushort)bad } })), "rounds " + bad);
        }

        [Test]
        private static void RefusesWhatIsNotAList()
        {
            byte[] good = HazardRoomWire.Write(Groups(2));
            for (int length = 0; length < good.Length; length++)
                T.Throws<InvalidDataException>(() => HazardRoomWire.Read(good.Take(length).ToArray()), "cut to " + length);
            T.Throws<InvalidDataException>(() => HazardRoomWire.Read(good.Concat(new byte[1]).ToArray()), "extra byte");
            T.Throws<InvalidDataException>(() => HazardRoomWire.Read(HazardRoomWire.Write(Groups(HazardRoomWire.MaxGroups + 1))), "one more");
        }
    }
}

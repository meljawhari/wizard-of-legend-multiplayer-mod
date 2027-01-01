// Network/ChestWire.cs (W2-C): which kind of chest stands where.
using System;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ChestWireTests
    {
        private static ChestInfo Elemental() => new ChestInfo
        {
            Kind = ChestKind.Elemental, Dropped = true, X = -12.5f, Y = 300.25f,
            LootTable = "TreasureChest", Elements = new byte[] { 4, 0, 3 }
        };

        [Test]
        private static void RoundTrip()
        {
            var chests = new[]
            {
                new ChestInfo { X = 1f, Y = 2f },
                new ChestInfo { Kind = ChestKind.Party },
                new ChestInfo { Kind = ChestKind.Mimic, OwnMimic = true, X = float.MaxValue },
                Elemental()
            };
            foreach (var chest in chests)
            {
                var back = ChestWire.Read(ChestWire.Write(chest));
                T.Check(back != null && back.Kind == chest.Kind && back.Dropped == chest.Dropped &&
                        back.OwnMimic == chest.OwnMimic && back.X == chest.X && back.Y == chest.Y &&
                        back.LootTable == chest.LootTable && back.Elements.SequenceEqual(chest.Elements),
                        chest.Kind + " changed on the way");
            }
            T.Check(ChestWire.Read(ChestWire.NewFloorMessage()) == null, "new floor");
        }

        [Test]
        private static void LayoutIsFixed()
        {
            byte[] expected = { 2, 1, 0, 0, 0x48, 0xC1, 0, 0x20, 0x96, 0x43, 13 };
            byte[] name = System.Text.Encoding.ASCII.GetBytes("TreasureChest");
            T.Check(ChestWire.Write(Elemental()).SequenceEqual(expected.Concat(name).Concat(new byte[] { 3, 4, 0, 3 })),
                    "bytes differ from the documented format");
        }

        [Test]
        private static void InvalidContentIsRefused()
        {
            void Refused(Action<ChestInfo> spoil, string what)
            {
                var chest = Elemental();
                spoil(chest);
                byte[] data = ChestWire.Write(chest);
                T.Throws<InvalidDataException>(() => ChestWire.Read(data), what);
            }
            Refused(c => c.Kind = (ChestKind)4, "unknown kind");
            Refused(c => c.X = float.NaN, "NaN");
            Refused(c => c.Y = float.NegativeInfinity, "infinity");
            Refused(c => c.LootTable = new string('x', 65), "long loot table");
            Refused(c => c.LootTable = new string('x', 5000), "long message");
            Refused(c => c.Elements = new byte[0], "elemental without elements");
            Refused(c => c.Elements = new byte[6], "six elements");
            Refused(c => c.Elements = new byte[] { 5 }, "neutral element");
            Refused(c => c.Kind = ChestKind.Plain, "plain with elements");
            Refused(c => c.OwnMimic = true, "own mimic flag on an elemental chest");
            T.Throws<InvalidDataException>(() => ChestWire.Read(ChestWire.Write(Elemental()).Concat(new byte[1]).ToArray()), "extra byte");
        }

        [Test]
        private static void HostileInput()
        {
            var hostile = new Hostile();
            byte[] good = ChestWire.Write(Elemental());
            for (int length = 0; length < good.Length; length++)
            {
                byte[] cut = good.Take(length).ToArray();
                hostile.Run(() => ChestWire.Read(cut), $"cut to {length}");
            }
            foreach (var (data, what) in Hostile.Random(11, 20000, 300))
                hostile.Run(() => ChestWire.Read(data), what);
            T.Check(!hostile.Any, hostile.ToString());
        }
    }
}

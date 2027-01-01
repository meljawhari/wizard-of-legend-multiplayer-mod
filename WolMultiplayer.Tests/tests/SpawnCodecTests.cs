// SpawnData codec (BinaryWriter layout; see Network/SpawnCodec.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SpawnCodecTests
    {
#if MERGED_W1E
        private const bool Fixed = true;
#else
        private const bool Fixed = false;
#endif

        private static ParentRef Parent(byte kind, int index, string path) =>
            new ParentRef { Kind = kind, Index = index, ChildPath = path };

        private static SurvivalRoomRecord Room(int factories)
        {
            var room = new SurvivalRoomRecord
            {
                Parent = Parent(0, 2, "s"), X = 1, Y = 2, Order = 3, BoxSizeX = 4, BoxSizeY = 5,
                SpawnTreasureChest = true, TreasureChestLootID = "loot",
            };
            for (int i = 0; i < factories; i++)
                room.Factories.Add(new FactoryRecord
                {
                    EnemyPrefabKey = "Golem", X = 1, Y = -1, SpawnTimer = 2, SpawnAreaX = 3, SpawnAreaY = 4,
                    SpawnInterval = 5, MaxSpawnCycles = 3, EnemiesPerCycle = 2,
                });
            return room;
        }

        private static SpawnData Data(int enemies, int props, int rooms, int factories)
        {
            var d = new SpawnData { TotalEnemyCount = enemies };
            for (int i = 0; i < enemies; i++)
                d.Enemies.Add(new EnemyRecord { PrefabKey = "Blob", X = 1.5f, Y = -2f, Parent = Parent(1, i, "a/b") });
            for (int i = 0; i < props; i++)
                d.Props.Add(new PropRecord { PrefabPath = "Barrel.prefab", Setting = 2, X = 3, Y = 4, Parent = Parent(3, -1, "") });
            for (int i = 0; i < rooms; i++) d.SurvivalRooms.Add(Room(factories));
            return d;
        }

        // Re-encoding the decoded data must give the same bytes; the list sizes are checked on their own.
        private static void RoundTrip(SpawnData a, string what)
        {
            var bytes = a.Serialize();
            var b = SpawnData.Deserialize(bytes);
            T.Equal(a.TotalEnemyCount, b.TotalEnemyCount, what + " total");
            T.Equal(a.Enemies.Count, b.Enemies.Count, what + " enemies");
            T.Equal(a.Props.Count, b.Props.Count, what + " props");
            T.Equal(a.SurvivalRooms.Count, b.SurvivalRooms.Count, what + " rooms");
            T.Equal(a.SurvivalRooms.Sum(r => r.Factories.Count), b.SurvivalRooms.Sum(r => r.Factories.Count), what + " factories");
            T.Check(bytes.SequenceEqual(b.Serialize()), what + " bytes differ after a round trip");
        }

        [Test]
        private static void RoundTrips()
        {
            RoundTrip(new SpawnData(), "empty");
            RoundTrip(Data(1, 1, 1, 1), "typical");
            RoundTrip(Data(10000, 10000, 512, 2), "max counts");
        }

        // The object itself and what was set on it, not only the numbers of bytes.
        [Test]
        private static void PropKeepsItsKind()
        {
            var p = SpawnData.Deserialize(Data(0, 1, 0, 0).Serialize()).Props[0];
            T.Equal("Barrel.prefab", p.PrefabPath, "path");
            T.Equal((byte)2, p.Setting, "setting");
            T.Equal(4f, p.Y, "position");
        }

        // Layout of an empty SpawnData: [i32 total][i32 enemies][i32 props][i32 rooms].
        [Test]
        private static void CountOutOfRangeThrows()
        {
            var empty = new SpawnData().Serialize();
            foreach (var (offset, cap, name) in new[] { (4, 10000, "enemy"), (8, 10000, "prop"), (12, 512, "room") })
                foreach (int count in new[] { -1, int.MinValue, cap + 1, int.MaxValue })
                    T.Throws<InvalidDataException>(() => SpawnData.Deserialize(Hostile.With(empty, offset, count)), $"{name} count {count}");
        }

        [Test]
        private static void FactoryCountOutOfRange()
        {
            var valid = Data(0, 0, 1, 0).Serialize(); // the factory count is the last field
            var accepted = new List<int>();
            foreach (int count in new[] { -1, int.MinValue })
            {
                try { SpawnData.Deserialize(Hostile.With(valid, valid.Length - 4, count)); accepted.Add(count); }
                catch (InvalidDataException) { }
            }
            T.Pending(accepted.Count > 0, Fixed, "SpawnData accepts a negative factory count: " + string.Join(", ", accepted));

            var bad = new Hostile();
            foreach (int count in new[] { 1, 100000, int.MaxValue })
                bad.Run(() => SpawnData.Deserialize(Hostile.With(valid, valid.Length - 4, count)), "factory count " + count);
            T.Check(!bad.Any, "factory count without data: " + bad);
        }

        [Test]
        private static void TruncationAtEveryOffsetThrows()
        {
            var valid = Data(2, 2, 2, 2).Serialize();
            for (int len = 0; len < valid.Length; len++)
            {
                var cut = Hostile.Cut(valid, len);
                T.Throws<EndOfStreamException>(() => SpawnData.Deserialize(cut), $"cut to {len}/{valid.Length} bytes");
            }
        }

        [Test]
        private static void BadInputThrowsOnlyDecodeErrors()
        {
            var valid = Data(2, 2, 2, 2).Serialize();
            var bad = new Hostile();

            // Hostile string lengths where the first prefab name starts (offset 8).
            var negative = valid.Take(8).Concat(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x0F }).ToArray();
            var endless = valid.Take(8).Concat(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF }).ToArray();
            var huge = valid.Take(8).Concat(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x07, 1 }).ToArray();
            bad.Run(() => SpawnData.Deserialize(negative), "string length -1");
            bad.Run(() => SpawnData.Deserialize(endless), "string length never ends");
            bad.Run(() => SpawnData.Deserialize(huge), "string length int.MaxValue");

            foreach (var (data, what) in Hostile.Random(201, 3000, 200).Concat(Hostile.Mutated(202, 5000, valid)))
                bad.Run(() => SpawnData.Deserialize(data), what);

            T.Pending(bad.Any, Fixed, "SpawnData.Deserialize throws other than InvalidData/EndOfStream: " + bad);
        }

        [Test]
        private static void NonFinitePositions()
        {
            var accepted = new List<string>();
            void Try(string what, Action<SpawnData, float> set)
            {
                foreach (float v in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                {
                    var d = Data(1, 1, 1, 1);
                    set(d, v);
                    try { SpawnData.Deserialize(d.Serialize()); if (!accepted.Contains(what)) accepted.Add(what); }
                    catch (InvalidDataException) { }
                }
            }
            Try("enemy", (d, v) => { var e = d.Enemies[0]; e.X = v; d.Enemies[0] = e; });
            Try("prop", (d, v) => { var p = d.Props[0]; p.Y = v; d.Props[0] = p; });
            Try("survival room", (d, v) => d.SurvivalRooms[0].X = v);
            Try("factory", (d, v) => { var f = d.SurvivalRooms[0].Factories[0]; f.Y = v; d.SurvivalRooms[0].Factories[0] = f; });
            T.Pending(accepted.Count > 0, Fixed, "SpawnData passes NaN/infinite positions through: " + string.Join(", ", accepted));
        }
    }
}

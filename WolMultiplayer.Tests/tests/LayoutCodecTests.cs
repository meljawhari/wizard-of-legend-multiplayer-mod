// LayoutData: [i32 count]{[u8 isRoom][i32 row][i32 col][i32 direction][u16 nameLen][utf8 name]}.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LayoutCodecTests
    {
        private const int Cap = 50000;
#if MERGED_W1E
        private const bool Fixed = true;
#else
        private const bool Fixed = false;
#endif

        private static List<LayoutRecord> Typical() => new List<LayoutRecord>
        {
            new LayoutRecord { Name = "Room\u00e9", RowOffset = -3, ColOffset = 7, Direction = 2, IsRoom = true },
            new LayoutRecord { Name = "", RowOffset = int.MinValue, ColOffset = int.MaxValue, Direction = 0, IsRoom = false },
        };

        private static void RoundTrip(List<LayoutRecord> a, string what)
        {
            var b = LayoutSerializer.Deserialize(LayoutSerializer.Serialize(a));
            T.Check(a.SequenceEqual(b), what + " round trip differs");
        }

        [Test]
        private static void RoundTrips()
        {
            RoundTrip(new List<LayoutRecord>(), "empty");
            RoundTrip(Typical(), "typical");
            RoundTrip(Enumerable.Range(0, Cap).Select(i => new LayoutRecord { Name = "Room" + i, RowOffset = i }).ToList(), "max count");
            RoundTrip(new List<LayoutRecord> { new LayoutRecord { Name = new string('n', ushort.MaxValue) } }, "longest name");
        }

        [Test]
        private static void CountOutOfRangeThrows()
        {
            var valid = LayoutSerializer.Serialize(Typical());
            foreach (int count in new[] { -1, int.MinValue, Cap + 1, int.MaxValue })
                T.Throws<InvalidDataException>(() => LayoutSerializer.Deserialize(Hostile.With(valid, 0, count)), "count " + count);
        }

        // MapDirections: 0 or exactly one of 1, 2, 4, 8.
        [Test]
        private static void Directions()
        {
            var accepted = new List<int>();
            foreach (int direction in new[] { 0, 1, 2, 4, 8, -1, 3, 16, int.MaxValue })
            {
                bool legal = direction == 0 || direction == 1 || direction == 2 || direction == 4 || direction == 8;
                var bytes = LayoutSerializer.Serialize(new List<LayoutRecord> { new LayoutRecord { Name = "a", Direction = direction } });
                try
                {
                    LayoutSerializer.Deserialize(bytes);
                    if (!legal) accepted.Add(direction);
                }
                catch (InvalidDataException) { T.Check(!legal, $"direction {direction} refused"); }
            }
            T.Pending(accepted.Count > 0, Fixed, "LayoutData accepts directions that do not exist: " + string.Join(", ", accepted));
        }

        [Test]
        private static void BadInputThrowsOnlyDecodeErrors()
        {
            var valid = LayoutSerializer.Serialize(Typical());
            var bad = new Hostile();

            // Truncation at every offset must throw something, merged or not.
            for (int len = 0; len < valid.Length; len++)
            {
                var cut = Hostile.Cut(valid, len);
                bool threw = false;
                bad.Run(() =>
                {
                    try { LayoutSerializer.Deserialize(cut); }
                    catch { threw = true; throw; }
                }, $"cut to {len}/{valid.Length}");
                T.Check(threw, $"cut to {len}/{valid.Length} bytes was accepted");
            }

            // More records announced than sent; a name length past the end.
            foreach (int count in new[] { 3, Cap })
                bad.Run(() => LayoutSerializer.Deserialize(Hostile.With(valid, 0, count)), "count " + count);
            var longName = (byte[])valid.Clone();
            longName[17] = longName[18] = 0xFF; // nameLen of record 0
            bad.Run(() => LayoutSerializer.Deserialize(longName), "nameLen 65535");

            foreach (var (data, what) in Hostile.Random(101, 3000, 200).Concat(Hostile.Mutated(102, 3000, valid)))
                bad.Run(() => LayoutSerializer.Deserialize(data), what);

            T.Pending(bad.Any, Fixed, "LayoutSerializer.Deserialize throws other than InvalidData/EndOfStream: " + bad);
        }
    }
}

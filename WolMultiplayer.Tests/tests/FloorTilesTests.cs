// TerrainData: the finished floor (Network/FloorTilesWire.cs has the layout).
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class FloorTilesTests
    {
        private static TileLook Look(byte terrain, params LayerLook[] layers)
        {
            var look = new TileLook { Terrain = terrain, Overlay = 13, Path = 19, PitOverride = -1, Obstacle = true, PathTileSet = "dirt" };
            look.Layers.AddRange(layers);
            return look;
        }

        private static LayerLook Layer(byte layer, int picture, byte flags) =>
            new LayerLook { Layer = layer, TileSet = "AirTileSet", Picture = picture, Flags = flags };

        private static List<TileLook> Tiles(int count)
        {
            var kinds = new[]
            {
                new TileLook(), new TileLook { Terrain = 2 }, Look(3, Layer(5, 812, 7), Layer(13, -1, 0)), Look(3, Layer(5, 812, 6)), Look(5),
                Look(2, new LayerLook { Layer = 0, TileSet = "", Flags = 1 }), // only mirrored, in the floor's own tile set
            };
            var random = new System.Random(3);
            var tiles = new List<TileLook>();
            while (tiles.Count < count)
            {
                var kind = kinds[random.Next(kinds.Length)];
                for (int n = random.Next(1, 400); n > 0 && tiles.Count < count; n--) tiles.Add(kind);
            }
            return tiles;
        }

        private static byte[] Write(int rows, int cols, IEnumerable<TileLook> tiles)
        {
            var floor = new FloorTiles(rows, cols);
            var reused = new TileLook(); // as the game side does it
            foreach (var tile in tiles)
            {
                reused.Clear();
                reused.Terrain = tile.Terrain;
                reused.Overlay = tile.Overlay;
                reused.Path = tile.Path;
                reused.PitOverride = tile.PitOverride;
                reused.Obstacle = tile.Obstacle;
                reused.PathTileSet = tile.PathTileSet;
                reused.Layers.AddRange(tile.Layers);
                floor.Add(reused);
            }
            return floor.Write();
        }

        [Test]
        private static void EveryTileArrivesAsItWas()
        {
            var tiles = Tiles(300 * 200);
            var floor = FloorTiles.Read(Write(300, 200, tiles));
            T.Equal(300, floor.Rows, "rows");
            T.Equal(200, floor.Cols, "columns");
            T.Check(tiles.SequenceEqual(floor.Runs.SelectMany(run => Enumerable.Repeat(floor.Looks[run.Look], run.Count))), "the tiles differ");
            T.Equal(6, floor.Looks.Count, "different tiles");
        }

        [Test]
        private static void EveryDifferenceCounts()
        {
            var one = Look(3, Layer(5, 812, 1));
            var others = new[]
            {
                Look(4, Layer(5, 812, 1)), Look(3), Look(3, Layer(6, 812, 1)), Look(3, Layer(5, 813, 1)), Look(3, Layer(5, 812, 2)),
                Look(3, new LayerLook { Layer = 5, TileSet = "IceTileSet", Picture = 812, Flags = 1 }),
            };
            foreach (var other in others) T.Check(!one.Equals(other), "taken for the same");
            var changes = new System.Action<TileLook>[]
            {
                l => l.Overlay = 0, l => l.Path = 0, l => l.PitOverride = 0, l => l.Obstacle = false, l => l.PathTileSet = "",
            };
            foreach (var change in changes)
            {
                var copy = one.Copy();
                T.Check(one.Equals(copy), "a copy differs");
                change(copy);
                T.Check(!one.Equals(copy), "taken for the same");
            }
        }

        [Test]
        private static void BadFloorsAreRefused()
        {
            byte[] valid = Write(30, 20, Tiles(600));
            foreach (int size in new[] { 0, -1, int.MaxValue })
                T.Throws<InvalidDataException>(() => FloorTiles.Read(Hostile.With(valid, 0, size)), "rows " + size);
            T.Throws<InvalidDataException>(() => FloorTiles.Read(Hostile.With(valid, 0, 29)), "more tiles than the floor has");
            T.Throws<EndOfStreamException>(() => FloorTiles.Read(Hostile.With(valid, 0, 31)), "fewer tiles than the floor has");
            T.Throws<InvalidDataException>(() => FloorTiles.Read(valid.Concat(new byte[] { 0 }).ToArray()), "a byte too many");

            var hostile = new Hostile();
            foreach (var (data, what) in Hostile.Random(11, 3000, 200).Concat(Hostile.Mutated(12, 5000, valid)))
                hostile.Run(() => FloorTiles.Read(data), what);
            for (int i = 0; i < valid.Length; i++)
            {
                byte[] cut = Hostile.Cut(valid, i);
                hostile.Run(() => FloorTiles.Read(cut), "cut at " + i);
            }
            T.Check(!hostile.Any, hostile.ToString());
        }
    }
}

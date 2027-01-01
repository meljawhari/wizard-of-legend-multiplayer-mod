using System;
using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    // One picture on a tile.
    internal struct LayerLook
    {
        internal const byte FlipX = 1, FlipY = 2, HasDoodad = 4;

        public byte Layer;      // index in the game's list of layers
        public string TileSet;
        public int Picture;     // number in the tile set
        public byte Flags;

        internal bool Same(LayerLook other) =>
            Layer == other.Layer && Picture == other.Picture && Flags == other.Flags && TileSet == other.TileSet;
    }

    // Everything the game builds a tile's walls and pictures from.
    internal sealed class TileLook : IEquatable<TileLook>
    {
        public byte Terrain;    // 0: there is no tile, otherwise the terrain type + 1; then the rest is unused
        public byte Overlay;
        public sbyte Path, PitOverride;
        public bool Obstacle;
        public string PathTileSet = "";
        public readonly List<LayerLook> Layers = new List<LayerLook>();

        internal void Clear()
        {
            Terrain = Overlay = 0;
            Path = PitOverride = 0;
            Obstacle = false;
            PathTileSet = "";
            Layers.Clear();
        }

        internal TileLook Copy()
        {
            var copy = new TileLook
            {
                Terrain = Terrain, Overlay = Overlay, Path = Path, PitOverride = PitOverride,
                Obstacle = Obstacle, PathTileSet = PathTileSet
            };
            copy.Layers.AddRange(Layers);
            return copy;
        }

        public bool Equals(TileLook other)
        {
            if (Terrain != other.Terrain || Overlay != other.Overlay || Path != other.Path || PitOverride != other.PitOverride
                || Obstacle != other.Obstacle || PathTileSet != other.PathTileSet || Layers.Count != other.Layers.Count) return false;
            for (int i = 0; i < Layers.Count; i++)
                if (!Layers[i].Same(other.Layers[i])) return false;
            return true;
        }

        public override bool Equals(object? obj) => obj is TileLook other && Equals(other);

        public override int GetHashCode()
        {
            int hash = Terrain + Overlay * 8 + Path * 128 + PitOverride * 4096 + (Obstacle ? 1 << 20 : 0);
            foreach (var layer in Layers)
                hash = unchecked(((hash * 31 + layer.Layer) * 31 + layer.Picture) * 31 + layer.Flags);
            return hash;
        }
    }

    // TerrainData 0x07, the finished floor. Uses no Unity type. Numbers marked v take 1 to 5 bytes.
    //   [i32 rows][i32 cols]
    //   [v names]{string <= 64 bytes}            tile sets and paths
    //   [v looks]{look}                          every different tile once
    //     look: [u8 terrain], and unless that is 0: [u8 overlay][i8 path][i8 pit override][u8 obstacle]
    //           [v name of the path][u8 layers]{[u8 layer][v name][i32 picture][u8 flags]}
    //   {[v look][v count]}                      the tiles row by row, until all are there
    internal sealed class FloorTiles
    {
        internal const int Layers = 14, MaxTerrain = 5, MaxOverlay = 13;
        private const int MaxTiles = 4000000, MaxName = 64;

        internal struct Run { public int Look, Count; }

        internal readonly int Rows, Cols;
        internal readonly List<TileLook> Looks = new List<TileLook>();
        internal readonly List<Run> Runs = new List<Run>();
        private readonly Dictionary<TileLook, int> _numbers = new Dictionary<TileLook, int>();

        internal FloorTiles(int rows, int cols)
        {
            Rows = rows;
            Cols = cols;
        }

        // The next tile, row by row. The caller may change and reuse the look.
        internal void Add(TileLook look)
        {
            int last = Runs.Count - 1;
            if (last >= 0 && Looks[Runs[last].Look].Equals(look))
            {
                Runs[last] = new Run { Look = Runs[last].Look, Count = Runs[last].Count + 1 };
                return;
            }
            if (!_numbers.TryGetValue(look, out int number))
            {
                var copy = look.Copy();
                _numbers[copy] = number = Looks.Count;
                Looks.Add(copy);
            }
            Runs.Add(new Run { Look = number, Count = 1 });
        }

        internal byte[] Write()
        {
            var names = new List<string>();
            int NameOf(string name)
            {
                int at = names.IndexOf(name);
                if (at < 0) { at = names.Count; names.Add(name); }
                return at;
            }
            using (var body = new MemoryStream())
            using (var ms = new MemoryStream())
            {
                var w = new BinaryWriter(body);
                WriteNumber(w, Looks.Count);
                foreach (var look in Looks)
                {
                    w.Write(look.Terrain);
                    if (look.Terrain == 0) continue;
                    w.Write(look.Overlay);
                    w.Write(look.Path);
                    w.Write(look.PitOverride);
                    w.Write(look.Obstacle);
                    WriteNumber(w, NameOf(look.PathTileSet));
                    w.Write((byte)look.Layers.Count);
                    foreach (var layer in look.Layers)
                    {
                        w.Write(layer.Layer);
                        WriteNumber(w, NameOf(layer.TileSet));
                        w.Write(layer.Picture);
                        w.Write(layer.Flags);
                    }
                }
                foreach (var run in Runs)
                {
                    WriteNumber(w, run.Look);
                    WriteNumber(w, run.Count);
                }
                w.Flush();

                var head = new BinaryWriter(ms);
                head.Write(Rows);
                head.Write(Cols);
                WriteNumber(head, names.Count);
                foreach (string name in names) head.Write(name);
                head.Flush();
                body.WriteTo(ms);
                return ms.ToArray();
            }
        }

        internal static FloorTiles Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                int rows = r.ReadInt32(), cols = r.ReadInt32();
                if (rows <= 0 || cols <= 0 || (long)rows * cols > MaxTiles)
                    throw new InvalidDataException($"floor of {rows} x {cols} tiles");
                var floor = new FloorTiles(rows, cols);

                int count = ReadNumber(r);
                var names = new List<string>();
                for (int i = 0; i < count; i++) names.Add(WireRead.Name(r, MaxName));
                string Name()
                {
                    int at = ReadNumber(r);
                    return at < names.Count ? names[at] : throw new InvalidDataException("name out of range: " + at);
                }

                count = ReadNumber(r);
                for (int i = 0; i < count; i++)
                {
                    var look = new TileLook { Terrain = UpTo(r, MaxTerrain) };
                    floor.Looks.Add(look);
                    if (look.Terrain == 0) continue;
                    look.Overlay = UpTo(r, MaxOverlay);
                    look.Path = r.ReadSByte();
                    look.PitOverride = r.ReadSByte();
                    look.Obstacle = UpTo(r, 1) == 1;
                    look.PathTileSet = Name();
                    for (int layers = UpTo(r, Layers); layers > 0; layers--)
                        look.Layers.Add(new LayerLook
                        {
                            Layer = UpTo(r, Layers - 1),
                            TileSet = Name(),
                            Picture = r.ReadInt32(),
                            Flags = UpTo(r, LayerLook.FlipX | LayerLook.FlipY | LayerLook.HasDoodad)
                        });
                }

                for (int left = rows * cols; left > 0;)
                {
                    var run = new Run { Look = ReadNumber(r), Count = ReadNumber(r) };
                    if (run.Look >= floor.Looks.Count || run.Count == 0 || run.Count > left)
                        throw new InvalidDataException($"{run.Count} tiles of look {run.Look}, {left} left");
                    floor.Runs.Add(run);
                    left -= run.Count;
                }
                if (ms.Position != ms.Length) throw new InvalidDataException("bytes after the last tile");
                return floor;
            }
        }

        private static byte UpTo(BinaryReader r, int max)
        {
            byte value = r.ReadByte();
            return value <= max ? value : throw new InvalidDataException($"{value}, at most {max} allowed");
        }

        private static void WriteNumber(BinaryWriter w, int value)
        {
            for (; value > 127; value >>= 7) w.Write((byte)(value | 128));
            w.Write((byte)value);
        }

        private static int ReadNumber(BinaryReader r)
        {
            long value = 0;
            for (int shift = 0; shift < 35; shift += 7)
            {
                byte part = r.ReadByte();
                value |= (long)(part & 127) << shift;
                if (part < 128)
                    return value <= int.MaxValue ? (int)value : throw new InvalidDataException("number too large");
            }
            throw new InvalidDataException("number too long");
        }
    }
}

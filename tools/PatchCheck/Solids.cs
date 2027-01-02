using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace WolMultiplayer.PatchCheck
{
    // While a guest's wizard goes where the host's is (stunned, held, shoved, led back), whatever is solid here and moves pushes it off again after every news: it shakes. Three times that was found
    // one by one, beside a living enemy, a dead one and a thrown block. BodyOverlaps lets it pass through everything with a body that moves, without a list; coverage/solids.tsv
    // says for each such thing of the game whether that rule, lines of its own or nothing applies, and why. Read from the game's prefabs, so a new thing is found as well.
    // Not found: what stands in a scene file and is no prefab, what the game puts together in its code, and what has no body that moves (that is the level, solid on every screen at the same place).
    internal static class Solids
    {
        private const string List = "coverage/solids.tsv"; // thing, answer, why
        private static readonly string[] Answers = { "passes", "own", "solid" };
        private const int GameObjects = 1, Transform = 4, Body = 50, FeetOfEnemies = 24;
        private static readonly int[] Colliders = { 58, 60, 61, 68, 70 }; // circle, polygon, box, edge, capsule
        // The layers on which nothing meets the feet of a wizard (19): the game's table of layers (Physics2DSettings).
        private static readonly HashSet<int> NeverMet = new HashSet<int> { 15, 16, 17, 18, 19, 20, 21, 22, 25, 26, 28, 30 };

        internal static List<string> Faults(string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            string bundle = Path.Combine(managed, "../StreamingAssets/core");
            if (!File.Exists(bundle)) return new List<string> { List + ": the game's prefabs are not there: " + bundle };
            return Compare(Found(bundle), File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList());
        }

        internal static List<string> Compare(ICollection<string> found, List<string[]> rows)
        {
            var faults = new List<string>();
            if (found.Count == 0) faults.Add(List + ": no solid thing was found in the game's prefabs");
            faults.AddRange(found.Where(one => rows.All(row => row[0] != one)).Select(one => $"{List}: {one} is solid and moves: does a wizard that goes with the host's pass through it?"));
            foreach (var row in rows)
                if (row.Length != 3 || !Answers.Contains(row[1]) || row[2].Trim().Length < 10) faults.Add($"{List}: {row[0]} needs one of {string.Join(", ", Answers)}, and why");
                else if (!found.Contains(row[0])) faults.Add($"{List}: {row[0]} is there no more");
            return faults;
        }

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var row = new[] { "Block", "passes", "the rule of BodyOverlaps" };
            if (Compare(new[] { "Block" }, new List<string[]> { row }).Count != 0) return "that a solid thing with its row is right";
            if (Compare(new[] { "Block", "Rock" }, new List<string[]> { row }).Count != 1) return "a solid thing without a row";
            if (Compare(new string[0], new List<string[]> { row }).Count != 2) return "prefabs that could not be read";
            return Compare(new[] { "Block", "Rock" }, new List<string[]> { row, new[] { "Rock", "solid", "" } }).Count == 1 ? null : "a row without a reason";
        }

        private struct Part { public int Kind; public long At; }

        // The name of whatever carries the body, for each that has a solid collider. Enemies' feet are left out: BodyOverlaps goes through all enemies.
        internal static List<string> Found(string bundle)
        {
            using (var file = new BinaryReader(new FileStream(bundle, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 12)))
            {
                var parts = Parts(file);
                var objects = new Dictionary<long, KeyValuePair<int, long[]>>(); // layer, its components
                var names = new Dictionary<long, string>();
                var above = new Dictionary<long, long>();    // transform to the one over it
                var objectOf = new Dictionary<long, long>(); // transform to its object
                foreach (var part in parts.OrderBy(part => part.Value.At))
                    if (part.Value.Kind == GameObjects)
                    {
                        file.BaseStream.Position = part.Value.At;
                        var with = new long[file.ReadInt32()];
                        for (int i = 0; i < with.Length; i++) with[i] = Pointer(file);
                        int layer = file.ReadInt32();
                        names[part.Key] = Encoding.UTF8.GetString(file.ReadBytes(file.ReadInt32()));
                        objects[part.Key] = new KeyValuePair<int, long[]>(layer, with);
                    }
                    else if (part.Value.Kind == Transform)
                    {
                        file.BaseStream.Position = part.Value.At;
                        objectOf[part.Key] = Pointer(file);
                        file.BaseStream.Position += 40; // turn, place, size
                        int below = file.ReadInt32();
                        for (int i = 0; i < below; i++) above[Pointer(file)] = part.Key;
                    }
                var found = new HashSet<string>();
                foreach (var transform in objectOf)
                {
                    if (!objects.TryGetValue(transform.Value, out var one) || NeverMet.Contains(one.Key)
                        || one.Key == FeetOfEnemies && names[transform.Value].StartsWith("EnemyFloorContact", StringComparison.Ordinal)) continue;
                    if (!one.Value.Any(id => parts.TryGetValue(id, out var part) && Colliders.Contains(part.Kind) && IsSolid(file, part.At))) continue;
                    for (long at = transform.Key; ; at = above[at])
                    {
                        long carrier = objectOf[at];
                        var body = objects.TryGetValue(carrier, out var it) ? it.Value.Where(id => parts.TryGetValue(id, out var part) && part.Kind == Body).ToArray() : new long[0];
                        if (body.Length > 0)
                        {
                            file.BaseStream.Position = parts[body[0]].At + 12;
                            if (file.ReadInt32() != 2) found.Add(Regex.Replace(names[carrier], @" \(\d+\)$", "")); // 2 = static
                            break;
                        }
                        if (!above.ContainsKey(at)) break;
                    }
                }
                return found.OrderBy(name => name, StringComparer.Ordinal).ToList();
            }
        }

        private static bool IsSolid(BinaryReader file, long at)
        {
            file.BaseStream.Position = at + 32; // after its object, whether it is on, its density and its material
            return file.ReadByte() == 0;
        }

        private static long Pointer(BinaryReader file)
        {
            file.ReadInt32(); // which file
            return file.ReadInt64();
        }

        // Unity 5.6: a bundle whose blocks are not packed (its table of contents may be), with one file in it.
        private static Dictionary<long, Part> Parts(BinaryReader file)
        {
            if (Text(file) != "UnityFS") throw new InvalidDataException("no bundle of Unity");
            file.ReadInt32();
            Text(file);
            Text(file);
            Big(file, 8);
            int packed = (int)Big(file, 4);
            int size = (int)Big(file, 4);
            long flags = Big(file, 4), start = file.BaseStream.Position;
            if ((flags & 0x80) != 0) file.BaseStream.Position = file.BaseStream.Length - packed;
            else start += packed;
            byte[] contents = file.ReadBytes(packed);
            if ((flags & 0x3f) != 0) contents = Unpack(contents, size);
            var list = new BinaryReader(new MemoryStream(contents));
            list.BaseStream.Position = 16;
            for (long blocks = Big(list, 4); blocks > 0; blocks--)
            {
                Big(list, 8);
                if ((Big(list, 2) & 0x3f) != 0) throw new InvalidDataException("the game's prefabs are packed now");
            }
            Big(list, 4);
            start += Big(list, 8);

            file.BaseStream.Position = start + 12;
            long data = start + Big(file, 4);
            if (file.ReadByte() != 0) throw new InvalidDataException("the game's prefabs are written the other way round now");
            file.BaseStream.Position += 3;
            Text(file);
            file.ReadInt32();
            bool withTrees = file.ReadByte() != 0;
            var kinds = new int[file.ReadInt32()];
            for (int i = 0; i < kinds.Length; i++)
            {
                kinds[i] = file.ReadInt32();
                file.BaseStream.Position += kinds[i] == 114 ? 35 : 19;
                if (!withTrees) continue;
                int nodes = file.ReadInt32(), letters = file.ReadInt32();
                file.BaseStream.Position += nodes * 24L + letters;
            }
            int count = file.ReadInt32();
            var parts = new Dictionary<long, Part>();
            for (int i = 0; i < count; i++)
            {
                file.BaseStream.Position = start + ((file.BaseStream.Position - start + 3) & ~3L);
                long id = file.ReadInt64(), at = data + file.ReadUInt32();
                file.ReadInt32();
                int kind = kinds[file.ReadInt32()];
                if (kind == GameObjects || kind == Transform || kind == Body || Colliders.Contains(kind)) parts[id] = new Part { Kind = kind, At = at };
            }
            return parts;
        }

        private static string Text(BinaryReader file)
        {
            var letters = new List<byte>();
            for (byte one = file.ReadByte(); one != 0; one = file.ReadByte()) letters.Add(one);
            return Encoding.UTF8.GetString(letters.ToArray());
        }

        private static long Big(BinaryReader file, int bytes)
        {
            long number = 0;
            foreach (byte one in file.ReadBytes(bytes)) number = number << 8 | one;
            return number;
        }

        // LZ4
        private static byte[] Unpack(byte[] from, int size)
        {
            var to = new byte[size];
            int i = 0, n = 0;
            while (i < from.Length)
            {
                int token = from[i++], plain = Length(token >> 4, from, ref i);
                Array.Copy(from, i, to, n, plain);
                i += plain;
                n += plain;
                if (i >= from.Length) break;
                int back = from[i] | from[i + 1] << 8;
                i += 2;
                for (int again = Length(token & 15, from, ref i) + 4; again > 0; again--, n++) to[n] = to[n - back];
            }
            return to;
        }

        private static int Length(int length, byte[] from, ref int i)
        {
            if (length != 15) return length;
            int more;
            do length += more = from[i++];
            while (more == 255);
            return length;
        }
    }
}

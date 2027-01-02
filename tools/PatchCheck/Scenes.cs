using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // What lies in the game's scenes, read from their files. A list that says "nothing of the game creates this" was written from the game's code alone, and twice the scene had it all
    // the same: the wizard of the museum (FIREHALFMORE) and the mana orb of the own room and the hub, which no guest ever saw (READYUNHEARD). So:
    //   - what a place of a scene lays down again and again (ItemRespawner) is a kind that FloorLootSync tells the guests of;
    //   - whatever a list in coverage/ calls "unused" is a script of no scene, nor what such a place lays.
    // Prefabs that only the bundles have are not looked at: to come into a scene they need code, and that is what the lists were written from.
    internal static class Scenes
    {
        // List and class, and why it is unused although a scene has it.
        private static readonly Dictionary<string, string> Reviewed = new Dictionary<string, string>
        {
            { "dice.tsv NegateProjectiles", "four in the arena, all with a chance of 1, and then nothing rolls" },
        };

        internal static List<string> Faults(Assembly mod, string dll, string managed)
        {
            if (!Directory.Exists("coverage")) return new List<string> { "start PatchCheck in the folder of the repository: it reads coverage/" };
            string data = Path.GetDirectoryName(managed.TrimEnd('/', '\\'))!;
            var levels = Directory.GetFiles(data, "level*").Where(file => Path.GetExtension(file) == "").OrderBy(file => file).ToList();
            var names = Names(Path.Combine(data, "globalgamemanagers.assets"));
            if (levels.Count == 0 || names.Count == 0) return new List<string> { $"Scenes.cs: no scene of the game was found in {data}" };

            var pool = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll")).GetType("ItemSpawner").NestedTypes.Single(type => type.Name == "PoolType")
                .Fields.Where(field => field.HasConstant).ToDictionary(field => Convert.ToInt32(field.Constant), field => field.Name);
            var known = new HashSet<int>(Enum.GetValues(mod.GetType("WolMultiplayer.Network.FloorDropKind", true)).Cast<object>().Select(kind => Convert.ToInt32(kind)));
            var asked = new HashSet<string>(Opened.Of(dll).GetTypes().Single(type => type.FullName == "WolMultiplayer.FloorLootSync").Methods.Single(method => method.Name == "KindOf")
                .Body.Instructions.Where(step => step.OpCode == OpCodes.Isinst).Select(step => ((TypeReference)step.Operand).Name));
            var there = new Dictionary<string, string>();
            var faults = new List<string>();
            int laid = 0;
            foreach (string level in levels)
                foreach (var one in ScriptsOf(level, names))
                {
                    string script = one.Key;
                    int firstField = one.Value;
                    there[script] = Path.GetFileName(level);
                    if (script != "ItemRespawner") continue;
                    laid++;
                    string what = pool.TryGetValue(firstField, out string name) ? name : "kind " + firstField;
                    there[what] = Path.GetFileName(level);
                    if (!known.Contains(firstField))
                        faults.Add($"{Path.GetFileName(level)} lays a {what} that FloorLootSync does not tell the guests of: add it to FloorDropKind");
                    else if (!asked.Contains(what))
                        faults.Add($"{Path.GetFileName(level)} lays a {what}, and FloorLootSync.KindOf does not ask for it: no guest sees it");
                }
            if (laid == 0) faults.Add("Scenes.cs: no ItemRespawner was found in any scene; the own room has one, so the scenes are read wrong");
            Console.WriteLine($"{levels.Count} scenes read: {there.Count} scripts, {laid} places that lay something");
            faults.AddRange(Compare(there, Directory.GetFiles("coverage", "*.tsv").ToDictionary(file => Path.GetFileName(file), File.ReadAllLines)));
            return faults;
        }

        /// <param name="there">Class, and the scene that has it.</param>
        internal static List<string> Compare(Dictionary<string, string> there, Dictionary<string, string[]> lists)
        {
            var found = new HashSet<string>();
            var faults = new List<string>();
            foreach (var list in lists)
                foreach (string line in list.Value.Where(line => line != "" && line[0] != '#'))
                {
                    string[] parts = line.Split('\t');
                    string type = parts[0].Split('+', ':', ' ')[0];
                    if (parts.Length < 2 || parts[1] != "unused" || !there.TryGetValue(type, out string scene) || !found.Add(list.Key + " " + type)) continue;
                    if (!Reviewed.ContainsKey(list.Key + " " + type)) faults.Add($"coverage/{list.Key}: {type} is called unused, but {scene} has one");
                }
            return faults.Concat(Reviewed.Keys.Where(key => !found.Contains(key)).Select(key => $"Scenes.cs: {key} is in no scene or not called unused any more: take it off the list")).ToList();
        }

        private sealed class Asset
        {
            public int Class, At;
        }

        // The header and the table of a scene or asset file of Unity 5.6 (format 17), without the trees of types, which a built game does not have.
        private static byte[] Open(string file, out Dictionary<long, Asset> assets, out List<string> others)
        {
            byte[] b = File.ReadAllBytes(file);
            int Big(int from) => b[from] << 24 | b[from + 1] << 16 | b[from + 2] << 8 | b[from + 3];
            if (Big(8) != 17) throw new InvalidDataException($"{file} has format {Big(8)}, 17 expected");
            int data = Big(12), at = 20;
            string Text()
            {
                int from = at;
                while (b[at] != 0) at++;
                return Encoding.UTF8.GetString(b, from, at++ - from);
            }
            int Int() => BitConverter.ToInt32(b, (at += 4) - 4);
            void Align() => at = at + 3 & ~3;

            Text();   // the engine's version
            Int();    // the platform
            if (b[at++] != 0) throw new InvalidDataException(file + " has trees of types, which this does not read");
            var classes = new int[Int()];
            for (int i = 0; i < classes.Length; i++)
            {
                classes[i] = Int();
                at += 3 + (classes[i] == 114 ? 16 : 0) + 16;
            }
            assets = new Dictionary<long, Asset>();
            for (int left = Int(); left > 0; left--)
            {
                Align();
                long id = BitConverter.ToInt64(b, at);
                assets[id] = new Asset { At = data + BitConverter.ToInt32(b, at + 8), Class = classes[BitConverter.ToInt32(b, at + 16)] };
                at += 20;
            }
            for (int left = Int(); left > 0; left--)
            {
                Int();
                Align();
                at += 8;
            }
            others = new List<string> { "" };
            for (int left = Int(); left > 0; left--)
            {
                Text();
                at += 20;
                others.Add(Path.GetFileName(Text()));
            }
            return b;
        }

        // Every script of the game by its number in the file of scripts.
        private static Dictionary<long, string> Names(string file)
        {
            byte[] b = Open(file, out var assets, out _);
            return assets.Where(one => one.Value.Class == 115).ToDictionary(one => one.Key, one => Encoding.UTF8.GetString(b, one.Value.At + 4, BitConverter.ToInt32(b, one.Value.At)));
        }

        // The scripts on the things of a scene, each with the first of its own numbers.
        private static IEnumerable<KeyValuePair<string, int>> ScriptsOf(string level, Dictionary<long, string> names)
        {
            byte[] b = Open(level, out var assets, out var others);
            foreach (var one in assets.Values.Where(one => one.Class == 114))
            {
                // whose it is (12), whether it is on (4), which script (12), its name (empty: 4), then its own
                int file = BitConverter.ToInt32(b, one.At + 16);
                if (file <= 0 || others[file] != "globalgamemanagers.assets" || !names.TryGetValue(BitConverter.ToInt64(b, one.At + 20), out string script)) continue;
                yield return new KeyValuePair<string, int>(script, one.At + 36 <= b.Length ? BitConverter.ToInt32(b, one.At + 32) : 0);
            }
        }
    }
}

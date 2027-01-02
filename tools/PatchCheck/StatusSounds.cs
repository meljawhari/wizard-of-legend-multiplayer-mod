using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A guest plays the sound of a status when the host heard it, and that is not the same for each: a burn is heard as it begins, a slow at each blow that makes it longer. 1.9.3 took
    // the slow for a burn (SLOWUNHEARD). coverage/status-sounds.tsv says it for each, and here it is held against the game's code, as DoTManager.AddDot calls it.
    internal static class StatusSounds
    {
        internal const string List = "coverage/status-sounds.tsv";
        private static readonly string[] Begins = { "Init" }, Longer = { "InitDotVars", "Refresh" }, Words = { "heard", "unheard", "silent" };

        internal static List<string> Faults(string dll, string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var kindOf = Opened.Of(dll).GetType("WolMultiplayer.EnemyStatusSync")?.Methods.FirstOrDefault(m => m.Name == "KindOf") ?? throw new MissingMethodException("EnemyStatusSync", "KindOf");
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            var found = new Dictionary<string, bool[]>();
            foreach (var step in kindOf.Body.Instructions)
                if (step.OpCode == OpCodes.Ldtoken && step.Operand is TypeReference told && game.GetType(told.FullName) is TypeDefinition type)
                    found[type.FullName] = new[] { Begins.Any(name => Asks(type, name)), Longer.Any(name => Asks(type, name)) };
            var faults = Compare(found, File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList());
            Console.WriteLine($"{found.Count} statuses: {found.Values.Count(one => one[0])} ask for a sound as they begin, {found.Values.Count(one => one[1])} as they are made longer");
            return faults;
        }

        internal static List<string> Compare(Dictionary<string, bool[]> found, List<string[]> rows)
        {
            var faults = found.Keys.Where(one => rows.All(row => row[0] != one)).Select(one => $"{one}: is it heard as it begins, and as it is made longer? {List} does not say").ToList();
            foreach (var row in rows)
            {
                if (row.Length != 5 || !Words.Contains(row[2]) || !Words.Contains(row[3]) || row[4].Trim().Length < 20) faults.Add($"{List}: {row[0]} needs its kind, twice one of {string.Join(", ", Words)}, and where");
                else if (!found.TryGetValue(row[0], out var asks)) faults.Add($"{List}: {row[0]} is no status that the host tells of");
                else
                    for (int i = 0; i < 2; i++)
                        if (asks[i] != (row[2 + i] != "silent"))
                            faults.Add($"{List}: {row[0]} is \"{row[2 + i]}\" {(i == 0 ? "as it begins" : "as it is made longer")}, and the game's code asks for {(asks[i] ? "a" : "no")} sound then. EnemyStatus.SoundsNow goes by it too");
            }
            if (found.Count < 6 || found.Values.Count(one => one[0]) < 2) faults.Add("the statuses were not found: tools/PatchCheck/StatusSounds.cs looks for the wrong thing");
            return faults;
        }

        // The method that this kind has, its own or that of the class above it, and what it calls of the same kind.
        private static bool Asks(TypeDefinition type, string name)
        {
            var method = Of(type, name);
            return method != null && Asks(type, method, new HashSet<string>());
        }

        private static bool Asks(TypeDefinition type, MethodDefinition method, HashSet<string> seen)
        {
            if (!method.HasBody || !seen.Add(method.FullName)) return false;
            foreach (var step in method.Body.Instructions)
            {
                if (!(step.Operand is MethodReference to)) continue;
                if (to.DeclaringType.Name == "SoundManager") return true;
                if (!Above(type).Any(up => up.FullName == to.DeclaringType.FullName)) continue;
                // callvirt goes to the kind's own, call to the one that it names (base.Init).
                var next = step.OpCode == OpCodes.Callvirt ? Of(type, to.Name) : Above(type).First(up => up.FullName == to.DeclaringType.FullName).Methods.FirstOrDefault(m => m.Name == to.Name);
                if (next != null && Asks(type, next, seen)) return true;
            }
            return false;
        }

        private static MethodDefinition? Of(TypeDefinition type, string name) => Above(type).Select(up => up.Methods.FirstOrDefault(m => m.Name == name)).FirstOrDefault(m => m != null);

        private static IEnumerable<TypeDefinition> Above(TypeDefinition type)
        {
            for (TypeDefinition? up = type; up != null; up = up.BaseType as TypeDefinition) yield return up;
        }
    }
}

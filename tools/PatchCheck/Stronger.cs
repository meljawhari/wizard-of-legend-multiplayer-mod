using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // An attack that gets stronger while it goes on: who decides that it does? Each screen did for the bolts of an enhanced Thunder Fan, by a wall between them and its own copy of the wizard:
    // four of seven sent lightning back on the host and two on the player's own screen (soak-versus-4p 2026-12-30_08-25-10, 420.1 s). Each such place of the game has its line in
    // coverage/stronger.tsv. Not found: whether what a line says is true.
    internal static class Stronger
    {
        private const string List = "coverage/stronger.tsv";
        private static readonly string[] Kinds = { "told", "age", "form", "enemy", "unused" };

        internal static List<string> Faults(string managed)
        {
            if (Compare(new[] { "A::B", "A::C" }, new List<string[]> { new[] { "A::B", "told", "Nowhere.cs: says nothing true" } }, _ => false).Count != 2)
                return new List<string> { "PatchCheck does not notice an attack that gets stronger and has no line" };
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            var found = new HashSet<string>(Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll")).GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody
                && method.Body.Instructions.Any(step => step.Operand is MethodReference called && called.DeclaringType.Name == "Attack" && called.Name == "ChangeAttackInfoLevel"))
                .Select(method => method.DeclaringType.FullName + "::" + method.Name));
            Console.WriteLine($"{found.Count} places where an attack gets stronger: each says who decides it");
            return found.Count < 50 ? new List<string> { "PatchCheck finds hardly any attack that gets stronger" } : Compare(found, rows, File.Exists);
        }

        internal static List<string> Compare(ICollection<string> found, List<string[]> rows, Func<string, bool> exists)
        {
            var faults = found.Where(one => rows.All(row => row[0] != one)).OrderBy(one => one).Select(one => $"{one} makes an attack stronger, and {List} does not say who decides it").ToList();
            foreach (var row in rows)
            {
                string name = $"{List}: {row[0]}";
                if (row.Length != 3 || !Kinds.Contains(row[1]) || row[2].Trim().Length < 15) faults.Add($"{name} needs three columns: a method, one of {string.Join(", ", Kinds)}, and why");
                else if (!found.Contains(row[0])) faults.Add($"{name} is gone from the game's code or makes nothing stronger: take the line out");
                else if (row[1] == "told" && !exists("WolMultiplayer/" + row[2].Split(':')[0])) faults.Add($"{name} is told, so its reason begins with the file of the mod that does it");
            }
            return faults;
        }
    }
}

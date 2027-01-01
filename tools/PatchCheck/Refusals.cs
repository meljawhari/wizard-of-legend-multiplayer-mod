using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // What does an arcana ask for before it can be cast, and can that end later on one screen than on the other? A guest dashed just as a root ended: the host's wizard was out
    // of it, his own not yet, and the press was forgotten (O316). Every IsReady of a wizard's arcana has a row in coverage/refusals.tsv: what it reads, and what happens to a
    // press that meets it on one screen only. A new one, or one that reads something else than its row says, is named; so is a patch of the mod on such a method, which can make
    // a condition of its own.
    // Not found: a refusal outside of IsReady (Player.HandleSkills looks at the buttons first), and what makes the thing that is read end.
    internal static class Refusals
    {
        private const string List = "coverage/refusals.tsv"; // arcana, reads, answer

        internal static List<string> Faults(string managed, IEnumerable<MethodBase> patched)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            Dictionary<string, string> reads;
            using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll"))) reads = Read(game);
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            var faults = Compare(reads, rows);
            faults.AddRange(patched.Where(method => method.Name == "IsReady" && method.DeclaringType?.DeclaringType?.Name == "Player")
                .Select(method => $"{method.DeclaringType!.Name}.IsReady is patched: a condition of the mod's own can end later on one screen than on the other. Say in tools/PatchCheck/Refusals.cs why it does not").Distinct());
            if (reads.Count < 10) faults.Add($"only {reads.Count} arcana with a condition found: tools/PatchCheck/Refusals.cs looks for the wrong thing");
            Console.WriteLine($"{reads.Count} kinds of arcana ask for something before a cast, each with its answer in {List}");
            return faults;
        }

        internal static List<string> Compare(IDictionary<string, string> reads, List<string[]> rows)
        {
            var known = new HashSet<string>(rows.Select(row => row[0]));
            var faults = reads.Where(one => !known.Contains(one.Key)).Select(one => $"{one.Key} asks for {one.Value} before a cast: say in {List} what becomes of a press that meets this on one screen only").ToList();
            foreach (var row in rows)
                if (row.Length != 3 || row[2].Trim().Length < 5) faults.Add($"{List}: {row[0]} needs three columns: arcana, what it reads, what becomes of a press that meets it on one screen only");
                else if (!reads.TryGetValue(row[0], out string now)) faults.Add($"{List}: {row[0]} has no condition of its own any more");
                else if (now != row[1]) faults.Add($"{List}: {row[0]} is said to ask for {row[1]}, and asks for {now}");
            return faults;
        }

        internal static Dictionary<string, string> Read(ModuleDefinition game)
        {
            var reads = new Dictionary<string, string>();
            foreach (var type in game.GetTypes())
                if (type.DeclaringType?.Name == "Player" && type.Methods.FirstOrDefault(m => m.Name == "IsReady" && m.HasBody && !m.HasParameters) is MethodDefinition asks)
                    reads[type.Name] = string.Join(", ", asks.Body.Instructions.Select(NameOf).Where(name => name != null).Distinct().OrderBy(name => name, StringComparer.Ordinal).ToArray()!);
            return reads;
        }

        private static string? NameOf(Instruction step) => step.Operand is FieldReference field && step.OpCode.Code == Code.Ldfld ? field.Name
            : step.Operand is MethodReference called && called.Name != "op_Equality" && called.Name != "op_Inequality" ? called.Name + "()" : null;
    }
}

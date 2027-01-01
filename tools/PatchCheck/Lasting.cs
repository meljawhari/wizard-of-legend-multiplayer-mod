using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // After a standstill the clocks of what somebody made are set on (LostTimeSync, LastingThings.cs). What strikes is found by the mod itself. Every other kind of the game
    // that keeps a clock is named in LastingThings, or has a row in coverage/clocks.tsv with the reason why nobody needs it. An axe that nobody had thought of was gone on the
    // guests 1.2 s before the host's (moments-3 2026-12-29_03-18-40).
    internal static class Lasting
    {
        private const string List = "coverage/clocks.tsv"; // kind, reason

        internal static List<string> Faults(string dll, string managed)
        {
            var named = new HashSet<string>();
            var mod = Opened.Of(dll);
            foreach (var step in (mod.GetType("WolMultiplayer.LastingThings")?.Methods.FirstOrDefault(m => m.Name == ".cctor") ?? throw new MissingMethodException("LastingThings", ".cctor")).Body.Instructions)
                if (step.OpCode == OpCodes.Ldtoken && step.Operand is TypeReference type) named.Add(type.Name);
            var rows = File.ReadAllLines(Path.Combine(Root(), List)).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            var faults = rows.Where(row => row.Length != 2 || row[1].Trim() == "").Select(row => $"{List}: {row[0]} needs a reason").ToList();
            var left = new HashSet<string>(rows.Select(row => row[0]));
            var found = new HashSet<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (var type in game.Types)
            {
                if (type.IsAbstract || !Up(type).Any(t => t.BaseType?.FullName == "UnityEngine.MonoBehaviour")) continue;
                var fields = Up(type).SelectMany(t => t.Fields).Where(f => !f.IsStatic).ToList();
                if (!fields.Any(IsClock)) continue;
                bool entity = Up(type).Any(t => t.FullName == "Entity");
                bool strikes = fields.Any(f => f.FieldType.Name == "Attack" || f.FieldType.Name == "String" && f.Name.StartsWith("skillCat", StringComparison.Ordinal));
                if (strikes && !entity || Up(type).Any(t => t.Name == "Enemy" || named.Contains(t.Name))) continue; // an enemy is run by the host
                found.Add(type.Name);
                // A row also answers for the kinds made from it that have no clock of their own.
                if (!Up(type).TakeWhile((t, i) => i == 0 || !Up(type).Take(i).SelectMany(one => one.Fields).Any(f => !f.IsStatic && IsClock(f))).Any(t => left.Contains(t.Name))) faults.Add($"a {type.Name} lives by a clock of its own: name it in LastingThings.cs, or give the reason in {List}");
            }
            faults.AddRange(PickTheirOwn(rows, dll, managed));
            faults.AddRange(left.Where(name => !found.Contains(name)).Select(name => $"{List}: {name} is covered, or has no clock: take its row out"));
            if (named.Count < 5 || found.Count < 20) faults.Add($"{named.Count} named and {found.Count} other kinds with a clock found: tools/PatchCheck/Lasting.cs looks for the wrong thing");
            Console.WriteLine($"{found.Count} kinds with a clock that do not strike and are not set on after a standstill, each with its reason in {List}");
            return faults;
        }

        // What picks a target again and again is late after a standstill, and then it picks from another place, or another one: a phantom knight struck 3.3 units beside the
        // others' (soak-versus-4p 2026-12-29_22-02-09, 1054.4 s). What stands still or goes one way is only later. So for each that picks the reason names the class
        // of the mod that brings the host's word about it, and that class has to deal with it. Of entities only: they move. For a wizard's own arcana see WizardClocks.cs,
        // for the rest that looks for the nearest coverage/nearest.tsv.
        private const string ByTheWord = "picks by the host's word: ";

        private static List<string> PickTheirOwn(List<string[]> rows, string dll, string managed)
        {
            var faults = new List<string>();
            int picking = 0;
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            var mod = Opened.Of(dll);
            foreach (var row in rows.Where(row => row.Length == 2))
            {
                var kind = game.GetType(row[0]);
                bool picks = kind != null && kind.Name != "Player" && Up(kind).Any(t => t.Name == "Entity") && Bodies(kind).Any(step => step.Operand is MethodReference called && called.DeclaringType.Name == "Entity"
                    && (called.Name == "GetClosestTarget" || called.Name == "GetAllTargetsInRange"));
                if (picks) picking++;
                int at = row[1].IndexOf(ByTheWord, StringComparison.Ordinal);
                if (!picks)
                {
                    if (at >= 0) faults.Add($"{List}: {row[0]} picks no target");
                    continue;
                }
                if (at < 0)
                {
                    faults.Add($"{List}: {row[0]} picks its target itself: the reason has to end with \"{ByTheWord}<class of the mod>\"");
                    continue;
                }
                string by = row[1].Substring(at + ByTheWord.Length).Trim();
                var type = mod.GetType("WolMultiplayer." + by);
                if (type == null || !Bodies(type).Any(step => Names(step.Operand, row[0]))) faults.Add($"{List}: {row[0]} is to pick by the word that {by} brings, which does not deal with it");
            }
            if (picking < 3) faults.Add($"{picking} kinds with a clock that pick a target found: tools/PatchCheck/Lasting.cs looks for the wrong thing");
            Console.WriteLine($"{picking} of them pick a target themselves, by the host's word");
            return faults;
        }

        private static IEnumerable<Instruction> Bodies(TypeDefinition type) =>
            type.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Concat(type.NestedTypes.SelectMany(Bodies));

        private static bool Names(object operand, string kind) => operand is TypeReference type ? type.Name == kind
            : operand is MethodReference method ? method.DeclaringType.Name == kind || method.Parameters.Any(p => p.ParameterType.Name == kind)
                || method.DeclaringType is GenericInstanceType of && of.GenericArguments.Any(a => a.Name == kind) || method is GenericInstanceMethod made && made.GenericArguments.Any(a => a.Name == kind)
            : operand is FieldReference field && (field.DeclaringType.Name == kind || field.FieldType.Name == kind);

        private static string Root()
        {
            for (string? up = AppDomain.CurrentDomain.BaseDirectory; up != null; up = Path.GetDirectoryName(up))
                if (File.Exists(Path.Combine(up, List))) return up;
            throw new FileNotFoundException(List);
        }

        private static bool IsClock(FieldDefinition field) => field.FieldType.Name == "ChaosQuickStopwatch"
            || field.FieldType.Name == "Int32" && field.Name.EndsWith("topwatchID", StringComparison.Ordinal);

        private static IEnumerable<TypeDefinition> Up(TypeDefinition type)
        {
            for (var up = type; up != null; up = up.BaseType as TypeDefinition) yield return up;
        }
    }
}

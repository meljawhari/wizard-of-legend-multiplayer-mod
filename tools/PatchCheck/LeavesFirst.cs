using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A state of an enemy or a helper that can leave by itself before it comes to something that is heard or seen: with nobody left to aim at, an archer went before its bow was
    // drawn. A guest's copy, some 50 ms behind, does so too, though the host's had come to it, and waiting longer does not help (memory-floors 2026-12-30_13-53-29, 55.7 s).
    // Each such state has a row in coverage/leaves-first.tsv: "made" = EnemyStateSync.MakesUp or BurstsAsItEnds gives the copy what it lacks, "no" = why there is nothing to make up for.
    internal static class LeavesFirst
    {
        private const string List = "coverage/leaves-first.tsv", Rule = "MakesUp", AtTheEnd = "BurstsAsItEnds"; // the state, kind, why
        private static readonly string[] Kinds = { "made", "no" };
        private static readonly string[] Leaves = { "ExitTransition", "HandleExitTransitions", "ChangeState" };
        private static readonly string[] Steps = { "Update", "FixedUpdate" };

        internal static List<string> Faults(string dll, string managed)
        {
            if (FindsFaults() is string blind) return new List<string> { "PatchCheck does not notice " + blind };
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll")))
            using (var mod = ModuleDefinition.ReadModule(dll))
            {
                var rule = mod.GetType("WolMultiplayer.Network.EnemyStateSync")?.Methods.FirstOrDefault(one => one.Name == Rule);
                if (rule == null) return new List<string> { "EnemyStateSync." + Rule + " is not there" };
                var atTheEnd = mod.GetType("WolMultiplayer.Network.EnemyStateSync")!.Methods.FirstOrDefault(one => one.Name == AtTheEnd);
                if (atTheEnd == null) return new List<string> { "EnemyStateSync." + AtTheEnd + " is not there" };
                var made = rule.Body.Instructions.Concat(atTheEnd.Body.Instructions).Where(one => one.OpCode == OpCodes.Isinst).Select(one => ((TypeReference)one.Operand).FullName).ToList();
                var states = game.GetTypes().Where(type => type.IsNested && !type.IsAbstract && Unheard.IsStreamed(type) && Unheard.IsState(type) && !Unheard.Comes(type.Name))
                    .Where(type => Steps.Any(name => Unheard.Find(type, name, 0) is MethodDefinition step && LeavesBefore(Calls(type, step, 0, new HashSet<string>())))).ToList();
                if (states.Count == 0) return new List<string> { "PatchCheck finds no state any more that can leave before it sounds" };
                return Compare(states.Select(one => one.FullName).ToList(), rows,
                    states.Where(one => made.Any(kind => Unheard.Chain(one).Any(type => type.FullName == kind))).Select(one => one.FullName).ToList());
            }
        }

        // What the step does, in the order of its lines: true = it leaves, false = it shows or sounds.
        private static IEnumerable<bool> Calls(TypeDefinition state, MethodDefinition method, int depth, HashSet<string> open)
        {
            if (!method.HasBody || depth > Unheard.Deepest || !open.Add(method.FullName)) yield break;
            foreach (var one in method.Body.Instructions)
            {
                if (!(one.Operand is MethodReference called)) continue;
                if (Leaves.Contains(called.Name))
                {
                    if (Returns(one.Next)) yield return true; // else the lines after it belong to the same end
                }
                else if (Unheard.IsShown(called)) yield return false;
                else if (Unheard.Own(state, called, one.OpCode == OpCodes.Callvirt) is MethodDefinition its)
                    foreach (bool more in Calls(state, its, depth + 1, open)) yield return more;
            }
            open.Remove(method.FullName);
        }

        private static bool Returns(Instruction? next)
        {
            while (next != null && (next.OpCode == OpCodes.Nop || next.OpCode == OpCodes.Pop)) next = next.Next;
            if (next != null && next.OpCode.FlowControl == FlowControl.Branch) next = (Instruction)next.Operand;
            return next != null && next.OpCode == OpCodes.Ret;
        }

        internal static bool LeavesBefore(IEnumerable<bool> calls)
        {
            bool left = false;
            foreach (bool leaves in calls)
                if (leaves) left = true;
                else if (left) return true;
            return false;
        }

        internal static List<string> Compare(ICollection<string> states, List<string[]> rows, ICollection<string> made)
        {
            var faults = states.Where(one => rows.All(row => row[0] != one)).OrderBy(one => one, StringComparer.Ordinal)
                .Select(one => $"{one} can leave by itself before it sounds or shows something, and {List} does not say what a copy does that left too soon").ToList();
            foreach (var row in rows)
                if (!states.Contains(row[0])) faults.Add($"{List}: {row[0]} is no such state");
                else if (row.Length != 3 || !Kinds.Contains(row[1]) || row[2].Trim().Length < 10) faults.Add($"{List}: {row[0]} needs {string.Join(" or ", Kinds)}, and why");
                else if (row[1] == "made" && !made.Contains(row[0])) faults.Add($"{List}: {row[0]} is not in EnemyStateSync.{Rule} or {AtTheEnd}");
            return faults;
        }

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            const string Bow = "Archer/AttackState";
            var row = new List<string[]> { new[] { Bow, "made", "its bow is heard as it leaves" } };
            if (!LeavesBefore(new[] { true, false }) || LeavesBefore(new[] { false, true })) return "a state that can leave before it sounds";
            if (Compare(new[] { Bow }, row, new[] { Bow }).Count != 0) return "that a state with its row is right";
            if (Compare(new[] { Bow }, new List<string[]>(), new[] { Bow }).Count != 1) return "a state without a row";
            if (Compare(new[] { Bow }, row, new string[0]).Count != 1) return "a row that says made, and the mod does not make it";
            return Compare(new string[0], row, new[] { Bow }).Count == 1 ? null : "a row for what is no such state";
        }
    }
}

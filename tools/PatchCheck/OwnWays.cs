using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // An enemy that works out by itself which way its target lies does so on each screen, at its own moment and by whom it knows there. Most ask the game's UpdateTargetVector, and the host
    // tells that way. A super coffin did not: its row of blocks went up on a guest and down on the host. coverage/aims.tsv had said that each block comes down where the host's
    // does, and that was true of a landing and not of the way (playthrough-loop 2026-12-30_14-56-02, 1970.6 s). So the answer here is a patch by its name, and this looks whether it is there.
    internal static class OwnWays
    {
        private const string List = "coverage/own-ways.tsv"; // method, kind, where or why
        private static readonly string[] Kinds = { "told", "picked", "body", "look" };
        private static readonly string[] Turns = { "get_normalized", "Normalize", "op_Subtraction" };
        private static readonly Regex ByName = new Regex(@"^(?<class>\w+)\.(?<patch>\w+)( at (?<method>[\w+]+::\w+))?(,|:|$)");

        internal static List<string> Faults(IEnumerable<MethodBase> patched, string managed)
        {
            var faults = new List<string>();
            var rows = Collecting.Rows(List, Kinds, faults);
            var kinds = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).Where(row => row.Length == 3).GroupBy(row => row[0]).ToDictionary(row => row.Key, row => row.First()[1]);
            var on = patched.GroupBy(NameOf).ToDictionary(same => same.Key, same => same.SelectMany(PatchesOn).ToList());
            var found = new HashSet<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (var type in game.GetTypes().Where(type => IsAnEnemy(Outermost(type))))
                foreach (var method in type.Methods.Where(m => m.HasBody && WorksOutAWay(m)))
                {
                    string name = type.FullName.Replace('/', '+') + "::" + method.Name;
                    if (!found.Add(name)) continue;
                    if (!rows.TryGetValue(name, out string reason))
                    {
                        faults.Add($"{name} works out by itself which way its target lies: who makes that the host's way on a guest? Say so in {List} (patched by {(on.TryGetValue(name, out var by) ? string.Join(", ", by.ToArray()) : "nothing")})");
                        continue;
                    }
                    if (kinds[name] == "picked" && !IsA(Outermost(type), "Boss")) faults.Add($"{List}: {name} is no boss, and only the place that a boss picks is told by itself");
                    if (kinds[name] != "told") continue;
                    var said = ByName.Match(reason);
                    string where = said.Groups["method"].Success ? said.Groups["method"].Value : name;
                    if (!said.Success || !on.TryGetValue(where, out var patches) || !patches.Contains(said.Groups["class"].Value + "." + said.Groups["patch"].Value))
                        faults.Add($"{List}: {name} is told, but no such patch is on {where}: \"{reason}\"");
                }
            faults.AddRange(rows.Keys.Where(name => !found.Contains(name)).Select(name => $"{List}: {name} works out no way of its own: take its row out"));
            if (found.Count < 30) faults.Add($"only {found.Count} methods work out a way of their own: tools/PatchCheck/OwnWays.cs looks for them in the wrong way");
            Console.WriteLine($"{found.Count} methods of the game's enemies work out by themselves which way their target lies, in {List}");
            return faults;
        }

        // It reads where the target is, and makes a way of that.
        private static bool WorksOutAWay(MethodDefinition method) =>
            method.Body.Instructions.Any(step => step.OpCode.Code == Code.Ldfld && step.Operand is FieldReference field && field.DeclaringType.Name == "TargetInfo"
                && (field.Name == "position" || field.Name == "transform" || field.Name.StartsWith("hurtBox", StringComparison.Ordinal)))
            && method.Body.Instructions.Any(step => step.Operand is MethodReference called && Array.IndexOf(Turns, called.Name) >= 0);

        private static string NameOf(MethodBase method) => method.DeclaringType == null ? "" : method.DeclaringType.FullName + "::" + method.Name;

        private static IEnumerable<string> PatchesOn(MethodBase method)
        {
            var info = Harmony.GetPatchInfo(method);
            return info == null ? Enumerable.Empty<string>() : info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers).Concat(info.Finalizers)
                .Select(patch => patch.PatchMethod.DeclaringType!.Name + "." + patch.PatchMethod.Name);
        }

        private static TypeDefinition Outermost(TypeDefinition type)
        {
            while (type.DeclaringType != null) type = type.DeclaringType;
            return type;
        }

        // The minions of a wizard go by their owner's host (WizardHelpers), and nothing of the game makes a Contestant (not-synced.tsv).
        private static bool IsAnEnemy(TypeDefinition type) => IsA(type, "Enemy") && !IsA(type, "BasicMinion") && type.Name != "Contestant";

        private static bool IsA(TypeDefinition type, string name)
        {
            for (var one = type; one != null; one = one.BaseType as TypeDefinition)
                if (one.Name == name) return true;
            return false;
        }
    }
}

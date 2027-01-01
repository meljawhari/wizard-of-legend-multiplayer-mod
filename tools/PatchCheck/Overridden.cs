using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // A patch of a method that others override runs only for those that call it. Player.ThrowIceLance looks at its button in a HandleHoldButton of its own, which never calls the one
    // of all arcana. HeldWays was written for that lance and hung on the method of all arcana, so it never ran for it (found by reading, 2026-12-29). So each override that does not
    // come by the patched method has to be patched itself, or has its line in coverage/overridden.tsv with the reason. A state that no code of the game creates needs none.
    // Not found: an override that calls its base on one way through it only, and one that the mod's patch of its caller already covers (that is a reason for a line).
    internal static class Overridden
    {
        private const string List = "coverage/overridden.tsv"; // override, patched method, why

        // It goes through every method of a wizard's arcana by itself and patches each that asks the walls: an override that is not patched does not ask.
        private static readonly string[] FindsItsOwn = { "WallReach" };

        internal static List<string> Faults(IEnumerable<MethodBase> patched, string managed)
        {
            if (FindsFaults(managed) is string blind) return new List<string> { "PatchCheck does not notice " + blind }; // here and not in Check.cs: there two packages at once change the same line
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            var ours = patched.Where(one => one.DeclaringType != null && one.DeclaringType.Assembly.GetName().Name == "Assembly-CSharp").GroupBy(NameOf)
                .ToDictionary(group => group.Key, group => new HashSet<string>(group.SelectMany(Classes)));
            Dictionary<string, string> found;
            using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll"))) found = Missed(game, ours);
            Console.WriteLine($"{found.Count} overrides never come by a method that the mod patches: each has its reason");
            var faults = found.Where(one => rows.All(row => row[0] != one.Key)).OrderBy(one => one.Key)
                .Select(one => $"{one.Key} never calls the method that it overrides, which these patch: {one.Value}. Patch it too, or say in {List} why not").ToList();
            faults.AddRange(rows.Where(row => row.Length != 3 || row[2].Trim().Length < 10).Select(row => $"{List}: {row[0]} needs three columns, the last with the reason"));
            faults.AddRange(rows.Where(row => !found.ContainsKey(row[0])).Select(row => $"{List}: {row[0]} calls it, or is patched, or is gone: take the line out"));
            faults.AddRange(rows.Where(row => row.Length == 3 && found.TryGetValue(row[0], out string now) && now != row[1]).Select(row => $"{List}: {row[0]} is now left out by {found[row[0]]}, and the reason was for {row[1]}"));
            return faults;
        }

        // By a counter-example out of the game: the lance calls nothing, the ball that charges does.
        internal static string? FindsFaults(string managed)
        {
            using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll")))
            {
                var missed = Missed(game, new Dictionary<string, HashSet<string>>
                {
                    ["Player+SkillState::HandleHoldButton"] = new HashSet<string> { "One", "Other" }, ["Player+UseShockNova::HandleHoldButton"] = new HashSet<string> { "One" },
                });
                if (!missed.TryGetValue("Player+UseShockNova::HandleHoldButton", out string left) || left != "Other") return "Overridden.cs does not see that only one of two classes patches an override";
                if (!missed.ContainsKey("Player+ThrowIceLance::HandleHoldButton")) return "Overridden.cs does not see that the Ice Lance never calls the HandleHoldButton of all arcana";
                if (missed.ContainsKey("Player+ProjectileChargeAttackState::HandleHoldButton")) return "Overridden.cs says that a charging arcana never calls the HandleHoldButton of all arcana, and it does";
                if (missed.ContainsKey("Player+UseCoiledVine::HandleHoldButton")) return "Overridden.cs does not see that no code creates the Coiled Vine";
            }
            return null;
        }

        // The recorder and the tests only watch.
        private static IEnumerable<string> Classes(MethodBase one)
        {
            var info = Harmony.GetPatchInfo(one);
            return info.Prefixes.Concat(info.Postfixes).Concat(info.Finalizers).Concat(info.Transpilers).Select(by => by.PatchMethod.DeclaringType)
                .Where(type => type?.Namespace == "WolMultiplayer" && !FindsItsOwn.Contains(type.Name)).Select(type => type!.Name);
        }

        private static string NameOf(MethodBase one) => one.DeclaringType!.FullName + "::" + one.Name;
        private static string NameOf(MethodReference one) => one.DeclaringType.GetElementType().FullName.Replace('/', '+') + "::" + one.Name;

        // Override -> the classes of the mod whose patches it does not come by.
        private static Dictionary<string, string> Missed(ModuleDefinition game, Dictionary<string, HashSet<string>> ours)
        {
            var types = game.GetTypes().ToList();
            var made = new HashSet<string>(types.SelectMany(type => type.Methods).Where(method => method.HasBody).SelectMany(method => method.Body.Instructions)
                .Where(step => step.OpCode.Code == Mono.Cecil.Cil.Code.Newobj).Select(step => ((MethodReference)step.Operand).DeclaringType.FullName));
            var parentOf = types.Where(type => type.BaseType != null).ToDictionary(type => type.FullName, type => type.BaseType.GetElementType().FullName);
            bool IsMade(TypeDefinition type) => !IsState(type, parentOf) || made.Contains(type.FullName) || types.Any(heir => made.Contains(heir.FullName) && Above(heir.FullName, parentOf).Contains(type.FullName));
            var missed = new Dictionary<string, string>();
            var bodies = new Dictionary<string, MethodDefinition>();
            foreach (var method in types.SelectMany(type => type.Methods).Where(one => one.HasBody && one.IsVirtual)) bodies[NameOf(method)] = method;
            foreach (var type in types)
                foreach (var method in type.Methods.Where(one => one.HasBody && one.IsVirtual && one.IsReuseSlot))
                {
                    if (CallsAbove(method, type, parentOf)) continue; // the one above answers for itself
                    var left = new HashSet<string>();
                    foreach (string up in Above(type.FullName, parentOf))
                    {
                        string name = up.Replace('/', '+') + "::" + method.Name;
                        if (!bodies.TryGetValue(name, out var body)) continue;
                        if (ours.TryGetValue(name, out var by)) left.UnionWith(by);
                        if (!CallsAbove(body, body.DeclaringType, parentOf)) break; // what is above this one never ran for it either
                    }
                    if (ours.TryGetValue(NameOf(method), out var own)) left.ExceptWith(own);
                    if (left.Count > 0 && IsMade(type)) missed[NameOf(method)] = string.Join(", ", left.OrderBy(one => one, StringComparer.Ordinal).ToArray());
                }
            return missed;
        }

        private static bool CallsAbove(MethodDefinition method, TypeDefinition type, Dictionary<string, string> parentOf)
        {
            var parents = new HashSet<string>(Above(type.FullName, parentOf).Select(name => name.Replace('/', '+') + "::" + method.Name));
            return method.Body.Instructions.Any(step => step.OpCode.Code == Mono.Cecil.Cil.Code.Call && step.Operand is MethodReference called && parents.Contains(NameOf(called)));
        }

        private static IEnumerable<string> Above(string type, Dictionary<string, string> parentOf)
        {
            while (parentOf.TryGetValue(type, out string up)) yield return type = up;
        }

        private static bool IsState(TypeDefinition type, Dictionary<string, string> parentOf) => Above(type.FullName, parentOf).Any(name => name.StartsWith("State`1", StringComparison.Ordinal));
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Whether a cast has done its work: the mod asks skillExecuted. The game takes that back in SkillState.OnEnter, and an arcana with an OnEnter of its own may not call that. If it also does its
    // work only later, the flag of the cast before says "done" from the first picture of the next one on. The mod takes it back for those (CutCasts.KeepsItsWord), and this finds them in the game.
    // Found by a test whose second Flame Swirl went another way than its first (O813).
    // Not found: another field that the mod asks for; those that the game itself asks for are in kept-from-before.tsv.
    internal static class SaidBefore
    {
        private const string Flag = "skillExecuted", Does = "ExecuteSkill", Begins = "OnEnter", Named = "KeepsItsWord";
        private const string OverAtOnce = "HealState"; // it heals and is left in its OnEnter: the flag is never set

        internal static List<string> Faults(string dll, string managed)
        {
            var found = Of(Opened.Of(System.IO.Path.Combine(managed, "Assembly-CSharp.dll")));
            var named = Opened.Of(dll).GetType("WolMultiplayer.CutCasts")?.Methods.FirstOrDefault(method => method.Name == Named);
            if (named == null) return new List<string> { "PatchCheck does not find CutCasts." + Named };
            var says = named.Body.Instructions.Where(step => step.OpCode == OpCodes.Isinst).Select(step => ((TypeReference)step.Operand).Name).ToList();
            Console.WriteLine($"{found.Count} arcana that do their work later and never take back that the last one was done: {string.Join(", ", found.ToArray())}");
            if (!found.Contains("UseFlameSwirl") || found.Contains("UseFlamePunch")) return new List<string> { "PatchCheck does not see which arcana take back " + Flag };
            return found.Except(says).Select(one => $"{one} keeps {Flag} from the cast before, and CutCasts.{Named} does not name it")
                .Concat(says.Except(found).Select(one => $"{one} takes {Flag} back by itself: take it out of CutCasts.{Named}")).ToList();
        }

        private static List<string> Of(ModuleDefinition game)
        {
            var skill = game.GetType("Player/SkillState");
            var found = new List<string>();
            foreach (var one in game.GetType("Player").NestedTypes.Where(type => !type.IsAbstract && !type.Name.Contains("Unused") && type.Name != OverAtOnce))
            {
                var line = new List<TypeDefinition>();
                for (var each = one; each != null && each.Name != "State`1" && each.BaseType != null; each = each.BaseType.Resolve()) line.Add(each);
                if (!line.Contains(skill)) continue;
                if (Reaches(line, Begins)) continue; // it takes it back, or its work is done as it begins
                if (new[] { "Update", "FixedUpdate", "LateUpdate", "OnLanding" }.Any(name => Reaches(line, name))) found.Add(one.Name);
            }
            found.Sort(StringComparer.Ordinal);
            return found;
        }

        // Whether this method, with all that it calls of the same arcana, does the work or sets the flag.
        private static bool Reaches(List<TypeDefinition> line, string name)
        {
            var seen = new HashSet<MethodDefinition>();
            bool Look(MethodDefinition method)
            {
                if (method == null || !method.HasBody || !seen.Add(method)) return false;
                foreach (var step in method.Body.Instructions)
                {
                    if (step.OpCode == OpCodes.Stfld && ((FieldReference)step.Operand).Name == Flag) return true;
                    if (!(step.Operand is MethodReference called) || step.OpCode != OpCodes.Call && step.OpCode != OpCodes.Callvirt) continue;
                    var owner = line.FirstOrDefault(type => type.Name == called.DeclaringType.Name);
                    if (owner == null) continue;
                    if (called.Name == Does) return true;
                    if (Look(step.OpCode == OpCodes.Callvirt ? Of(line, called) : Of(new List<TypeDefinition> { owner }, called))) return true;
                }
                return false;
            }
            return Look(line.SelectMany(type => type.Methods).FirstOrDefault(method => method.Name == name && method.Parameters.Count == 0 && method.HasBody));
        }

        private static MethodDefinition Of(IEnumerable<TypeDefinition> line, MethodReference called) =>
            line.SelectMany(type => type.Methods).FirstOrDefault(method => method.Name == called.Name && method.Parameters.Count == called.Parameters.Count && method.HasBody);
    }
}

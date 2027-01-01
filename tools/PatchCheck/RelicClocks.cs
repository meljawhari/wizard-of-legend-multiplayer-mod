using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Every screen runs the relics of every wizard, each by its own clock. One that rested on the host still and was ready on a guest went off there alone: found for the shields that a
    // blow sets off (RELICREST2), then for one that a guest's double count of a blow set off (OWNCOUNTS). So every relic of the game that has a clock, waits or runs a routine is in
    // coverage/relic-clocks.tsv with whose word holds. Standing.cs asks something else: what somebody who joins is told of it.
    internal static class RelicClocks
    {
        private const string List = "coverage/relic-clocks.tsv";
        private static readonly string[] Kinds = { "told", "host", "derived", "look", "apart" };

        internal static List<string> Faults(string managed)
        {
            var faults = new List<string>();
            var rows = Collecting.Rows(List, Kinds, faults);
            using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll")))
            {
                var timed = Relics.OfTheGame(game).SelectMany(WithParents).Distinct().Where(HasTime).Select(type => type.Name).Distinct().ToList();
                if (timed.Count < 30 || !timed.Contains("StunShield") || !timed.Contains("ExplosionOnKill")) faults.Add($"{timed.Count} relics with a clock found: tools/PatchCheck/RelicClocks.cs looks for the wrong thing");
                faults.AddRange(timed.Where(name => !rows.ContainsKey(name)).Select(name => $"{name} counts time by itself on every screen: a row in {List}, whose word holds?"));
                faults.AddRange(rows.Keys.Where(name => !timed.Contains(name)).Select(name => $"{List}: {name} is no relic with a clock: take its row out"));
                Console.WriteLine($"{timed.Count} relics count time by themselves, each with whose word holds in {List}");
            }
            return faults;
        }

        private static IEnumerable<TypeDefinition> WithParents(TypeDefinition relic)
        {
            for (var type = relic; type != null && type.Name != "Item"; type = type.BaseType as TypeDefinition) yield return type;
        }

        private static bool HasTime(TypeDefinition type) => Relics.WithNested(type).SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Select(step => step.Operand).OfType<MethodReference>()
            .Any(m => m.DeclaringType.Name == "ChaosQuickStopwatch" || m.DeclaringType.Name == "ChaosStopwatch" || m.Name == "StartCoroutine"
                || m.DeclaringType.Name == "WaitForSeconds" || m.DeclaringType.FullName == "UnityEngine.Time");
    }
}

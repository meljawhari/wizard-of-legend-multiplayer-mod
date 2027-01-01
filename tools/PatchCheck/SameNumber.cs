using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // A class of scenarios tells them apart by the number in [Scenario("name", number)]. Three packages of 2026-12-30 each took the next free ones in CastBackProof, from 21 on:
    // joined, "cast-back-storm" would have played the ball of water, and passed. The compiler has nothing against it.
    // Only classes that take the number (a constructor with an int): the others go by the name.
    internal static class SameNumber
    {
        private static readonly Dictionary<string, string> Means = new Dictionary<string, string>
        {
            { "SoakProof", "the number is how many minutes it plays" },
            { "SessionEndProof", "the number is what happens; the name says how many play, over which transport and where" },
            { "SpellSweepProof", "the number is the element; the name says versus, and who casts" },
            { "TutorialPathProof", "the number is who talks and who leaves; the name says the rest" },
            { "NoAimProof", "a part of the sweep at rest, in co-op and in versus: the name says which (base ctor)" },
        };

        internal static List<string> Faults(string dll)
        {
            using (var own = ModuleDefinition.ReadModule(typeof(SameNumber).Assembly.Location))
            {
                string found = string.Join("; ", Read(own, own.Types.Where(t => t.Name.StartsWith("SameNumberSample", StringComparison.Ordinal)), out _).ToArray());
                const string wanted = "SameNumberSampleTwice: the scenarios b, c have the same number 21, so they play the same";
                if (found != wanted) return new List<string> { $"SameNumber.cs is blind: found \"{found}\" instead of \"{wanted}\"" };
            }
            using (var mod = ModuleDefinition.ReadModule(dll))
            {
                var faults = Read(mod, mod.Types, out var needed);
                if (mod.Types.Any(t => Tags(t).Any())) // the players' build has no scenarios
                    faults.AddRange(Means.Keys.Where(one => !needed.Contains(one)).Select(one => $"{one} needs no reason: take it off the list in tools/PatchCheck/SameNumber.cs"));
                return faults;
            }
        }

        private static IEnumerable<CustomAttribute> Tags(TypeDefinition type) => type.CustomAttributes.Where(a => a.AttributeType.Name.EndsWith("ScenarioAttribute", StringComparison.Ordinal) && a.ConstructorArguments.Count == 2);

        private static List<string> Read(ModuleDefinition mod, IEnumerable<TypeDefinition> types, out HashSet<string> needed)
        {
            var faults = new List<string>();
            needed = new HashSet<string>();
            foreach (var type in types.OrderBy(t => t.Name, StringComparer.Ordinal))
            {
                if (!type.Methods.Any(m => m.IsConstructor && m.Parameters.Any(p => p.ParameterType.FullName == "System.Int32"))) continue;
                foreach (var same in Tags(type).GroupBy(a => (int)a.ConstructorArguments[1].Value).Where(g => g.Count() > 1))
                {
                    if (Means.ContainsKey(type.Name)) { needed.Add(type.Name); continue; }
                    faults.Add($"{type.Name}: the scenarios {string.Join(", ", same.Select(a => (string)a.ConstructorArguments[0].Value).ToArray())} have the same number {same.Key}, so they play the same");
                }
            }
            return faults;
        }
    }

    // Never run: read by SameNumber.
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    internal sealed class SampleScenarioAttribute : Attribute { public SampleScenarioAttribute(string name, int arg = 0) { } }

    [SampleScenario("a", 1), SampleScenario("b", 21), SampleScenario("c", 21)]
    internal sealed class SameNumberSampleTwice { internal SameNumberSampleTwice(int number) { } }

    [SampleScenario("d", 1), SampleScenario("e", 2)]
    internal sealed class SameNumberSampleGood { internal SameNumberSampleGood(int number) { } }

    [SampleScenario("f"), SampleScenario("g")]
    internal sealed class SameNumberSampleByName { }
}

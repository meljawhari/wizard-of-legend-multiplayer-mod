using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Two methods of the game whose result misled a test. Health.TakeDamage is true only for a blow that kills or breaks, not for one that hurts: crossing counted
    // none of 39 blows (2026-12-28_15-19-42). Inventory.RemoveItem keeps a cursed relic, with a false that nobody read, unless its second argument is true:
    // relic-chance found the bonus of such a relic "still there" (2026-12-28_15-59-31), for the relic was. So whoever reads the first, or gives the second a plain false and drops the answer, is here
    // with what it takes it for. What other results say is in PROGRESS, "What the game's methods return".
    internal static class Results
    {
        private const string Deadly = "TakeDamage", Removes = "RemoveItem";

        private static readonly Dictionary<string, string> Reviewed = new Dictionary<string, string>
        {
            { "TakeDamage PropSync.HitFinalizer", "true: it breaks" },
            { "TakeDamage AttackMeetsProof.StrikeBack", "Debug only: true: the wall broke" },
            { "TakeDamage ChestProof.Hit", "Debug only: true: it broke, of a blow of 9999" },
            { "TakeDamage ChestProof.KnockBarrelAway", "Debug only: a note: whether it broke" },
            { "TakeDamage OthersBlowsProof.Knock", "Debug only: a note: whether it broke" },
            { "RemoveItem PlayerConfigSync.Apply", "the relic from the chest: Player.GiveDesignatedItem never puts on a cursed one" },
            { "RemoveItem RelicChance.ApplyLoss", "the host's roll leaves cursed ones out (Inventory.GetRandomItem)" },
            { "RemoveItem FloorPlacesProof.Token", "Debug only: a merchant's token" },
            { "RemoveItem JourneyProof.LoanAndSpare", "Debug only: a merchant's token" },
            { "RemoveItem MomentsProof.GiveRelic", "Debug only: the three relics of MomentTable are not cursed" },
            { "RemoveItem RelicChanceProof.Begin", "Debug only: it asks for those that are not cursed" },
            { "RemoveItem RelicChanceProof.CheckCritical", "Debug only: EmpowerBasicItem is not cursed; the numbers after it would tell" },
        };

        internal static IEnumerable<string> Faults(IEnumerable<MethodBase> patched, Assembly mod, string dll)
        {
            var asks = patched.SelectMany(original => Harmony.GetPatchInfo(original).Postfixes.Concat(Harmony.GetPatchInfo(original).Finalizers)
                    .Select(patch => new KeyValuePair<MethodBase, MethodInfo>(original, patch.PatchMethod)))
                .Concat(Reassigned.InCode(mod, dll))
                .Where(pair => pair.Key.Name == Deadly && pair.Key.DeclaringType!.Name == "Health")
                .Where(pair => pair.Value.GetParameters().Any(asked => asked.Name == "__result" && !asked.ParameterType.IsByRef))
                .Select(pair => $"{Deadly} {pair.Value.DeclaringType!.Name}.{pair.Value.Name}");
            var found = new HashSet<string>(Read(dll, new[] { "Health", "Inventory" }).Concat(asks));
            Console.WriteLine($"{found.Count} places take a result that is easy to misread");
            foreach (string key in found.Where(key => !Reviewed.ContainsKey(key)))
                yield return key + (key.StartsWith(Deadly, StringComparison.Ordinal)
                    ? ": Health.TakeDamage is true only for a blow that kills or breaks, not for one that hurts. If that is what is wanted"
                    : ": Inventory.RemoveItem keeps a cursed relic unless its second argument is true, and nobody reads its answer here. If it cannot be cursed")
                    + ", write so in tools/PatchCheck/Results.cs";
            foreach (string key in Reviewed.Keys.Where(key => !found.Contains(key) && (Builds.IsForTests(mod) || !Reviewed[key].StartsWith("Debug only", StringComparison.Ordinal))))
                yield return $"Results.cs: {key} is not there any more";
        }

        /// <summary>The calls whose result is read (TakeDamage), or dropped after a plain false for cursed ones (RemoveItem).</summary>
        /// <param name="of">Types that have these two methods.</param>
        internal static HashSet<string> Read(string dll, string[] of)
        {
            var found = new HashSet<string>();
            foreach (var type in Opened.Of(dll).GetTypes())
                foreach (var method in type.Methods.Where(one => one.HasBody))
                    foreach (var line in method.Body.Instructions)
                    {
                        if (!(line.Operand is MethodReference called) || !of.Contains(called.DeclaringType.Name)) continue;
                        bool dropped = line.Next?.OpCode.Code == Code.Pop;
                        // The last two arguments: for cursed ones too; with a notice.
                        if (called.Name == Deadly ? !dropped : called.Name == Removes && dropped && line.Previous?.Previous?.OpCode.Code == Code.Ldc_I4_0)
                            found.Add($"{called.Name} {NameOf(type, method)}");
                    }
            return found;
        }

        // A step or a lambda is a class of its own within the one that has it: <Step>d__7.MoveNext.
        private static string NameOf(TypeDefinition type, MethodDefinition method)
        {
            string name = method.Name;
            while (type.DeclaringType != null && type.Name.StartsWith("<", StringComparison.Ordinal))
            {
                if (type.Name[1] != '>') name = type.Name;
                type = type.DeclaringType;
            }
            return type.Name + "." + (name[0] == '<' ? name.Substring(1, name.IndexOf('>') - 1) : name);
        }

        internal sealed class Sample
        {
            internal static readonly string[] Methods = { nameof(Sample) };

            private bool TakeDamage(int damage) => damage > 9;
            private bool RemoveItem(string id, bool cursedToo, bool notice) => cursedToo && notice && id != "";

            internal bool Asks() => TakeDamage(1);
            internal void DoesNotAsk() => TakeDamage(1);
            internal void Refused() => RemoveItem("a", false, true);
            internal void Allowed() => RemoveItem("a", true, false);
            internal bool Reads() => RemoveItem("a", false, false);
        }
    }
}

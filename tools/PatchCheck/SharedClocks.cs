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
    // ChaosStopwatch.CheckInterval gives each beat of a clock out once. If a coroutine asks a clock that is not its own but a field of what started it, a second one started
    // before the first is over shares its beats, and which of them gets a beat goes by the length of the pictures: until package SWORDSTORM an older storm of swords took
    // some of the newer one's and let them fall elsewhere, on the screen that stuttered. So each such coroutine of the game has a feature that keeps them apart, or a reason here.
    internal static class SharedClocks
    {
        private static readonly Dictionary<string, string> KeptApart = new Dictionary<string, string>
        {
            { "Player/UseChaosSwordStorm/<SpawnSwords>c__Iterator0", "StormTurns" },
        };

        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "ProjectileHazard/<ShootProj>c__Iterator0", "a trap shoots only when it is ready, and is not from the first step to the last" },
            { "CooldownManager/<StartChargeCounter>c__Iterator0", "a beat gives one charge back to the arcana whose clock it is, whoever takes it" },
        };

        private static IEnumerable<TypeDefinition> Inner(TypeDefinition type) => type.NestedTypes.SelectMany(one => new[] { one }.Concat(Inner(one)));

        // CheckInterval(<field>, consume): the field is loaded two instructions before the call.
        private static bool AsksAnothers(TypeDefinition steps, MethodDefinition method)
        {
            var code = method.Body.Instructions;
            for (int i = 2; i < code.Count; i++)
                if (code[i].Operand is MethodReference called && called.Name == "CheckInterval" && called.DeclaringType.Name == "ChaosStopwatch"
                    && !(code[i - 2].Operand is FieldReference field && field.DeclaringType.FullName == steps.FullName)) return true;
            return false;
        }

        internal static List<string> Faults(IEnumerable<MethodBase> patched, string managed)
        {
            var faults = new List<string>();
            var found = new HashSet<string>();
            int all = 0;
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (var steps in game.Types.SelectMany(one => Inner(one)).Where(one => one.Name.Contains("c__Iterator")))
            {
                var next = steps.Methods.SingleOrDefault(one => one.Name == "MoveNext" && one.HasBody);
                if (next == null) continue;
                all++;
                if (AsksAnothers(steps, next)) found.Add(steps.FullName);
            }
            foreach (string one in found.Where(one => !KeptApart.ContainsKey(one) && !Left.ContainsKey(one)))
                faults.Add($"{one} takes the beats of a clock that is not its own: two of them at once share it, on each screen otherwise. Keep them apart as StormTurns does, or say in tools/PatchCheck/SharedClocks.cs why there are never two");
            foreach (string one in KeptApart.Keys.Concat(Left.Keys).Where(one => !found.Contains(one))) faults.Add($"{one} shares no clock any more: take it out of tools/PatchCheck/SharedClocks.cs");
            var watched = new HashSet<string>(patched.Where(one => one.Name == "MoveNext" && Harmony.GetPatchInfo(one) is Patches its
                && its.Prefixes.Any(patch => KeptApart.Values.Contains(patch.PatchMethod.DeclaringType!.Name))).Select(one => one.DeclaringType!.FullName!.Replace('+', '/')));
            faults.AddRange(KeptApart.Where(one => !watched.Contains(one.Key)).Select(one => $"{one.Key}: {one.Value} has no prefix on its steps"));
            if (all == 0) faults.Add("no coroutine of the game was found: tools/PatchCheck/SharedClocks.cs looks for the wrong thing");
            Console.WriteLine($"{all} coroutines of the game: {found.Count} take the beats of a clock that is not their own, {KeptApart.Count} kept apart, {Left.Count} left with a reason");
            return faults;
        }
    }
}

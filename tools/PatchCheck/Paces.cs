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
    // A state of an enemy or wizard that gives its body's pictures another pace, and does not take it back as it ends: whoever is out of it early, as by the host's word on a guest, keeps the pace, on that
    // screen only (the air boss's second laugh, O1303). So each such state takes it back in its own OnExit, or the mod has a patch there.
    internal static class Paces
    {
        internal static List<string> Faults(IEnumerable<MethodBase> patched, string managed)
        {
            var states = Setters(Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll")));
            var ends = new HashSet<string>(patched.Where(method => method.Name == "OnExit" && Harmony.GetPatchInfo(method).Postfixes.Any(patch => patch.PatchMethod.DeclaringType?.Name == "EntrancePace"))
                .Select(method => method.DeclaringType!.Name));
            return Compare(states, ends);
        }

        // Of each state with a method that sets the pace of its owner's body: whether its own OnExit does too.
        private static Dictionary<string, bool> Setters(ModuleDefinition game) => game.GetTypes().Where(IsState).Where(type => type.Methods.Any(SetsPace))
            .ToDictionary(type => type.Name, type => type.Methods.Any(method => method.Name == "OnExit" && SetsPace(method)));

        private static bool IsState(TypeDefinition type)
        {
            for (var up = type.BaseType; up != null; up = up.Resolve()?.BaseType)
            {
                if (up.Name == "State`1") return true;
                if (up.Scope is AssemblyNameReference) return false; // Unity's
            }
            return false;
        }

        // entity.anim.speed = a number that is written there
        private static bool SetsPace(MethodDefinition method) => method.HasBody && method.Body.Instructions.Any(step => step.Operand is MethodReference set && set.Name == "set_speed" && set.DeclaringType.Name == "Animator"
            && step.Previous?.Previous?.Operand is FieldReference field && field.Name == "anim" && field.DeclaringType.Name == "Entity");

        internal static List<string> Compare(Dictionary<string, bool> states, ICollection<string> mended)
        {
            if (states.Count == 0) return new List<string> { "no state of the game sets the pace of its body: tools/PatchCheck/Paces.cs looks for the wrong thing" };
            var faults = states.Where(one => !one.Value && !mended.Contains(one.Key)).OrderBy(one => one.Key, StringComparer.Ordinal)
                .Select(one => $"{one.Key} gives its body's pictures another pace and keeps it if it ends early: take it back in EntrancePace").ToList();
            faults.AddRange(mended.Where(one => !states.TryGetValue(one, out bool itself) || itself).Select(one => $"EntrancePace takes back a pace that {one} does not leave behind"));
            return faults;
        }

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var states = new Dictionary<string, bool> { { "Laugh", false }, { "Rest", true } };
            if (Compare(states, new[] { "Laugh" }).Count != 0) return "that the mod or the game takes the pace back";
            if (Compare(states, new string[0]).Count != 1) return "a state that leaves its body another pace";
            return Compare(states, new[] { "Laugh", "Rest" }).Count == 1 ? null : "a pace that is taken back twice";
        }
    }
}

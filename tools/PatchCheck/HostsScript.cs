using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Play() of a scenario is the host's script: a guest never runs it. Whatever listens to the game (a patch, an event, a stage of the pump) and is put on there is
    // missing on the guest, and what it counts stays 0: ice-decoy-versus 2026-12-29_16-43-42 said that a guest had not heard a blow that it had played. So such a line
    // belongs into the constructor, or here with the reason why the host alone is meant.
    internal static class HostsScript
    {
        private static readonly Dictionary<string, string> HostOnly = new Dictionary<string, string>
        {
            { "BothAtOnceProof", "it counts what the host drops, and whom the host's things meet" },
        };

        internal static List<string> Faults(string dll)
        {
            var mod = Opened.Of(dll);
            {
                var scripts = mod.GetTypes().Where(type => type.Name.StartsWith("<Play>") && type.DeclaringType != null).ToList();
                if (scripts.Count == 0) return new List<string>(); // the players' build has no tests
                return Compare(scripts.Where(Listens).Select(type => type.DeclaringType.Name).Distinct().ToList(), HostOnly);
            }
        }

        private static bool Listens(TypeDefinition script) =>
            script.Methods.Where(one => one.Name == "MoveNext" && one.HasBody).SelectMany(one => one.Body.Instructions).Any(step =>
                step.Operand is MethodReference called && Listens(called.DeclaringType.FullName, called.Name)
                || step.OpCode.Code == Code.Stsfld && step.Operand is FieldReference field && field.DeclaringType.FullName == "UnityEngine.Camera");

        private static bool Listens(string type, string method) =>
            type == "HarmonyLib.Harmony" && method == "Patch" || type == "WolMultiplayer.Pump" && method == "Add" || method.StartsWith("add_");

        private static List<string> Compare(List<string> found, Dictionary<string, string> hostOnly) =>
            found.Where(one => !hostOnly.ContainsKey(one)).Select(one => $"{one}.Play listens to something of the game, and no guest runs Play: do it in the constructor, or give the reason in tools/PatchCheck/HostsScript.cs")
                .Concat(hostOnly.Keys.Where(one => !found.Contains(one)).Select(one => $"{one}.Play listens to nothing: take it off the list in tools/PatchCheck/HostsScript.cs")).ToList();

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var list = new Dictionary<string, string> { { "A", "it counts what the host drops" } };
            if (Compare(new List<string> { "A" }, list).Count != 0) return "that a reason is enough";
            if (Compare(new List<string> { "A", "B" }, list).Count != 1) return "a script of the host that listens for the guest";
            if (Compare(new List<string>(), list).Count != 1) return "a reason for a script that listens to nothing";
            return Listens("HarmonyLib.Harmony", "Patch") && Listens("WolMultiplayer.Pump", "Add") && !Listens("WolMultiplayer.Pump", "Remove") ? null : "a patch or a stage put on in a script";
        }
    }
}

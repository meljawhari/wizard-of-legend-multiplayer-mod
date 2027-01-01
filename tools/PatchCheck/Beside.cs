using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // What an attack makes lies beside whoever made it, under the same parent. A thing of an enemy has the room for a parent, a thing of a wizard often none: whoever looks for
    // something under the parent finds nothing there, and says nothing. The beams of a wizard's water minion were never put where the host's were (helpers-4
    // 2026-12-29_18-16-13, 87.3 s). So a method that asks for a parent and then for all of a kind under that needs a reason here.
    internal static class Beside
    {
        private const string Parent = "UnityEngine.Transform.get_parent";

        // method, why it finds them all the same
        private static readonly Dictionary<string, string> Fine = new Dictionary<string, string>();

        internal static List<string> Faults(string dll)
        {
            var found = new List<string>();
            bool sees = false;
            var mod = Opened.Of(dll);
            foreach (var method in mod.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody))
            {
                var calls = method.Body.Instructions.Select(step => step.Operand).OfType<MethodReference>().Select(called => called.DeclaringType.FullName + "." + called.Name).ToList();
                sees |= calls.Contains(Parent);
                if (LooksUnderParent(calls) && !method.DeclaringType.FullName.Contains(".AutoTest.")) found.Add($"{method.DeclaringType.FullName}.{method.Name}");
            }
            var faults = found.Where(name => !Fine.ContainsKey(name))
                .Select(name => $"{name} looks for things under the parent of another, and what belongs to a wizard often has none: ask each thing whose it is, or give the reason in tools/PatchCheck/Beside.cs").ToList();
            faults.AddRange(Fine.Keys.Where(name => !found.Contains(name)).Select(name => $"{name} looks under no parent: take it out of tools/PatchCheck/Beside.cs"));
            if (!sees) faults.Add("no method asks for a parent: tools/PatchCheck/Beside.cs looks for the wrong thing");
            return faults;
        }

        /// <summary>null, or what it does not tell apart.</summary>
        internal static string? FindsFaults()
        {
            const string All = "UnityEngine.Component.GetComponentsInChildren";
            if (!LooksUnderParent(new[] { Parent, All })) return "things that are looked for under the parent of another";
            if (LooksUnderParent(new[] { All })) return "that things were looked for under the thing itself";
            return LooksUnderParent(new[] { Parent, "UnityEngine.Component.get_transform", All }) ? "that something else was asked after the parent" : null;
        }

        // One right after the other. Menus ask for a parent and for all of a kind too, under something else.
        private static bool LooksUnderParent(IList<string> calls) =>
            Enumerable.Range(1, calls.Count).Any(i => i < calls.Count && calls[i - 1] == Parent && calls[i].EndsWith(".GetComponentsInChildren", System.StringComparison.Ordinal));
    }
}

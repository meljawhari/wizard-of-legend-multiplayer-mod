using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A feature's hook with other parameters than ModFeatures calls it with is left out in the game, with one line in the log. HostsWord.Init had none, so the time of the last news was never
    // noted: the builds were clean, this program too, and the rehearsal was red for a reason that looked like the repair's (arcana-meets-1+steps 2026-12-30_19-00-06). Check.BindFeatures does it
    // for Patch and PatchParts only, as it runs those. Here every hook that DiscoverAndInit binds is compared, and none is called. Which there are is read in its code, so a new one is in it.
    internal static class Hooked
    {
        private const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        internal static IEnumerable<string> Faults(Assembly mod, string dll)
        {
            var features = mod.GetType("WolMultiplayer.ModFeatures", true);
            var marked = mod.GetType("WolMultiplayer.ModFeatureAttribute", true);
            var matches = features.GetMethod("SignatureMatches", All) ?? throw new MissingMethodException("ModFeatures", "SignatureMatches");
            bool Fits(MethodInfo have, MethodInfo want) => (bool)matches.Invoke(null, new object[] { have, want })!;

            var hooks = new Dictionary<string, MethodInfo>();
            var steps = Opened.Of(dll).GetType("WolMultiplayer.ModFeatures").Methods.Single(m => m.Name == "DiscoverAndInit").Body.Instructions;
            foreach (var call in steps.Where(step => step.Operand is GenericInstanceMethod { Name: "Bind" }))
            {
                // Bind(type, "Init", _init)
                if (call.Previous?.Operand is not FieldReference list || call.Previous.Previous?.Operand is not string name)
                    return new[] { "ModFeatures.DiscoverAndInit binds a hook in a way that tools/PatchCheck/Hooked.cs cannot read" };
                var hook = features.GetField(list.Name, All)!.FieldType.GetGenericArguments()[0]; // List<Hook<T>>
                hooks[name] = hook.GetGenericArguments()[0].GetMethod("Invoke")!;
            }
            if (!hooks.ContainsKey("Init") || !hooks.ContainsKey("Patch")) return new[] { "tools/PatchCheck/Hooked.cs finds no hooks in ModFeatures.DiscoverAndInit" };
            if (FindsFaults(hooks, Fits) is string blind) return new[] { "tools/PatchCheck/Hooked.cs does not notice " + blind };
            return HarmonyLib.AccessTools.GetTypesFromAssembly(mod).Where(type => type.IsDefined(marked, false)).SelectMany(type => Wrong(type, hooks, Fits)).ToList();
        }

        private static IEnumerable<string> Wrong(Type type, Dictionary<string, MethodInfo> hooks, Func<MethodInfo, MethodInfo, bool> fits)
        {
            foreach (var hook in hooks)
            {
                // As ModFeatures looks: static ones only. Two of one name stop it there with an exception.
                var there = type.GetMethods(All & ~BindingFlags.Instance).Where(method => method.Name == hook.Key).ToList();
                string wants = $"({string.Join(", ", hook.Value.GetParameters().Select(p => p.ParameterType.Name).ToArray())})";
                if (there.Count > 1) yield return $"{type.Name} has {there.Count} methods {hook.Key}: ModFeatures cannot tell which one is the hook {hook.Key}{wants}";
                else if (there.Count == 1 && !fits(there[0], hook.Value)) yield return $"{type.Name}.{hook.Key} has the wrong signature, so the game never calls it: ModFeatures wants {hook.Value.ReturnType.Name} {hook.Key}{wants}";
            }
        }

        /// <summary>null, or what this check would not notice.</summary>
        private static string? FindsFaults(Dictionary<string, MethodInfo> hooks, Func<MethodInfo, MethodInfo, bool> fits)
        {
            if (Wrong(typeof(Right), hooks, fits).Any()) return "that a right Init is right";
            if (Wrong(typeof(WithoutParameter), hooks, fits).Count() != 1) return "an Init without its parameter";
            if (Wrong(typeof(WithAnother), hooks, fits).Count() != 1) return "a hook with another parameter";
            return Wrong(typeof(Twice), hooks, fits).Count() == 1 ? null : "two methods of a hook's name";
        }

        // Read only, never called.
        private static class Right
        {
            private static void Init(BepInEx.Configuration.ConfigFile cfg) { }
            private static void OnSessionEnd() { }
        }

        private static class WithoutParameter
        {
            private static void Init() { }
        }

        private static class WithAnother
        {
            private static void OnPeerLeft(string slot) { }
        }

        private static class Twice
        {
            private static void Init(BepInEx.Configuration.ConfigFile cfg) { }
            private static void Init(int number) { }
        }
    }
}

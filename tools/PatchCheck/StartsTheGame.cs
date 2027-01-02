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
    // AccessTools.StaticFieldRefAccess runs the static constructor of the class that it looks into. A field of a class of the mod that is set by it does so as the mod starts, and
    // LootManager's makes relics, which load their prefabs before the game has opened its bundle: it threw, and as a class is started only once, no loot was left in that
    // game (group-balance 2027-01-01_19-09-43). So none in a static constructor if the game's class loads something in its own. Get it in a nested class with a static constructor
    // written out: that one starts as it is first used, and not before (GroupBalance.Purse).
    //
    // A patch does the same: Harmony asks where the method lies, and that runs the static constructor of its class (group-balance 2027-01-01_19-26-06, a hook of the test itself on
    // LootManager.DropGold). So no patch on such a class as the mod starts: not in Init, in a static constructor, by attribute, or in the constructor of a scenario, which is made while the
    // test's save is laid out. The mod's own go into Patch of a feature or into Plugin.ListDeferredPatches, a test's into Play after its first load (BothAtOnceProof).
    internal static class StartsTheGame
    {
        private const int Deepest = 6;

        internal static List<string> Faults(Assembly mod, string managed)
        {
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            var faults = new List<string>();
            int looked = 0;
            foreach (var type in Opened.Of(mod.Location).GetTypes())
            {
                var start = type.Methods.FirstOrDefault(m => m.IsConstructor && m.IsStatic && m.HasBody);
                if (start == null || type.IsNested && !type.IsBeforeFieldInit) continue;
                TypeReference? last = null;
                foreach (var line in start.Body.Instructions)
                {
                    if (line.OpCode == OpCodes.Ldtoken && line.Operand is TypeReference named) last = named;
                    if (!(line.Operand is MethodReference called) || called.Name != "StaticFieldRefAccess") continue;
                    looked++;
                    var of = last == null ? null : game.GetType(last.FullName);
                    string? loads = of == null ? null : Loads(of.Methods.FirstOrDefault(m => m.IsConstructor && m.IsStatic && m.HasBody), new HashSet<MethodDefinition>(), Deepest);
                    if (loads != null)
                        faults.Add($"{type.FullName} looks into {of!.Name} as it starts, whose static constructor loads something ({loads}) that is not there yet: tools/PatchCheck/StartsTheGame.cs says how else");
                }
            }
            if (looked == 0) faults.Add("no class of the mod looks into a static field as it starts: tools/PatchCheck/StartsTheGame.cs no longer finds them");
            Console.WriteLine($"{looked} static fields of the game are looked up as a class of the mod starts, {faults.Count} of them too early");
            faults.AddRange(Patches(mod, game));
            return faults;
        }

        private static List<string> Patches(Assembly mod, ModuleDefinition game)
        {
            var faults = new List<string>();
            var known = new Dictionary<string, string?>();
            string? LoadsAsItStarts(string type)
            {
                if (known.TryGetValue(type, out string? way)) return way;
                var start = game.GetType(type.Replace('+', '/'))?.Methods.FirstOrDefault(m => m.IsConstructor && m.IsStatic && m.HasBody);
                return known[type] = Loads(start, new HashSet<MethodDefinition>(), Deepest);
            }
            void Look(string where, string type, string what)
            {
                if (LoadsAsItStarts(type) is string loads)
                    faults.Add($"{where} patches {what} as the mod starts, whose class loads something in its static constructor ({loads}) that is not there yet: tools/PatchCheck/StartsTheGame.cs says where else");
            }

            var types = Opened.Of(mod.Location).GetTypes().ToList();
            var early = new HashSet<MethodDefinition>();
            foreach (var type in types)
                foreach (var method in type.Methods.Where(m => m.HasBody))
                    if (method.IsConstructor && (method.IsStatic || IsScenario(type)) || method.Name == "Awake" && type.Name == "Plugin" || method.Name == "Init" && method.IsStatic)
                        Reach(method, early);
            var names = new HashSet<string>(early.Select(Lookups.NameOf));
            int calls = 0, marks = 0;
            foreach (var one in Direct.Read(mod, File.ReadAllBytes(mod.Location), type => true, out _))
            {
                // "helper for caller": the caller says when
                string where = one.Where.Substring(one.Where.LastIndexOf(" for ", StringComparison.Ordinal) is int at && at >= 0 ? at + 5 : 0);
                if (!names.Contains(where) || one.Original?.DeclaringType == null) continue;
                calls++;
                Look(where, one.Original.DeclaringType.FullName, one.Original.DeclaringType.Name + "." + one.Original.Name);
            }
            const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            foreach (var type in mod.GetTypes())
                foreach (var target in HarmonyMethodExtensions.GetFromType(type).Concat(type.GetMethods(All).SelectMany(HarmonyMethodExtensions.GetFromMethod)).Select(mark => mark.declaringType)
                             .Where(one => one != null).Distinct())
                {
                    marks++;
                    Look(type.Name, target.FullName!, target.Name);
                }
            // by call only tests do it so early: the players' build has none, and that is right
            if (calls == 0 && Builds.IsForTests(mod) || marks == 0) faults.Add($"{calls} patches by call and {marks} by attribute as the mod starts: tools/PatchCheck/StartsTheGame.cs no longer finds them");
            Console.WriteLine($"{calls} patches are put on by call and {marks} by attribute as the mod or a scenario starts, {faults.Count} of them too early");
            return faults;
        }

        private static bool IsScenario(TypeDefinition? type)
        {
            for (; type != null; type = type.BaseType as TypeDefinition) // one of the mod itself
                if (type.Interfaces.Any(one => one.InterfaceType.Name == "IAutoTestScenario")) return true;
            return false;
        }

        // All that it calls in the mod itself. What it only names for later (a lambda, a coroutine's steps) is not called yet.
        private static void Reach(MethodDefinition method, HashSet<MethodDefinition> reached)
        {
            if (!method.HasBody || !reached.Add(method)) return;
            foreach (var line in method.Body.Instructions)
                if (line.OpCode.FlowControl == FlowControl.Call && line.Operand is MethodReference called && called.DeclaringType.Scope == method.DeclaringType.Scope && called.Resolve() is { } next)
                    Reach(next, reached);
        }

        // The way from there to what loads, or null.
        private static string? Loads(MethodDefinition? method, HashSet<MethodDefinition> seen, int deeper)
        {
            if (method == null || !method.HasBody || !seen.Add(method)) return null;
            foreach (var line in method.Body.Instructions)
            {
                if (!(line.Operand is MethodReference called)) continue;
                string owner = called.DeclaringType.Name;
                if (owner == "ChaosBundle" && called.Name.StartsWith("Get", StringComparison.Ordinal) || owner == "Resources" && called.Name.StartsWith("Load", StringComparison.Ordinal))
                    return $"{method.DeclaringType.Name}.{method.Name}";
                if (deeper > 0 && called.DeclaringType.Scope == method.DeclaringType.Scope && Loads(called.Resolve(), seen, deeper - 1) is string way) return way;
            }
            return null;
        }
    }
}

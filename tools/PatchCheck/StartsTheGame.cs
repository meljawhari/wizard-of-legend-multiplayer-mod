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
        // Since the mod reaches the game's private members directly (O1333) the same happens without a lookup: a line that reads or writes a static field of LootManager runs that class's static
        // constructor, and the old Mono does it as it compiles the method, so also where the line stands behind a return. So both ways are looked for, in all that runs as the mod starts: a static
        // constructor, Awake of the plugin, Init of a feature, the constructor of a scenario, and what they call.
        private const int Deepest = 6;

        internal static List<string> Faults(Assembly mod, string managed)
        {
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            var faults = TooSoon(Opened.Of(mod.Location), game, out int looked, out int methods);
            // the self-test below says whether it still sees both ways; here, whether it still looks at the mod
            if (methods < FewestMethods) faults.Add($"only {methods} methods run as the mod starts: tools/PatchCheck/StartsTheGame.cs no longer finds them");
            Console.WriteLine($"{looked} times what is static in the game is touched by the {methods} methods that run as the mod starts, {faults.Count} of them too early");
            faults.AddRange(Patches(mod, game));
            return faults;
        }

        private const int FewestMethods = 200;

        private static List<string> TooSoon(ModuleDefinition mod, ModuleDefinition game, out int looked, out int methods)
        {
            var faults = new List<string>();
            var early = new HashSet<MethodDefinition>();
            foreach (var type in mod.GetTypes())
                foreach (var method in type.Methods.Where(m => m.HasBody))
                    if (method.IsConstructor && method.IsStatic ? !StartsLater(type) : IsEarly(type, method)) Reach(method, early, true);
            looked = 0;
            methods = early.Count;
            foreach (var method in early)
                foreach (var one in Touches(method, game))
                {
                    looked++;
                    var start = one.Key.Methods.FirstOrDefault(m => m.IsConstructor && m.IsStatic && m.HasBody);
                    string? loads = Loads(start, new HashSet<MethodDefinition>(), Deepest) ?? Loads(one.Value, new HashSet<MethodDefinition>(), Deepest);
                    string fault = $"{Lookups.NameOf(method)} looks into {one.Key.Name} as the mod starts, whose static constructor, or what is called there, loads something ({loads}) that is not there yet: tools/PatchCheck/StartsTheGame.cs says how else";
                    if (loads != null && !faults.Contains(fault)) faults.Add(fault);
                }
            return faults;
        }

        // A nested class with a static constructor written out starts as it is first used, and not before.
        private static bool StartsLater(TypeDefinition type) => type.IsNested && !type.IsBeforeFieldInit;

        private static bool IsEarly(TypeDefinition type, MethodDefinition method) =>
            method.IsConstructor && !method.IsStatic && IsScenario(type) || method.Name == "Awake" && type.Name == "Plugin" || method.Name == "Init" && method.IsStatic;

        /// <summary>The classes of the game whose static constructor runs by this method, by name or directly, and the method of theirs that it calls, if it calls one.</summary>
        private static IEnumerable<KeyValuePair<TypeDefinition, MethodDefinition?>> Touches(MethodDefinition method, ModuleDefinition game)
        {
            TypeDefinition? Of(TypeReference? type) => type == null || type is GenericParameter ? null : game.GetType(type.GetElementType().FullName);
            KeyValuePair<TypeDefinition, MethodDefinition?> Pair(TypeDefinition of, MethodDefinition? called) => new KeyValuePair<TypeDefinition, MethodDefinition?>(of, called);
            TypeReference? last = null;
            string? name = null;
            foreach (var line in method.Body.Instructions)
            {
                if (line.OpCode == OpCodes.Ldtoken && line.Operand is TypeReference token) last = token;
                else if (line.OpCode == OpCodes.Ldstr) name = (string)line.Operand;
                else if ((line.OpCode == OpCodes.Ldsfld || line.OpCode == OpCodes.Ldsflda || line.OpCode == OpCodes.Stsfld) && line.Operand is FieldReference field && Of(field.DeclaringType) is { } its) yield return Pair(its, null);
                else if (line.Operand is MethodReference called && line.OpCode.FlowControl == FlowControl.Call)
                {
                    if (called.Name == "StaticFieldRefAccess")
                    {
                        // <class, field>("name"), or <field>(typeof(class), "name")
                        var by = called is GenericInstanceMethod { GenericArguments: { Count: 2 } } two ? two.GenericArguments[0] : last;
                        if (Of(by) is { } named) yield return Pair(named, null);
                    }
                    else if (called.DeclaringType.Name == "RuntimeHelpers" && called.Name == "RunClassConstructor")
                    {
                        if (Of(last) is { } run) yield return Pair(run, null);
                    }
                    else if (called.Name is "GetValue" or "SetValue" && called.DeclaringType.Name == "FieldInfo" || called.Name == "Invoke" && called.DeclaringType.Name is "MethodBase" or "MethodInfo")
                    {
                        // what was looked up last: typeof(class), "name". A field of each object starts nothing.
                        var asked = Of(last);
                        if (asked != null && (asked.Fields.Any(one => one.Name == name && one.IsStatic && !one.HasConstant) || asked.Methods.Any(one => one.Name == name)))
                            yield return Pair(asked, asked.Methods.FirstOrDefault(one => one.Name == name));
                    }
                    else if ((!called.HasThis || line.OpCode == OpCodes.Newobj) && Of(called.DeclaringType) is { } maker)
                        yield return Pair(maker, maker.Methods.FirstOrDefault(one => one.FullName == called.GetElementMethod().FullName));
                }
            }
        }

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var own = Opened.Of(typeof(StartsTheGame).Assembly.Location);
            var faults = TooSoon(own, own, out _, out _);
            foreach (string wrong in new[] { nameof(ByName), nameof(ByItsType), nameof(ByValue), nameof(AtOnce), nameof(Writing), nameof(BehindAReturn), nameof(ByACall), nameof(Making), nameof(TheOther) })
                if (faults.Count(fault => fault.StartsWith(wrong + ".", StringComparison.Ordinal)) != 1) return "a class that looks into the game too early: " + wrong;
            foreach (string right in new[] { nameof(OnlyNames), nameof(OfTheHarmless), nameof(Later), nameof(NotAsItStarts) })
                if (faults.Any(fault => fault.StartsWith(right + ".", StringComparison.Ordinal))) return "that a class may do that as it starts: " + right;
            return null;
        }

        // For FindsFaults. None of them is ever run.
        private static class ChaosBundle { internal static object Get(string name) => name; }

        private sealed class Loading
        {
            internal static object Relic = ChaosBundle.Get("relic");
            internal int Plain = 1;
            internal static int Calls() => 1;
        }

        private static class Harmless { internal static object Plain = new object(); }

        private static class ByName { internal static readonly AccessTools.FieldRef<object> Its = AccessTools.StaticFieldRefAccess<object>(AccessTools.Field(typeof(Loading), nameof(Loading.Relic))); }
        private static class ByItsType { internal static readonly object Its = AccessTools.StaticFieldRefAccess<Loading, object>(nameof(Loading.Relic)); }
        private static class ByValue { internal static readonly object Its = AccessTools.Field(typeof(Loading), nameof(Loading.Relic)).GetValue(null); }
        private static class AtOnce { internal static readonly object Its = Loading.Relic; }
        private static class Writing { internal static void Init() => Loading.Relic = ""; }
        private static class BehindAReturn
        {
            internal static void Init()
            {
                if (Environment.TickCount > 0) return;
                Console.Write(Loading.Relic);
            }
        }
        private static class ByACall { internal static readonly int Its = Loading.Calls(); }
        private static class Making { internal static readonly object Its = new Loading(); }
        private static class OnlyNames { internal static readonly object Its = AccessTools.Field(typeof(Loading), nameof(Loading.Plain)), Too = AccessTools.Field(typeof(Loading), nameof(Loading.Relic)); }
        private static class OfTheHarmless { internal static readonly object Its = Harmless.Plain; }
        private static class NotAsItStarts { internal static object Shows() => Loading.Relic; }
        private static class Later
        {
            internal static readonly object Its;
            static Later() { Its = Loading.Relic; }
        }
        private static class TheOther
        {
            internal static readonly object Its;
            static TheOther() { Its = Loading.Relic; }
        }
        private static class UsesTheLater { internal static void Init() => Console.Write(TheOther.Its); }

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
                    if (method.IsConstructor && method.IsStatic || IsEarly(type, method))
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
        /// <param name="starts">And the static constructor written out of a nested class that it uses, which runs then.</param>
        private static void Reach(MethodDefinition method, HashSet<MethodDefinition> reached, bool starts = false)
        {
            if (!method.HasBody || !reached.Add(method)) return;
            foreach (var line in method.Body.Instructions)
            {
                if (starts && line.Operand is MemberReference used && !(used is TypeReference) && line.OpCode != OpCodes.Ldtoken && line.OpCode != OpCodes.Ldftn && used.DeclaringType is TypeDefinition nested && StartsLater(nested))
                    foreach (var first in nested.Methods.Where(m => m.IsConstructor && m.IsStatic && m.HasBody)) Reach(first, reached, true);
                if (line.OpCode.FlowControl == FlowControl.Call && line.Operand is MethodReference called && called.DeclaringType.Scope == method.DeclaringType.Scope && called.Resolve() is { } next)
                    Reach(next, reached, starts);
            }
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

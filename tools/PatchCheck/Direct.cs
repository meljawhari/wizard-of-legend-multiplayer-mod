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
    // A scenario puts its own patches on as it plays: Check.cs runs the patches of the mod, but never came by these, and a wrong one showed only in the game. So each
    // call of Harmony.Patch is read out of the code. What it names is worked out from constants, locals and static fields that are set once, and helpers such as Own(name).
    // Then the patch is put on here too. A call that takes its method from a list is in Open.
    internal static class Direct
    {
        // Class.Method and how many of its calls neither run here nor can be read. The number may not grow: a new one is written so that it can be read, or is added here.
        private static readonly Dictionary<string, int> Open = new Dictionary<string, int>
        {
            { "AttackMeetsProof..ctor", 9 }, // its tables of cases, and patches that depend on the state
            { "BossSpeechProof..ctor", 1 }, // the step of a coroutine, looked for
            { "CaughtProof.StartListening", 1 }, // the same
            { "EndingRun..ctor", 1 }, // the same
            { "FallenPressProof..ctor", 1 }, // every Emit of EmoteEmitter
            { "CutPlaceProof.Watch", 1 }, // the arcana in the table of DashEndPlace
            { "LandingCutProof.HoldThem", 1 }, // the methods in the table of LateStrikes
            { "LastShotsProof..ctor", 1 }, // two lists together
            { "LeapStrikeProof..ctor", 2 }, // its table of landings
            { "RefusedSweepProof.WatchStanding", 1 }, // where there is one
            { "RelicChanceProof.Begin", 1 }, // Start or Initialize
            { "RunPeopleProof..ctor", 1 }, // every Emit of EmoteEmitter
            { "SpikeTurnedProof..ctor", 1 }, // every form of NetManager.SwingTold
            { "StepsCutProof..ctor", 1 }, // the steps in the table of StepShots
        };

        private static readonly string[] Kinds = { "", "prefix", "postfix", "transpiler", "finalizer", "ilmanipulator" }; // the arguments of Harmony.Patch

        internal sealed class Found
        {
            public string Where = "";
            public MethodBase? Original;
            public readonly List<KeyValuePair<string, MethodInfo>> Patches = new List<KeyValuePair<string, MethodInfo>>(); // prefix, postfix, transpiler, finalizer
        }

        /// <param name="ran">The methods whose calls were made here: what they patched is there.</param>
        internal static List<string> Faults(Harmony harmony, Assembly mod, string dll, HashSet<string> ran)
        {
            var faults = new List<string>();
            var all = Read(mod, File.ReadAllBytes(dll), type => true, out var open);
            int those = open.RemoveAll(ran.Contains);
            int added = 0;
            foreach (var one in all)
            {
                var info = Harmony.GetPatchInfo(one.Original);
                var there = info == null ? new List<MethodInfo>() : info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers).Concat(info.Finalizers).Select(patch => patch.PatchMethod).ToList();
                foreach (var patch in one.Patches.Where(patch => !there.Contains(patch.Value)))
                {
                    var wrong = patch.Key == "transpiler" ? new List<string>() : Fits.Faults(one.Original!, patch.Value, patch.Key == "postfix");
                    faults.AddRange(wrong.Select(fault => $"{one.Where}: {Name(patch.Value)} on {Name(one.Original!)}: {fault}"));
                    if (wrong.Count > 0) continue; // it would stay there and fail the next one
                    added++;
                    try
                    {
                        HarmonyMethod? As(string kind) => patch.Key == kind ? new HarmonyMethod(patch.Value) : null;
                        harmony.Patch(one.Original, As("prefix"), As("postfix"), As("transpiler"), As("finalizer"), null);
                    }
                    catch (Exception e)
                    {
                        while (e.InnerException != null) e = e.InnerException;
                        faults.Add($"{one.Where}: {Name(patch.Value)} on {Name(one.Original!)}: {e.GetType().Name}: {e.Message}");
                    }
                }
            }
            Console.WriteLine($"{all.Count} calls of Harmony.Patch read out of the code, {added} patches put on that only they have, {those} calls with a list ran here, {open.Count} others cannot be read");
            if (Environment.GetEnvironmentVariable("LOOKUPS") != null) foreach (string one in open) Console.WriteLine("  open: " + one);
            if (!Builds.IsForTests(mod)) return faults; // the players' build may have a short helper written into its caller, which the stack does not tell; the test build has them all
            foreach (var calls in open.GroupBy(one => one))
                if (!Open.TryGetValue(calls.Key, out int known) || known < calls.Count())
                    faults.Add($"{calls.Key}: {calls.Count()} calls of Harmony.Patch cannot be read, so nobody knows whether they fit. Name method and patch by constants, or add it in tools/PatchCheck/Direct.cs");
            faults.AddRange(Open.Where(row => open.Count(one => one == row.Key) < row.Value)
                .Select(row => $"Direct.cs: {row.Key} has fewer than {row.Value} such calls now"));
            return faults;
        }

        /// <summary>What does not fit among all that is patched by now.</summary>
        internal static IEnumerable<string> Unfit(IEnumerable<MethodBase> patched)
        {
            foreach (var original in patched)
            {
                var info = Harmony.GetPatchInfo(original);
                var others = info.Prefixes.Concat(info.Finalizers).Select(patch => patch.PatchMethod).ToList();
                var after = info.Postfixes.Select(patch => patch.PatchMethod).ToList();
                foreach (var patch in others.Concat(after))
                    foreach (string fault in Fits.Faults(original, patch, after.Contains(patch))) yield return $"{Name(patch)} on {Name(original)}: {fault}";
                foreach (string fault in Fits.States(others.Concat(after))) yield return $"{Name(original)}: {fault}";
            }
        }

        private static string Name(MethodBase method) => method.DeclaringType?.Name + "." + method.Name;

        internal static List<Found> Read(Assembly mod, byte[] dll, Func<TypeDefinition, bool> wanted, out List<string> open)
        {
            var found = new List<Found>();
            open = new List<string>();
            var methods = ModuleDefinition.ReadModule(new MemoryStream(dll)).GetTypes().Where(wanted).SelectMany(type => type.Methods).Where(one => one.HasBody).ToList();
            foreach (var method in methods)
                for (int i = 0; i < method.Body.Instructions.Count; i++)
                {
                    if (!(method.Body.Instructions[i].Operand is MethodReference { Name: "Patch", DeclaringType: { Name: "Harmony" } } called)) continue;
                    string where = Lookups.NameOf(method);
                    var arguments = Lookups.Arguments(method.Body.Instructions, i, called.Parameters.Count);
                    var all = arguments == null ? null : Each(new Reader(mod), where, method, arguments, null);
                    if (all == null && arguments != null && method.IsStatic && method.Parameters.Count > 0) all = Through(mod, methods, where, method, arguments);
                    if (all == null) open.Add(where);
                    else found.AddRange(all);
                }
            return found;
        }

        // A helper that hands on what it is called with: once for each of its callers.
        private static List<Found>? Through(Assembly mod, List<MethodDefinition> methods, string where, MethodDefinition helper, List<List<Instruction>> arguments)
        {
            var found = new List<Found>();
            foreach (var caller in methods)
                for (int i = 0; i < caller.Body.Instructions.Count; i++)
                {
                    if (caller.Body.Instructions[i].Operand != helper) continue;
                    var given = Lookups.Arguments(caller.Body.Instructions, i, helper.Parameters.Count)?.Select(argument => new Reader(mod).Value(caller, argument, null)).ToArray();
                    var some = given == null ? null : Each(new Reader(mod), where + " for " + Lookups.NameOf(caller), helper, arguments, given);
                    if (some == null) return null;
                    found.AddRange(some);
                }
            return found.Count == 0 ? null : found;
        }

        // One, or one for each element of the array that a loop goes through. null: it cannot be read.
        private static List<Found>? Each(Reader reader, string where, MethodDefinition method, List<List<Instruction>> arguments, object?[]? given)
        {
            var found = new List<Found>();
            for (reader.Pass = 0; reader.Pass == 0 || reader.Pass < reader.Passes; reader.Pass++)
            {
                var one = new Found { Where = where, Original = reader.Value(method, arguments[0], given) as MethodBase };
                if (one.Original == null) return null;
                for (int n = 1; n < arguments.Count; n++)
                {
                    object? value = reader.Value(method, arguments[n], given);
                    if (value is Lookups.Unknown) return null;
                    if (value is HarmonyMethod { method: { } patch }) one.Patches.Add(new KeyValuePair<string, MethodInfo>(Kinds[n], patch));
                }
                found.Add(one);
            }
            return found;
        }

        // Works out what an expression of the mod's code is, without running the mod: only AccessTools, HarmonyMethod and reflection are really called.
        private sealed class Reader
        {
            private static readonly string[] Called = { nameof(AccessTools), nameof(HarmonyMethod), "Type", "MethodInfo", "MethodBase", "PropertyInfo", "MemberInfo" };
            private readonly Assembly _mod;
            private int _depth;
            private object? _loopsOver; // the array of the loop

            internal int Pass, Passes; // which element is taken, and how many there are

            internal Reader(Assembly mod) => _mod = mod;

            internal object? Value(MethodDefinition method, List<Instruction> code, object?[]? given)
            {
                if (_depth > 20) return new Lookups.Unknown();
                _depth++;
                try { return Work(method, code.Where(line => line.OpCode.Code != Code.Nop).ToList(), given); }
                catch (Exception e) when (e is TargetInvocationException || e is ArgumentException) { return new Lookups.Unknown(); } // Lookups names what is wrong with it
                finally { _depth--; }
            }

            private object? Work(MethodDefinition method, List<Instruction> code, object?[]? given)
            {
                // new X { field = value }: the fields are not needed
                if (code.Count > 3 && code[code.Count - 1].OpCode.Code == Code.Stfld)
                {
                    int copied = code.FindIndex(line => line.OpCode.Code == Code.Dup);
                    if (copied > 0) code = code.Take(copied).ToList();
                }
                if (code.Count == 0) return new Lookups.Unknown();
                var last = code[code.Count - 1];
                if (code.Count == 1)
                {
                    if (last.Operand is FieldReference { Name: "EmptyTypes" }) return Type.EmptyTypes;
                    if (last.OpCode.Code == Code.Ldsfld && last.Operand is FieldDefinition field && Setter(field) is { } starts)
                        return Once(starts, line => line.OpCode.Code == Code.Stsfld && line.Operand == field, null);
                    if (Local(method, last, "ldloc") is { } local) return Kept(method, last, local, given);
                    if (last.OpCode.Name.StartsWith("ldc.i4", StringComparison.Ordinal))
                        return last.Operand is sbyte small ? small : last.Operand as int? ?? last.OpCode.Code - Code.Ldc_I4_0;
                }
                var constant = Lookups.Constant(_mod, method, code);
                if (constant is Lookups.Parameter own) return given == null ? new Lookups.Unknown() : given[own.Number];
                if (!(constant is Lookups.Unknown)) return constant;
                if (last.OpCode.Code == Code.Ldelem_Ref) return Element(method, code, given);
                if (last.OpCode.Code == Code.Stelem_Ref) return Listed(method, code, given);
                if (!(last.Operand is MethodReference called) || last.OpCode.FlowControl != FlowControl.Call) return new Lookups.Unknown();

                bool isMade = last.OpCode.Code == Code.Newobj;
                int count = called.Parameters.Count + (called.HasThis && !isMade ? 1 : 0);
                var arguments = Lookups.Arguments(code, code.Count - 1, count)?.Select(argument => Value(method, argument, given)).ToList();
                if (arguments == null || arguments.Any(value => value is Lookups.Unknown)) return new Lookups.Unknown();
                if (called is MethodDefinition { HasBody: true } helper)
                {
                    // Its last line: ret, after the value or after a local that a branch leads to.
                    var body = helper.Body.Instructions;
                    var end = body[body.Count - 1];
                    if (end.OpCode.Code != Code.Ret || body.Count(line => line.OpCode.Code == Code.Ret) != 1 || helper.HasThis) return new Lookups.Unknown();
                    var result = Lookups.Arguments(body, body.Count - 1, 1);
                    return result == null ? new Lookups.Unknown() : Value(helper, result[0], arguments.ToArray());
                }
                if (!Called.Contains(called.DeclaringType.Name)) return new Lookups.Unknown();
                var real = _mod.ManifestModule.ResolveMethod(called.MetadataToken.ToInt32());
                if (real is ConstructorInfo makes) return makes.Invoke(Typed(makes, arguments).ToArray());
                if (real.IsStatic) return real.Invoke(null, Typed(real, arguments).ToArray());
                object? it = arguments[0];
                return it == null ? new Lookups.Unknown() : real.Invoke(it, Typed(real, arguments.Skip(1).ToList()).ToArray());
            }

            // foreach (var x in new[] { a, b }): list[i]
            private object? Element(MethodDefinition method, List<Instruction> code, object?[]? given)
            {
                var list = Lookups.Arguments(code, code.Count - 1, 2)?[0];
                if (list == null || list.Count != 1 || !(Value(method, list, given) is Array all) || all.Length == 0) return new Lookups.Unknown();
                object? which = list[0].Operand as VariableDefinition ?? (object?)Local(method, list[0], "ldloc");
                if (which == null || _loopsOver != null && _loopsOver != which) return new Lookups.Unknown(); // two loops: not every pair is there
                _loopsOver = which;
                Passes = all.Length;
                return all.GetValue(Pass);
            }

            // new[] { a, b }: number, newarr, and for each: dup, number, value, stelem
            private object? Listed(MethodDefinition method, List<Instruction> code, object?[]? given)
            {
                var all = new List<object?>();
                int from = code.FindIndex(line => line.OpCode.Code == Code.Newarr) + 1;
                while (from > 0 && from < code.Count)
                {
                    int end = from, held = 0; // the element's own arrays store too
                    for (; end < code.Count; end++)
                    {
                        if (code[end].OpCode.Code == Code.Newarr) held++;
                        if (code[end].OpCode.Code == Code.Dup && end > from && held == 0) return new Lookups.Unknown();
                        if (code[end].OpCode.Code == Code.Stelem_Ref && Lookups.Arguments(code, end, 3)?[0] is { Count: 1 } onto && onto[0] == code[from]) break;
                    }
                    if (end == code.Count) return new Lookups.Unknown();
                    object? value = Value(method, code.Skip(from + 2).Take(end - from - 2).ToList(), given);
                    if (value is Lookups.Unknown) return value;
                    all.Add(value);
                    from = end + 1;
                }
                return all.Count == 0 ? new Lookups.Unknown() : all.ToArray();
            }

            // A number of the code for a bool or an enum.
            private static IEnumerable<object?> Typed(MethodBase called, List<object?> values) => called.GetParameters().Select((asked, i) =>
                values[i] is int number && asked.ParameterType.IsEnum ? Enum.ToObject(asked.ParameterType, number)
                : values[i] is int yes && asked.ParameterType == typeof(bool) ? yes != 0 : values[i]);

            private object? Once(MethodDefinition method, Func<Instruction, bool> sets, object?[]? given)
            {
                var code = method.Body.Instructions;
                var places = Enumerable.Range(0, code.Count).Where(i => sets(code[i])).ToList();
                var set = places.Count == 1 ? Lookups.Arguments(code, places[0], 1) : null;
                return set == null ? new Lookups.Unknown() : Value(method, set[0], given);
            }

            // What a local holds at this place: the last store above it, if every way to the place comes by that store. The players' build uses one local for several.
            private object? Kept(MethodDefinition method, Instruction use, VariableDefinition local, object?[]? given)
            {
                var code = method.Body.Instructions;
                int at = code.IndexOf(use);
                var stores = Enumerable.Range(0, code.Count).Where(i => Local(method, code[i], "stloc") == local).ToList();
                int store = stores.LastOrDefault(i => i < at);
                if (at < 0 || !stores.Contains(store)) return new Lookups.Unknown();
                for (int from = 0; from < code.Count; from++)
                    foreach (var target in code[from].Operand is Instruction one ? new[] { one } : code[from].Operand as Instruction[] ?? new Instruction[0])
                    {
                        int to = code.IndexOf(target);
                        if (to > store && to <= at && (from < store || from > at && stores.Any(i => i > at && i < from))) return new Lookups.Unknown();
                    }
                var set = Lookups.Arguments(code, store, 1);
                return set == null ? new Lookups.Unknown() : Value(method, set[0], given);
            }

            private static MethodDefinition? Setter(FieldDefinition field) => field.IsInitOnly ? field.DeclaringType.Methods.FirstOrDefault(one => one.Name == ".cctor") : null;

            private static VariableDefinition? Local(MethodDefinition method, Instruction line, string what)
            {
                if (!line.OpCode.Name.StartsWith(what, StringComparison.Ordinal) || line.OpCode.Name.StartsWith("ldloca", StringComparison.Ordinal)) return null;
                return line.Operand as VariableDefinition ?? method.Body.Variables[line.OpCode.Name[line.OpCode.Name.Length - 1] - '0'];
            }
        }

        internal static string? FindsFaults()
        {
            var own = typeof(Sample).Assembly;
            var found = Read(own, File.ReadAllBytes(own.Location), type => type.Name == nameof(Sample) && type.DeclaringType?.Name == nameof(Direct), out var open);
            if (found.Count != 10 || open.Count != 2) return $"each call of Harmony.Patch ({found.Count} read, {open.Count} open)";
            if (found.Any(one => one.Original!.Name != "Shown" || one.Patches.Count != 1 || one.Patches[0].Value.Name != "Takes")) return "what a call of Harmony.Patch names";
            string kinds = string.Join(" ", found.Select(one => one.Patches[0].Key).ToArray());
            return kinds == "finalizer postfix prefix finalizer prefix postfix postfix postfix prefix prefix" ? null : "as what a patch is put on: " + kinds;
        }

        internal sealed class Sample
        {
            private static readonly MethodInfo Kept = AccessTools.Method(typeof(Sample), nameof(Shown));

            internal static void Shown(int number) { }
            private static void Takes(int __0) { }
            private static HarmonyMethod Mine(string name) => new HarmonyMethod(typeof(Sample), name);

            private static void Hook(Harmony harmony, MethodInfo which, string patch) => harmony.Patch(which, finalizer: Mine(patch));

            internal static void Patches(Harmony harmony, MethodInfo[] list)
            {
                HarmonyMethod Own(string name) => new HarmonyMethod(typeof(Sample), name) { priority = Priority.Last };
                harmony.Patch(AccessTools.Method(typeof(Sample), nameof(Shown)), postfix: new HarmonyMethod(typeof(Sample), nameof(Takes)));
                harmony.Patch(Kept, prefix: Mine(nameof(Takes)));
                var type = typeof(Sample);
                var shown = AccessTools.DeclaredMethod(type, nameof(Shown), new[] { typeof(int) });
                harmony.Patch(shown, finalizer: Own(nameof(Takes)));
                harmony.Patch(typeof(Sample).GetMethod(nameof(Shown), BindingFlags.Static | BindingFlags.NonPublic), new HarmonyMethod(AccessTools.Method(typeof(Sample), nameof(Takes))));
                harmony.Patch(Kept, postfix: Own(nameof(Takes)));
                foreach (var one in new[] { typeof(Sample), typeof(Sample) }) harmony.Patch(AccessTools.Method(one, nameof(Shown)), postfix: Own(nameof(Takes)));
                foreach (var one in new[] { Kept, AccessTools.Method(typeof(Sample), nameof(Shown), new[] { typeof(int) }) }) harmony.Patch(one, prefix: Own(nameof(Takes)));
                Hook(harmony, shown, nameof(Takes));
                if (list.Length > 1) shown = list[1];
                harmony.Patch(shown, prefix: Mine(nameof(Takes)));
                foreach (var one in list) harmony.Patch(one, prefix: Mine(nameof(Takes)));
            }
        }
    }
}

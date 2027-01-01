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
    // A patch calls the game, and the game comes by the patched method again, so the patch runs within itself. Where nothing it goes by has changed by then it does so without
    // end: the stack is full, and the game is gone without an exception and without a line in the log (ISSUES O205: CutCasts.Ends on SkillState.OnExit let the cast do its work,
    // which asks for the dash, which leaves the cast). So each patch from which the code leads back has a line in coverage/leads-back.tsv: what ends it, and it must be so BEFORE
    // the call, not after it.
    // Followed: calls in the mod and in the game, what overrides or implements the one called, and what is handed on as a delegate. Not followed: what Unity calls (OnDisable of
    // what is switched off, a trigger, Destroy), handlers of events, and what is found by name (MethodInfo.Invoke).
    internal static class LeadsBack
    {
        private const string List = "coverage/leads-back.tsv"; // patched method, patch, kind, why
        private static readonly string[] Kinds = { "mark", "other", "once" };

        internal static List<string> Faults(Harmony harmony, string dll, string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            var pairs = new List<KeyValuePair<string, string>>();
            foreach (var original in harmony.GetPatchedMethods().ToList())
            {
                var info = Harmony.GetPatchInfo(original);
                foreach (var patch in info.Prefixes.Concat(info.Postfixes).Concat(info.Finalizers).Select(one => one.PatchMethod))
                    if (patch.DeclaringType != null && !(patch.DeclaringType.Namespace ?? "").EndsWith(".AutoTest") && !(patch.DeclaringType.Namespace ?? "").EndsWith(".Diagnostics")) pairs.Add(new KeyValuePair<string, string>(KeyOf(original), KeyOf(patch)));
            }
            var mod = Opened.Of(dll);
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            return Compare(Found(new[] { mod, game }, pairs), rows, Builds.IsForTests(mod));
        }

        internal static List<string> Compare(Dictionary<string, string> found, List<string[]> rows, bool tests)
        {
            var faults = found.Where(one => rows.All(row => row.Length < 2 || row[0] + " " + row[1] != one.Key))
                .Select(one => $"{one.Key}: the patch leads back to what it is on ({one.Value}). What ends that? {List} does not say").ToList();
            foreach (var row in rows)
            {
                if (row.Length != 4 || !Kinds.Contains(row[2]) || row[3].Trim().Length < 20)
                {
                    faults.Add($"{List}: {row[0]} needs its patch, one of {string.Join(", ", Kinds)}, and why");
                    continue;
                }
                string one = row[0] + " " + row[1];
                if (Builds.OfPlayers(row[3], tests, found.ContainsKey(one)) is string fault)
                {
                    if (fault != "") faults.Add($"{List}: {one} {fault}");
                }
                else if (!found.ContainsKey(one)) faults.Add($"{List}: {one} leads back no more");
            }
            return faults;
        }

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var own = Opened.Of(typeof(LeadsBack).Assembly.Location);
            {
                string at = typeof(LeadsBack).FullName + "/";
                var pairs = new[] { "Straight", "ByOverride", "ByInterface", "ByDelegate", "Elsewhere" }
                    .Select(name => new KeyValuePair<string, string>(at + "SampleState::Exit/0", at + "SamplePatches::" + name + "/1")).ToList();
                string found = string.Join(" ", Found(new[] { own }, pairs).Keys.Select(one => one.Substring(one.LastIndexOf('.') + 1)).OrderBy(one => one, StringComparer.Ordinal).ToArray());
                if (found != "ByDelegate ByInterface ByOverride Straight") return "every way back into a patch: found " + found;
            }
            var none = new List<string[]>();
            var one1 = new Dictionary<string, string> { { "A.B C.D", "way" } };
            if (Compare(one1, none, true).Count != 1) return "a patch that leads back, without a row";
            return Compare(one1, new List<string[]> { new[] { "A.B", "C.D", "mark", "it is set before the call, and asked first" } }, true).Count == 0 ? null : "that a row is right";
        }

        private static string KeyOf(MethodBase method) => (method.DeclaringType!.FullName ?? "").Replace('+', '/') + "::" + method.Name + "/" + method.GetParameters().Length;

        private static string KeyOf(MethodReference method) => method.DeclaringType.GetElementType().FullName + "::" + method.Name + "/" + method.Parameters.Count;

        private static string Short(string key)
        {
            string type = key.Substring(0, key.IndexOf("::", StringComparison.Ordinal)), method = key.Substring(type.Length + 2);
            return type.Substring(type.LastIndexOf('.') + 1) + "." + method.Substring(0, method.IndexOf('/'));
        }

        /// <param name="pairs">A patched method and a patch on it.</param>
        /// <returns>"Type.Method Patch.Method" of each that leads back, and the way.</returns>
        internal static Dictionary<string, string> Found(IEnumerable<ModuleDefinition> modules, IEnumerable<KeyValuePair<string, string>> pairs)
        {
            var types = new Dictionary<string, TypeDefinition>();
            foreach (var type in modules.SelectMany(mod => mod.GetTypes())) types[type.FullName] = type;
            TypeDefinition? Of(TypeReference? type) => type != null && types.TryGetValue(type.GetElementType().FullName, out var known) ? known : null;

            var calls = new Dictionary<string, List<string>>();
            var also = new Dictionary<string, HashSet<string>>(); // what overrides or implements it
            void Instead(TypeDefinition above, MethodDefinition method)
            {
                foreach (var one in above.Methods.Where(one => one.Name == method.Name && one.Parameters.Count == method.Parameters.Count))
                {
                    if (!also.TryGetValue(KeyOf(one), out var its)) also[KeyOf(one)] = its = new HashSet<string>();
                    its.Add(KeyOf(method));
                }
            }
            foreach (var type in types.Values.Where(type => !Growing.ForTests(type)))
                foreach (var method in type.Methods)
                {
                    if (method.IsVirtual)
                    {
                        for (var above = Of(type.BaseType); above != null; above = Of(above.BaseType)) Instead(above, method);
                        for (var from = type; from != null; from = Of(from.BaseType))
                            foreach (var face in from.Interfaces)
                                if (Of(face.InterfaceType) is TypeDefinition known) Instead(known, method);
                    }
                    if (!method.HasBody) continue;
                    if (!calls.TryGetValue(KeyOf(method), out var called)) calls[KeyOf(method)] = called = new List<string>();
                    foreach (var step in method.Body.Instructions)
                        if (step.Operand is MethodReference one && step.OpCode.Code != Code.Ldtoken)
                            called.Add((step.OpCode.Code == Code.Callvirt || step.OpCode.Code == Code.Ldvirtftn ? "v" : " ") + KeyOf(one));
                }

            var found = new Dictionary<string, string>();
            foreach (var pair in pairs)
            {
                var from = new Dictionary<string, string?> { { pair.Value, null } };
                var next = new Queue<string>();
                next.Enqueue(pair.Value);
                bool back = false;
                while (next.Count > 0 && !back)
                {
                    string at = next.Dequeue();
                    if (!calls.TryGetValue(at, out var called)) continue;
                    foreach (string call in called)
                    {
                        string key = call.Substring(1);
                        IEnumerable<string> those = new[] { key };
                        if (call[0] == 'v' && also.TryGetValue(key, out var its)) those = those.Concat(its);
                        foreach (string one in those.Where(one => !from.ContainsKey(one)))
                        {
                            from[one] = at;
                            next.Enqueue(one);
                            back |= one == pair.Key;
                        }
                    }
                }
                if (!back) continue;
                var way = new List<string>();
                for (string? at = from[pair.Key]; at != null; at = from[at]) way.Insert(0, Short(at));
                found[Short(pair.Key) + " " + Short(pair.Value)] = string.Join(" > ", way.ToArray());
            }
            return found;
        }

        private interface ISampleState { void Exit(); }

        private class SampleState : ISampleState // never runs
        {
            public virtual void Exit() { }
            internal virtual void Work() { }
        }

        private sealed class SampleCast : SampleState
        {
            internal override void Work() => Exit();
        }

        private static class SamplePatches // never runs
        {
            internal static void Straight(SampleState it) => it.Exit();
            internal static void ByOverride(SampleState it) => it.Work();
            internal static void ByInterface(ISampleState it) => it.Exit();
            internal static void ByDelegate(SampleState it) => Later(it.Exit);
            internal static void Elsewhere(SampleState it) => it.ToString();
            private static void Later(Action what) => what();
        }
    }
}

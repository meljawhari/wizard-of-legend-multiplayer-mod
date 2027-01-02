using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A step of a test that changes something on one screen only, and does not say so in the recording. Whoever reads the comparison then takes the difference for a
    // fault of the mod: the spark of a parry 2.7 units off in every run, and three relics of host-counts (2026-12-29, O137).
    // So the code of the tests is read here, with the question at each place on which screens it can run: what stands behind "is this the host" (or a slot that is not 0), what only such
    // places call, and the patches that only they put on. Named is there on a guest: each change of the game's things or of a switch of the mod; and on either side: each patch that
    // keeps a method from running or gives it something else. What the host alone does besides is the truth that the guests have to follow, so it is not named.
    // One that calls a word of SyncRecorder, itself or by what it calls, is right (StepApart if no other fits). The rest has a line in coverage/set-apart.tsv:
    //   Class.Method <TAB> what it changes <TAB> kind <TAB> File.cs: why
    // And the other way round, "both:" before what it changes: a step that sets the signature meter or somebody's health on a guest as well as on the host. Those are the host's and its news set them all
    // the time: a guest's meter that the test had filled a moment early was emptied by the news before, which looked used, and the flash of the full one was missing there (relics-duel-6 2026-12-31_17-59-49,
    // O831). Only the host sets them, or a line says why each screen does. The purse is not among them: a guest whose purse is set right by the host's word shows a number for it.
    // It does not see: whether what a method says is about all that it changes; what comes after a "yield" inside such a condition; a slot that is compared with another than 0; what a
    // method of the mod changes that a test calls.
    internal static class SetApart
    {
        private const string Table = "set-apart.tsv";
        private static readonly Dictionary<string, string> Kinds = new Dictionary<string, string>
        {
            { "look", "for one look of one method, put back before anything is drawn" },
            { "hidden", "nothing draws it: the mod has to go by the host's all the same, and the comparison is to find no difference" }, { "own", "what its player does there, by the usual way: the others are told" },
            { "same", "the host's screen gets it too, by other code" }, { "said", "said by another method, which is named" }, { "count", "only a count or a note of the test's" },
            { "each", "every screen does it by itself in play too, or puts it back in the same method" }, { "host", "the host does it: the others follow" }, { "alone", "nothing is recorded or compared then" },
        };

        internal static List<string> Faults(string dll)
        {
            var mod = Opened.Of(dll);
            if (!Builds.IsForTests(mod)) return new List<string>();
            if (FindsFaults() is string blind) return new List<string> { "SetApart.cs is blind: " + blind };
            string? root = Path.GetDirectoryName(Path.GetFullPath(dll));
            while (root != null && !Directory.Exists(Path.Combine(root, "coverage"))) root = Path.GetDirectoryName(root);
            string table = root == null ? "" : Path.Combine(Path.Combine(root, "coverage"), Table);
            if (!File.Exists(table)) return new List<string> { Table + " is missing" };
            string code = Path.Combine(root!, "WolMultiplayer");
            return Compare(File.ReadAllLines(table), Open(Read(mod)), file => Directory.GetFiles(code, file, SearchOption.AllDirectories).Length > 0);
        }

        // null: it notices each of these. Else the one that it let pass.
        internal static string? FindsFaults()
        {
            var own = Opened.Of(typeof(SetApart).Assembly.Location);
            {
                string found = string.Join("; ", Open(Read(own)).OrderBy(one => one.Key, StringComparer.Ordinal).Select(one => one.Key + " " + one.Value).ToArray());
                const string set = " mod:SetApartSwitch.On";
                const string wanted = "SetApartSample.AndTheArgument" + set + "; SetApartSample.Called" + set + "; SetApartSample.FillsBoth both:mod:SetApartSwitch.Meter; SetApartSample.Guest" + set + "; SetApartSample.HandsIn word:SetApartSwitch.Hear; SetApartSample.InALambda" + set + "; SetApartSample.InALocal" + set
                    + "; SetApartSample.Keeps patch; SetApartSample.KeepsToo patch; SetApartSample.NotAnd patch; SetApartSample.OrNothing" + set + "; SetApartSample.OrTheArgument patch; SetApartSample.ThatGuest" + set;
                if (found != wanted) return $"what is set apart: found \"{found}\" instead of \"{wanted}\"";
            }
            var open = new Dictionary<string, string> { { "A.B", "patch" } };
            string Of(params string[] lines) => string.Join("; ", Compare(lines, open, file => file == "A.cs").ToArray());
            const string right = "A.B\tpatch\thost\tA.cs: the guests follow";
            if (Of(right) != "") return "that a step with its line is right: " + Of(right);
            foreach (var wrong in new Dictionary<string, string[]>
            {
                { "a step without a line", new string[0] }, { "a line of something else", new[] { right.Replace("patch", "Time.set_timeScale") } }, { "a line without its step", new[] { right, right.Replace("A.B", "A.C") } },
                { "a line twice", new[] { right, right } }, { "a file that is gone", new[] { right.Replace("A.cs", "B.cs") } },
            })
                if (Compare(wrong.Value, open, file => file == "A.cs").Count != 1) return wrong.Key;
            return Compare(new[] { right.Replace("host", "fine") }, open, file => true).Count == 2 && Compare(new[] { "A.B\tpatch\thost\tA.cs: ok" }, open, file => true).Count == 2 ? null : "a line without a kind or a reason";
        }

        // Method: what it changes, of those that say nothing.
        internal static Dictionary<string, string> Open(List<Found> found) => found
            .Where(one => one.What.StartsWith(OnBoth, StringComparison.Ordinal) || !one.Says && (one.On == Side.Guest || one.What == Withheld)).GroupBy(one => one.Where)
            .ToDictionary(method => method.Key, method => string.Join(" ", method.Select(one => one.What).Distinct().OrderBy(what => what, StringComparer.Ordinal).ToArray()));

        internal static List<string> Compare(string[] lines, Dictionary<string, string> open, Func<string, bool> isThere)
        {
            var faults = new List<string>();
            var answered = new HashSet<string>();
            foreach (string line in lines)
            {
                if (line.Length == 0 || line[0] == '#') continue;
                string[] part = line.Split('\t');
                int colon = part.Length == 4 ? part[3].IndexOf(".cs: ", StringComparison.Ordinal) : -1;
                if (colon <= 0 || !Kinds.ContainsKey(part[2]) || part[3].Length < colon + 15) { faults.Add($"{Table}: not a line of method, what, kind and \"File.cs: why\": {line}"); continue; }
                if (!answered.Add(part[0])) faults.Add($"{Table}: {part[0]} is there twice");
                if (!isThere(part[3].Substring(0, colon + 3))) faults.Add($"{Table}: {part[0]}: there is no {part[3].Substring(0, colon + 3)}");
                if (!open.TryGetValue(part[0], out string what)) faults.Add($"{Table}: {part[0]} changes nothing on one screen any more, or says it itself: the line has to go");
                else if (what != part[1]) faults.Add($"{Table}: {part[0]} changes \"{what}\" now, and the line is about \"{part[1]}\"");
            }
            faults.AddRange(open.Where(one => !answered.Contains(one.Key)).Select(one =>
                $"{one.Key} changes \"{one.Value}\"" + (one.Value.Contains(OnBoth) ? ", and what stands behind \"both:\" is the host's: set it on the host only, or" : " on one screen only and does not say so in the recording: call SyncRecorder.StepApart or a word that fits better, or") + $" give it a line in coverage/{Table}"));
            return faults;
        }

        internal const string Withheld = "patch", OnBoth = "both:";

        // What the host's news set on a guest all the time.
        private static readonly HashSet<string> HostsOwn = new HashSet<string> { "Player.set_OverdriveProgress", "Health.set_CurrentHealthValue", "SetApartSwitch.Meter" };

        [Flags] internal enum Side { None = 0, Host = 1, Guest = 2, Both = 3 }

        // A yes or no: on which screens it can be yes, and on which no.
        private struct Answer
        {
            public Side Yes, No;
            public bool Slot; // a number: 1 is one of the guests, and what is not 1 can be the host or another guest
            public static readonly Answer Any = new Answer { Yes = Side.Both, No = Side.Both };
            public Answer Not => new Answer { Yes = No, No = Yes };
            // "IsHost || x" and "!IsHost && x" are one "or" or "and" for the compiler where x costs nothing and does nothing (a parameter, a comparison): no jump tells the two apart.
            public Answer Or(Answer x) => new Answer { Yes = Yes | x.Yes, No = No & x.No };
            public Answer And(Answer x) => new Answer { Yes = Yes & x.Yes, No = No | x.No };
            public Answer OnlyIf(Side at) => new Answer { Yes = Yes & at, No = No & at, Slot = Slot };
        }

        private sealed class State
        {
            public Side At;
            public List<Answer> Stack = new List<Answer>();
            public Dictionary<int, Answer> Locals = new Dictionary<int, Answer>();
            public State Copy() => new State { At = At, Stack = new List<Answer>(Stack), Locals = new Dictionary<int, Answer>(Locals) };

            public Answer Top => Stack.Count == 0 ? Answer.Any : Stack[Stack.Count - 1];

            public Answer Pop()
            {
                var top = Top;
                if (Stack.Count > 0) Stack.RemoveAt(Stack.Count - 1);
                return top;
            }

            public bool Join(State other)
            {
                bool more = (At | other.At) != At;
                At |= other.At;
                for (int i = 0; i < Stack.Count && i < other.Stack.Count; i++)
                {
                    var one = new Answer { Yes = Stack[i].Yes | other.Stack[i].Yes, No = Stack[i].No | other.Stack[i].No };
                    more |= one.Yes != Stack[i].Yes || one.No != Stack[i].No;
                    Stack[i] = one;
                }
                foreach (int local in Locals.Keys.Union(other.Locals.Keys).ToList())
                {
                    Answer a = Locals.TryGetValue(local, out var x) ? x : Answer.Any, b = other.Locals.TryGetValue(local, out var y) ? y : Answer.Any;
                    var both = new Answer { Yes = a.Yes | b.Yes, No = a.No | b.No };
                    if (Locals.ContainsKey(local) && both.Yes == a.Yes && both.No == a.No) continue;
                    more = true;
                    Locals[local] = both;
                }
                return more;
            }
        }

        private static readonly HashSet<string> AsksForTheHost = new HashSet<string> { "IsHost", "_isHost", "IsHostRole", "_isHostRole", "isHost", "isHostRole", "HostRole" };
        private static readonly HashSet<string> AsksForTheSlot = new HashSet<string> { "OwnSlot", "LocalSlot" };

        internal sealed class Found { public string Where = "", What = ""; public Side On; public bool Says; public MethodDefinition? Method; }

        internal static List<Found> Read(ModuleDefinition mod)
        {
            var all = mod.GetTypes().Where(IsTest).SelectMany(type => type.Methods).Where(m => m.HasBody).ToList();
            var overrides = new Dictionary<MethodDefinition, List<MethodDefinition>>();
            foreach (var m in all.Where(m => m.IsVirtual && !m.IsNewSlot))
                for (var t = Own(m.DeclaringType.BaseType); t != null; t = Own(t.BaseType))
                    foreach (var up in t.Methods.Where(u => u.Name == m.Name && u.Parameters.Count == m.Parameters.Count))
                    {
                        if (!overrides.TryGetValue(up, out var list)) overrides[up] = list = new List<MethodDefinition>();
                        list.Add(m);
                    }
            // Who leads to whom, and from which place in it.
            var entry = all.ToDictionary(m => m, m => Side.None);
            var led = new HashSet<MethodDefinition>();
            foreach (var m in all) foreach (var lead in Leads(m, overrides)) if (lead.Value != m) led.Add(lead.Value);
            var work = new Queue<MethodDefinition>(all.Where(m => !led.Contains(m) || m.IsConstructor && m.IsStatic));
            foreach (var m in work) entry[m] = Side.Both;
            var states = new Dictionary<MethodDefinition, Dictionary<Instruction, State>>();
            while (work.Count > 0)
            {
                var m = work.Dequeue();
                var at = states[m] = Flow(m, entry[m]);
                foreach (var lead in Leads(m, overrides))
                {
                    Instruction from = lead.Key;
                    var to = lead.Value;
                    if (!at.TryGetValue(from, out var state) || !entry.ContainsKey(to)) continue;
                    if ((entry[to] | state.At) == entry[to]) continue;
                    entry[to] |= state.At;
                    work.Enqueue(to);
                }
            }
            var found = new List<Found>();
            foreach (var m in all)
            {
                if (!states.TryGetValue(m, out var at)) continue;
                foreach (var step in m.Body.Instructions)
                    if (at.TryGetValue(step, out var state) && state.At != Side.None && Changes(step) is string what)
                    {
                        if (state.At != Side.Both) found.Add(new Found { Method = m, Where = NameOf(m), What = what, On = state.At });
                        else if (HostsOwn.Contains(what.Replace("mod:", ""))) found.Add(new Found { Method = m, Where = NameOf(m), What = OnBoth + what, On = state.At });
                    }
                if (Withholds(m, at) is Side only && only != Side.None && only != Side.Both) found.Add(new Found { Method = m, Where = NameOf(m), What = Withheld, On = only });
            }
            foreach (var one in found) one.Says = Says(one.Method!, overrides, 3);
            return found;
        }

        // null: not a class of the mod.
        private static TypeDefinition? Own(TypeReference? type) => type == null || !(type.GetElementType() is TypeDefinition) ? null : type.Resolve();

        // On which screens this patch keeps the game's or the mod's method from running, or gives it something else.
        private static Side Withholds(MethodDefinition m, Dictionary<Instruction, State> at)
        {
            var on = Side.None;
            if (!m.IsStatic || !Patches.Contains(m)) return on;
            foreach (var step in m.Body.Instructions)
                if (at.TryGetValue(step, out var state))
                {
                    if (step.OpCode == OpCodes.Ret && m.ReturnType.Name == "Boolean") on |= state.Top.No & state.At;
                    if ((step.OpCode.Name.StartsWith("stind") || step.OpCode == OpCodes.Stobj) && m.Parameters.Any(p => p.ParameterType.IsByReference && p.Name != "__state")) on |= state.At;
                }
            return on;
        }

        private static readonly HashSet<string> SaysNothing = new HashSet<string> { "EndFile", "HostMs", "Invariant", "SaveRecent", "OutfitWorn", "StandsStill" };

        // Whether it tells the recording what it does, itself or by what it calls.
        private static bool Says(MethodDefinition m, Dictionary<MethodDefinition, List<MethodDefinition>> overrides, int deep) =>
            m.Body.Instructions.Any(step => step.Operand is MethodReference { DeclaringType: { Name: "SyncRecorder" } } to && !SaysNothing.Contains(to.Name))
            || deep > 0 && Leads(m, overrides).Any(lead => lead.Value != m && lead.Value.HasBody && IsTest(lead.Value.DeclaringType) && Says(lead.Value, overrides, deep - 1));

        private static readonly HashSet<MethodDefinition> Patches = new HashSet<MethodDefinition>();

        internal static bool IsTest(TypeDefinition type)
        {
            for (var t = type; t != null; t = t.DeclaringType) if (t.Namespace == "WolMultiplayer.AutoTest") return true;
            return false;
        }

        internal static string NameOf(MethodDefinition m)
        {
            // What the compiler made of a lambda or an iterator goes by the method that it is written in.
            string type = m.DeclaringType.Name, name = m.Name;
            var t = m.DeclaringType;
            string own = "";
            for (; t.DeclaringType != null && t.Name.StartsWith("<"); t = t.DeclaringType) if (own == "" && Inner(t.Name) is string of && of != "") own = of;
            string inner = Inner(name);
            if (inner == "" && own != "") inner = own;
            type = t.Name;
            return type + "." + (inner != "" ? inner : name);
        }

        private static string Inner(string name)
        {
            int from = name.IndexOf('<'), to = name.IndexOf('>');
            string of = from == 0 && to > 1 ? name.Substring(1, to - 1) : "";
            return of == "" || of.StartsWith("<") ? of.TrimStart('<') : of;
        }

        private static IEnumerable<KeyValuePair<Instruction, MethodDefinition>> Leads(MethodDefinition m, Dictionary<MethodDefinition, List<MethodDefinition>> overrides)
        {
            foreach (var step in m.Body.Instructions)
            {
                if (step.Operand is MethodReference called && (called.DeclaringType.Scope == m.Module || called.DeclaringType.Module == m.Module))
                {
                    var to = Own(called.DeclaringType) == null ? null : called.Resolve();
                    if (to == null || to.Module != m.Module) continue;
                    yield return new KeyValuePair<Instruction, MethodDefinition>(step, to);
                    if (overrides.TryGetValue(to, out var list)) foreach (var o in list) yield return new KeyValuePair<Instruction, MethodDefinition>(step, o);
                    if (step.OpCode == OpCodes.Newobj && to.DeclaringType.Methods.FirstOrDefault(x => x.Name == "MoveNext") is { } moves) yield return new KeyValuePair<Instruction, MethodDefinition>(step, moves);
                }
                if (step.OpCode == OpCodes.Ldstr && step.Operand is string text && text.Length > 2)
                {
                    var next = step.Next;
                    for (int i = 0; i < 6 && next != null; i++, next = next.Next)
                        if (next.OpCode == OpCodes.Newobj && next.Operand is MethodReference { DeclaringType: { Name: "HarmonyMethod" } }
                            || next.OpCode.FlowControl == FlowControl.Call && next.Operand is MethodReference { ReturnType: { Name: "HarmonyMethod" } }) // a short one of the test's own: prefix: Own(nameof(Keeps))
                        {
                            var type = m.DeclaringType;
                            var before = step.Previous;
                            for (int k = 0; k < 3 && before != null; k++, before = before.Previous) if (before.OpCode == OpCodes.Ldtoken && before.Operand is TypeReference t && Own(t) is { } r) { type = r; break; }
                            for (var t = type; t != null; t = t.DeclaringType)
                                foreach (var to in t.Methods.Where(x => x.Name == text && x.Module == m.Module && Patches.Add(x) | true)) yield return new KeyValuePair<Instruction, MethodDefinition>(step, to);
                            break;
                        }
                }
            }
        }

        private static Dictionary<Instruction, State> Flow(MethodDefinition m, Side entry)
        {
            var at = new Dictionary<Instruction, State>();
            var work = new Queue<Instruction>();
            void Go(Instruction? to, State state)
            {
                if (to == null || state.At == Side.None) return;
                if (!at.TryGetValue(to, out var known)) at[to] = state.Copy();
                else if (!known.Join(state)) return;
                work.Enqueue(to);
            }
            Go(m.Body.Instructions[0], new State { At = entry });
            foreach (var handler in m.Body.ExceptionHandlers) Go(handler.HandlerStart, new State { At = entry });
            while (work.Count > 0)
            {
                var step = work.Dequeue();
                var now = at[step].Copy();
                var op = step.OpCode;
                if (op.FlowControl == FlowControl.Cond_Branch && op != OpCodes.Switch)
                {
                    var top = now.Pop();
                    bool yes = op == OpCodes.Brtrue || op == OpCodes.Brtrue_S, no = op == OpCodes.Brfalse || op == OpCodes.Brfalse_S;
                    if (!yes && !no) now.Pop(); // the others compare two
                    var jumps = now.Copy();
                    var goesOn = now.Copy();
                    if (yes) { jumps.At &= top.Yes; goesOn.At &= top.No; }
                    if (no) { jumps.At &= top.No; goesOn.At &= top.Yes; }
                    Go((Instruction)step.Operand, jumps);
                    Go(step.Next, goesOn);
                    continue;
                }
                if (op == OpCodes.Switch) { now.Pop(); foreach (var to in (Instruction[])step.Operand) Go(to, now); Go(step.Next, now); continue; }
                if (op == OpCodes.Leave || op == OpCodes.Leave_S) now.Stack.Clear();
                if (op == OpCodes.Br || op == OpCodes.Br_S || op == OpCodes.Leave || op == OpCodes.Leave_S) { Go((Instruction)step.Operand, now); continue; }
                if (op.FlowControl == FlowControl.Return || op.FlowControl == FlowControl.Throw) continue;
                int local = Local(step, out bool stores);
                if (local >= 0 && stores) now.Locals[local] = now.Pop();
                else if (op == OpCodes.Dup) now.Stack.Add(now.Top);
                else
                {
                    Answer second = Answer.Any, first = Answer.Any;
                    int takes = Takes(step);
                    for (int i = 0; i < takes; i++) { if (i == 0) second = now.Pop(); else if (i == 1) first = now.Pop(); else now.Pop(); }
                    Answer made = Answer.Any;
                    if (local >= 0) made = now.Locals.TryGetValue(local, out var kept) ? kept : Answer.Any;
                    else if (op == OpCodes.Ldc_I4_0) made = new Answer { Yes = Side.None, No = Side.Both };
                    else if (op == OpCodes.Ldc_I4_1) made = new Answer { Yes = Side.Both, No = Side.None };
                    else if (op == OpCodes.Or) made = first.Or(second);
                    else if (op == OpCodes.And) made = first.And(second);
                    else if (op == OpCodes.Ceq && (IsNo(second) || IsYes(second))) made = IsNo(second) ? first.Not : first.Slot ? new Answer { Yes = first.Yes, No = Side.Both } : first;
                    else if (op == OpCodes.Xor && (IsNo(second) || IsYes(second))) made = IsNo(second) ? first : first.Not;
                    else if (op == OpCodes.Cgt_Un && IsNo(second)) made = first;
                    else if (RoleOf(step, m) is Answer role) made = role;
                    if (Gives(step)) now.Stack.Add(made.OnlyIf(now.At));
                }
                Go(step.Next, now);
            }
            return at;
        }

        // A constant: no on whatever screen this can be, or yes. Where only one screen comes, "is this the host" is one too, and that is right.
        private static bool IsNo(Answer one) => one.Yes == Side.None && one.No != Side.None;
        private static bool IsYes(Answer one) => one.No == Side.None && one.Yes != Side.None;

        private static int Takes(Instruction step)
        {
            if (step.Operand is IMethodSignature called && step.OpCode.FlowControl == FlowControl.Call) return called.Parameters.Count + (called.HasThis && step.OpCode != OpCodes.Newobj ? 1 : 0);
            switch (step.OpCode.StackBehaviourPop)
            {
                case StackBehaviour.Pop0: return 0;
                case StackBehaviour.Pop1: case StackBehaviour.Popi: case StackBehaviour.Popref: return 1;
                case StackBehaviour.Pop1_pop1: case StackBehaviour.Popi_pop1: case StackBehaviour.Popi_popi: case StackBehaviour.Popi_popi8: case StackBehaviour.Popi_popr4:
                case StackBehaviour.Popi_popr8: case StackBehaviour.Popref_pop1: case StackBehaviour.Popref_popi: return 2;
                case StackBehaviour.Popi_popi_popi: case StackBehaviour.Popref_popi_popi: case StackBehaviour.Popref_popi_popi8: case StackBehaviour.Popref_popi_popr4:
                case StackBehaviour.Popref_popi_popr8: case StackBehaviour.Popref_popi_popref: return 3;
                default: return 0;
            }
        }

        private static bool Gives(Instruction step) => step.OpCode.FlowControl == FlowControl.Call && step.OpCode != OpCodes.Newobj
            ? step.Operand is IMethodSignature called && called.ReturnType.FullName != "System.Void" : step.OpCode.StackBehaviourPush != StackBehaviour.Push0;

        private static Answer? RoleOf(Instruction step, MethodDefinition m)
        {
            string name = "";
            if (step.Operand is FieldReference field) name = field.Name;
            else if (step.Operand is MethodReference method && method.Parameters.Count == 0) name = method.Name.Replace("get_", "");
            else if (step.OpCode.Code is Code.Ldarg_0 or Code.Ldarg_1 or Code.Ldarg_2 or Code.Ldarg_3 or Code.Ldarg_S or Code.Ldarg)
            {
                int n = step.OpCode.Code switch { Code.Ldarg_0 => 0, Code.Ldarg_1 => 1, Code.Ldarg_2 => 2, Code.Ldarg_3 => 3, _ => ((ParameterDefinition)step.Operand).Sequence };
                if (m.HasThis) n--;
                if (n >= 0 && n < m.Parameters.Count) name = m.Parameters[n].Name;
            }
            if (AsksForTheHost.Contains(name)) return new Answer { Yes = Side.Host, No = Side.Guest };
            if (AsksForTheSlot.Contains(name)) return new Answer { Yes = Side.Guest, No = Side.Host, Slot = true };
            return null;
        }

        private static int Local(Instruction step, out bool stores)
        {
            stores = step.OpCode.Name.StartsWith("stloc");
            switch (step.OpCode.Code)
            {
                case Code.Ldloc_0: case Code.Stloc_0: return 0;
                case Code.Ldloc_1: case Code.Stloc_1: return 1;
                case Code.Ldloc_2: case Code.Stloc_2: return 2;
                case Code.Ldloc_3: case Code.Stloc_3: return 3;
                case Code.Ldloc: case Code.Ldloc_S: case Code.Stloc: case Code.Stloc_S: return ((VariableDefinition)step.Operand).Index;
                default: return -1;
            }
        }

        private static readonly string[] Only = { "get_", "Get", "Is", "Has", "Contains", "TryGet", "Find", "Compare", "op_", "Resolve", "Equals", "ToString", "Can", "Any" };

        // What this changes in the game, or null.
        private static string? Changes(Instruction step)
        {
            bool OfGame(TypeReference type) => type.Scope.Name.StartsWith("Assembly-CSharp");
            if ((step.OpCode == OpCodes.Stfld || step.OpCode == OpCodes.Stsfld) && step.Operand is FieldReference field && OfGame(field.DeclaringType)) return field.DeclaringType.Name + "." + field.Name;
            if (step.OpCode == OpCodes.Stsfld && step.Operand is FieldDefinition own && !IsTest(own.DeclaringType) && !own.DeclaringType.IsValueType) return "mod:" + own.DeclaringType.Name + "." + own.Name;
            if (!(step.Operand is MethodReference called) || step.OpCode == OpCodes.Ldftn) return null;
            string type = called.DeclaringType.Name, name = called.Name;
            if (HandsInAWord(called)) return "word:" + type + "." + name;
            if (OfGame(called.DeclaringType)) return step.OpCode == OpCodes.Newobj || Only.Any(name.StartsWith) || name.StartsWith("add_") ? null : type + "." + name;
            if (called.DeclaringType.Scope.Name.StartsWith("UnityEngine"))
                return type is "Transform" or "Rigidbody2D" or "GameObject" or "Behaviour" or "Animator" or "Collider2D" or "Time" or "Renderer" or "Physics2D" && (name.StartsWith("set_") || name is "SetActive" or "Translate" or "AddForce" or "Play")
                    || type == "Object" && name is "Destroy" or "DestroyImmediate" or "Instantiate" ? type + "." + name : null;
            if (type.StartsWith("FieldRef`") && name == "Invoke" && Written(step)) return "FieldRef";
            if (type is "MethodBase" or "MethodInfo" && name == "Invoke" || type is "FieldInfo" or "PropertyInfo" && name == "SetValue" || type == "Traverse" && name == "SetValue") return type + "." + name;
            return null;
        }

        // A test on a guest gives a method of the mod a word as the host sends it: made up, or held back until now. Two shards ended 4.4 units beside the host's by one, and nothing in the
        // recording said that the test had done it (shard-hangs+fps120 2027-01-02_05-17-07).
        private static bool HandsInAWord(MethodReference called) => called.DeclaringType.GetElementType() is TypeDefinition of && !IsTest(of) && !(called.Name is "Write" or "Text")
            && called.Parameters.Any(p => p.ParameterType.GetElementType() is TypeDefinition word && !IsTest(word) && (word.Name == "Rebound" || word.Name.EndsWith("Message") || word.Name.EndsWith("News") || word.Name.EndsWith("Word")));

        private static bool Written(Instruction step)
        {
            for (var next = step.Next; next != null && next.OpCode.FlowControl is FlowControl.Next or FlowControl.Call; next = next.Next)
            {
                if (next.OpCode.Name.StartsWith("stind") || next.OpCode == OpCodes.Stobj) return true;
                if (next.OpCode.Name.StartsWith("ldind") || next.OpCode == OpCodes.Ldobj || next.OpCode.Name.StartsWith("ldfld")) return false;
            }
            return false;
        }
    }
}

// For SetApart.FindsFaults, which goes by the names.
namespace WolMultiplayer
{
    internal static class SetApartSwitch { internal static int On, Meter; internal static void Hear(SampleNews news) => Console.Write(news); internal static string Write(SampleNews news) => news.ToString(); }

    internal sealed class SampleNews { }

    internal static class SyncRecorder { internal static void StepApart(string what) => Console.Write(what); }
}

namespace WolMultiplayer.AutoTest
{
    internal static class SetApartSample
    {
        private static bool IsHost => Environment.TickCount > 0;

        private static void Guest() { if (IsHost) return; SetApartSwitch.On = 1; }
        private static void HandsIn() { if (!IsHost) SetApartSwitch.Hear(new SampleNews()); }
        private static void OrNothing(object? thing) { if (IsHost || thing == null) return; SetApartSwitch.On = 1; }
        private static void Calls() { if (!IsHost) Called(); }
        private static void Called() => SetApartSwitch.On = 1;
        private static void InALambda() { if (!IsHost) new Action(() => SetApartSwitch.On = 1)(); }
        private static void Puts() => Console.Write(new HarmonyLib.HarmonyMethod(typeof(SetApartSample), nameof(Keeps)));
        private static bool Keeps(object? thing) => IsHost || thing == null;
        private static void PutsMore() => Console.Write(string.Concat(new HarmonyLib.HarmonyMethod(typeof(SetApartSample), nameof(OrTheArgument)), new HarmonyLib.HarmonyMethod(typeof(SetApartSample), nameof(NotAnd)),
            new HarmonyLib.HarmonyMethod(typeof(SetApartSample), nameof(Either))));
        private static HarmonyLib.HarmonyMethod Own(string name) => new HarmonyLib.HarmonyMethod(typeof(SetApartSample), name);
        private static void PutsByAnother() => Console.Write(Own(nameof(KeepsToo)));
        private static bool KeepsToo(object? thing) => IsHost || thing != null;
        private static bool OrTheArgument(bool __0) => IsHost || __0;
        private static bool NotAnd(int __0) => !(!IsHost & __0 == 3);
        private static void AndTheArgument(bool __0) { if (!IsHost & __0) SetApartSwitch.On = 1; }
        private static void InALocal(bool __0) { bool leaves = IsHost | __0; Console.Write(__0); if (leaves) return; SetApartSwitch.On = 1; }
        private static int OwnSlot => Environment.TickCount;
        private static void ThatGuest() { bool mine = OwnSlot == 1; if (mine) SetApartSwitch.On = 1; }
        private static void NotThatGuest() { bool mine = OwnSlot == 1; if (!mine) SetApartSwitch.On = 1; } // the host too: right
        private static bool Either(bool __0, bool __1) => __0 | __1; // on both screens: right

        // These are right.
        private static void Host() { if (IsHost) SetApartSwitch.On = 1; }
        private static void HostAnd(bool __0) { if (IsHost & __0) SetApartSwitch.On = 1; }
        private static void HostOr(bool __0) { if (IsHost | __0) SetApartSwitch.On = 1; } // a guest too, but not a guest alone
        private static void Everywhere() { if (IsHost) Console.Write(""); SetApartSwitch.On = 1; }
        private static void FillsBoth() { SyncRecorder.StepApart("filled"); SetApartSwitch.Meter = 1; } // no word excuses it
        private static void FillsTheHosts() { if (IsHost) SetApartSwitch.Meter = 1; } // right
        private static void WritesOne() { if (!IsHost) Console.Write(SetApartSwitch.Write(new SampleNews())); } // right
        private static void Told() { if (IsHost) return; SyncRecorder.StepApart("told"); SetApartSwitch.On = 1; }
        private static void ToldBelow() { if (IsHost) return; Tells(); SetApartSwitch.On = 1; }
        private static void Tells() => SyncRecorder.StepApart("told");
    }
}

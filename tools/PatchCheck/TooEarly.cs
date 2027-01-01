using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // What a test does in every picture it does from the title screen on, where the game has no wizards yet; then come places without a wizard; then wizards whose Start has not run,
    // without arcana, state machine and bars. A step of refused-cold took the guest's wizard first and asked whether it was its turn after that: four runs ended at the title and
    // tried nothing (2026-12-29_21-13-05). Here the test's own code is gone through as it is built, with what its fields hold after its constructor and with wizards of these three
    // kinds. Followed: its constructor, the script that plays its keys, what it has the pump do, its first Tick, and that of a SoakSession until everybody stands in the hub.
    // A value that cannot be known here is never a fault, but both ways of a branch on it are gone. Not followed: coroutines (the steps, which begin once all wizards are there),
    // lists of its own, patches, and the time after a wizard has left again.
    internal static class TooEarly
    {
        private const string Wizards = "playerScripts";
        private const int Deepest = 16, MostSteps = 1200000;

        private sealed class Val
        {
            internal readonly char Kind; // ? unknown, 0 null, n number, m one of a few numbers, o some object, t one whose fields are followed, a array of wizards, w wizard before its Start, f method, d delegate, e nothing in it, r the place of a value
            internal readonly int Num;
            internal readonly MethodDefinition? Code;
            internal readonly TypeDefinition? Type;
            internal readonly Val? Of; // the wizard in the array, or whose method the delegate calls
            internal readonly string Place = "";
            internal Val(string place) { Kind = 'r'; Place = place; }
            internal Val(TypeDefinition its, string place) { Kind = 't'; Type = its; Place = place; }
            internal Val(char kind, int num = 0, MethodDefinition? code = null, TypeDefinition? type = null, Val? of = null) { Kind = kind; Num = num; Code = code; Type = type; Of = of; }
            internal bool IsNull => Kind == '0';
            internal bool Known => Kind != '?';
            internal bool? True => Kind == 'm' ? (Num & 1) == 0 ? true : (bool?)null : Kind == '?' ? (bool?)null : Kind == 'n' ? Num != 0 : Kind != '0';
            internal bool Is(Val other) => ReferenceEquals(this, other) || Kind == other.Kind && Num == other.Num && Place == other.Place && Code == other.Code && Type == other.Type && (Of == null ? other.Of == null : other.Of != null && Of.Is(other.Of));
        }

        private static readonly Val Unknown = new Val('?'), Null = new Val('0'), Thing = new Val('o'), Nothing = new Val('e'), Raw = new Val('w');
        private static Val Number(int n) => new Val('n', n);
        private static Val Number(bool b) => Number(b ? 1 : 0);
        private static Val Join(Val a, Val b)
        {
            if (a.Is(b)) return a;
            // Which of its phases a test is in is still known when it is one of two.
            int both = Few(a) | Few(b), many = 0;
            if (Few(a) == 0 || Few(b) == 0) return Unknown;
            for (int left = both; left != 0; left &= left - 1) many++;
            return many > 4 ? Unknown : a.Kind == 'm' && a.Num == both ? a : new Val('m', both);
        }

        // The bits of the numbers from 0 to 30 that it can be; 0: not known.
        private static int Few(Val v) => v.Kind == 'm' ? v.Num : v.Kind == 'n' && v.Num >= 0 && v.Num <= 30 ? 1 << v.Num : 0;

        private sealed class State
        {
            internal List<Val> Stack = new List<Val>();
            internal Val[] Locals = new Val[0], Args = new Val[0];
            internal Dictionary<string, Val> Fields = NoFields; // never changed: whoever writes one makes a new list

            internal State Copy() => new State { Stack = new List<Val>(Stack), Locals = (Val[])Locals.Clone(), Args = (Val[])Args.Clone(), Fields = Fields };
            internal Val Pop() { var top = Stack[Stack.Count - 1]; Stack.RemoveAt(Stack.Count - 1); return top; }
            internal void Push(Val v) => Stack.Add(v);
            // Whoever got the place of a value may have changed it.
            internal void Forget(Val at)
            {
                if (at.Kind != 'r') return;
                string which = at.Place.Substring(1);
                if (at.Place[0] == 'L') Locals[int.Parse(which)] = Unknown;
                else if (at.Place[0] == 'A') Args[int.Parse(which)] = Unknown;
                else Set(which, Unknown);
            }
            internal void Set(string field, Val v) { if (!Fields.TryGetValue(field, out var had) || !had.Is(v)) Fields = new Dictionary<string, Val>(Fields) { [field] = v }; }
        }

        private static readonly Dictionary<string, Val> NoFields = new Dictionary<string, Val>();

        // A field that only one of the two has written was as the constructor left it on the other way.
        private static Dictionary<string, Val> Join(Dictionary<string, Val> a, Dictionary<string, Val> b, Func<string, Val> untouched)
        {
            if (ReferenceEquals(a, b)) return a;
            Dictionary<string, Val>? both = null; // a itself as long as the other brings nothing new
            foreach (var one in a)
            {
                var v = Join(one.Value, b.TryGetValue(one.Key, out var y) ? y : untouched(one.Key));
                if (!v.Is(one.Value)) (both ??= new Dictionary<string, Val>(a))[one.Key] = v;
            }
            foreach (var one in b)
                if (!a.ContainsKey(one.Key)) (both ??= new Dictionary<string, Val>(a))[one.Key] = Join(untouched(one.Key), one.Value);
            return both ?? a;
        }

        private sealed class Walk
        {
            private readonly string _tests; // the namespace of the tests
            private readonly HashSet<string> _fromStart;
            private readonly Val _wizards;
            private readonly bool _host;
            private readonly Dictionary<string, Val> _defaults = new Dictionary<string, Val>();
            private readonly List<MethodDefinition> _on = new List<MethodDefinition>();
            private readonly List<string> _way = new List<string>();
            private static readonly Dictionary<MethodDefinition, HashSet<Instruction>> _met = new Dictionary<MethodDefinition, HashSet<Instruction>>(); // where branches go
            private int _steps;
            internal bool RanOut => _steps > MostSteps;
            internal readonly HashSet<string> Faults = new HashSet<string>();
            internal readonly List<Val> EveryPicture = new List<Val>();

            internal Walk(string tests, HashSet<string> fromStart, Val wizards, bool host) { _tests = tests; _fromStart = fromStart; _wizards = wizards; _host = host; }

            private bool IsOfTests(TypeReference type) => type.FullName.StartsWith(_tests, StringComparison.Ordinal);

            private static bool IsEnum(TypeReference type)
            {
                try { return type.Resolve() is { IsEnum: true }; }
                catch (AssemblyResolutionException) { return false; }
            }

            private Val Default(string key) => _defaults.TryGetValue(key, out var v) ? v : Unknown;

            // One whose fields are followed may be held by another: its fields go by the one that holds it.
            private string KeyOf(Val of, FieldDefinition field)
            {
                string key = of.Place + NameOf(field);
                if (of.Place != "") _defaults[key] = DefaultOf(field);
                else DefaultOf(field);
                return key;
            }

            private Val DefaultOf(FieldDefinition field)
            {
                string key = NameOf(field);
                if (_defaults.TryGetValue(key, out var known)) return known;
                bool set = field.IsStatic && field.DeclaringType.Methods.FirstOrDefault(m => m.IsConstructor && m.IsStatic) is { HasBody: true } first
                    && first.Body.Instructions.Any(i => (i.OpCode == OpCodes.Stsfld || i.OpCode == OpCodes.Ldsflda) && ((FieldReference)i.Operand).Name == field.Name);
                var type = field.FieldType;
                return _defaults[key] = set || field.HasConstant || type.IsGenericParameter ? Unknown
                    : type.IsPrimitive ? type.MetadataType == MetadataType.Single || type.MetadataType == MetadataType.Double ? Unknown : Number(0)
                    : type.IsValueType ? IsEnum(type) ? Number(0) : Unknown : Null;
            }

            /// <summary>What it returns, or null if it never does; the fields as it leaves them.</summary>
            internal Val? Run(MethodDefinition method, Val[] args, ref Dictionary<string, Val> fields, bool caught = false)
            {
                bool gives = method.ReturnType.MetadataType != MetadataType.Void;
                if (!method.HasBody || _on.Count >= Deepest || _on.Contains(method) || _steps > MostSteps) return Unknown;
                for (int i = 0; i < args.Length; i++) if (args[i].Kind == 'r' && args[i].Place[0] != 'F') args[i] = Unknown; // a place of the caller, who has forgotten it by now
                _on.Add(method);
                _way.Add(Name(method));
                var body = method.Body;
                var at = new Dictionary<Instruction, State>();
                var todo = new Queue<Instruction>();
                Val? result = null;
                Dictionary<string, Val>? left = null;

                void Go(Instruction to, State with)
                {
                    if (!at.TryGetValue(to, out var there)) { at[to] = with.Copy(); todo.Enqueue(to); return; }
                    if (there.Stack.Count != with.Stack.Count) return; // both ways of a "finally", which is not followed
                    bool other = false;
                    Val Both(Val a, Val b) { var v = Join(a, b); if (!v.Is(a)) other = true; return v; }
                    for (int i = 0; i < there.Stack.Count; i++) there.Stack[i] = Both(there.Stack[i], with.Stack[i]);
                    for (int i = 0; i < there.Locals.Length; i++) there.Locals[i] = Both(there.Locals[i], with.Locals[i]);
                    for (int i = 0; i < there.Args.Length; i++) there.Args[i] = Both(there.Args[i], with.Args[i]);
                    var joined = Join(there.Fields, with.Fields, Default);
                    if (!ReferenceEquals(joined, there.Fields)) { there.Fields = joined; other = true; }
                    if (other && !todo.Contains(to)) todo.Enqueue(to);
                }

                var start = new State { Args = args, Fields = fields, Locals = body.Variables.Select(v => v.VariableType.IsPrimitive ? Number(0) : v.VariableType.IsValueType || v.VariableType.IsByReference ? Unknown : Null).ToArray() };
                if (!_met.TryGetValue(method, out var meets))
                    _met[method] = meets = new HashSet<Instruction>(body.Instructions.SelectMany(i => i.Operand is Instruction one ? new[] { one } : i.Operand as Instruction[] ?? End));
                Go(body.Instructions[0], start);
                var guards = body.HasExceptionHandlers ? body.ExceptionHandlers.Where(g => g.HandlerType == ExceptionHandlerType.Catch || g.HandlerType == ExceptionHandlerType.Filter).ToArray() : NoGuards;
                Instruction? on = null; // straight on, where nothing else comes in
                State? with_ = null;
                while ((on != null || todo.Count > 0) && _steps++ <= MostSteps)
                {
                    var step = on ?? todo.Dequeue();
                    var s = on != null ? with_! : at[step].Copy();
                    on = null;
                    bool mayThrow = caught;
                    foreach (var guard in guards)
                    {
                        if (step.Offset < guard.TryStart.Offset || guard.TryEnd != null && step.Offset >= guard.TryEnd.Offset) continue;
                        mayThrow = true;
                        var thrown = s.Copy();
                        thrown.Stack.Clear();
                        thrown.Push(Thing);
                        if (guard.HandlerType == ExceptionHandlerType.Filter) // what its condition keeps is not followed
                            for (int i = 0; i < thrown.Locals.Length; i++) thrown.Locals[i] = Unknown;
                        Go(guard.HandlerStart, thrown);
                    }
                    if (step.OpCode == OpCodes.Ret)
                    {
                        var value = gives ? s.Pop() : Unknown;
                        result = result == null ? value : Join(result, value);
                        left = left == null ? s.Fields : Join(left, s.Fields, Default);
                        continue;
                    }
                    string? wrong = null;
                    var ways = Do(method, step, s, mayThrow, ref wrong);
                    if (ways.Length == 1 && !meets.Contains(ways[0])) { on = ways[0]; with_ = s; }
                    else foreach (var next in ways) Go(next, s);
                    if (wrong != null && !mayThrow) Faults.Add($"{string.Join(" > ", _way.Skip(Math.Max(0, _way.Count - 4)).ToArray())}: {wrong}");
                }
                _on.RemoveAt(_on.Count - 1);
                _way.RemoveAt(_way.Count - 1);
                if (left != null) fields = left;
                return result;
            }

            private static readonly Instruction[] End = new Instruction[0];
            private static readonly ExceptionHandler[] NoGuards = new ExceptionHandler[0];

            // One step. Returns where it can go on.
            private Instruction[] Do(MethodDefinition method, Instruction step, State s, bool caught, ref string? wrong)
            {
                var next = new[] { step.Next };
                var code = step.OpCode.Code;
                switch (code)
                {
                    case Code.Nop: case Code.Volatile: case Code.Constrained: case Code.Readonly: return next;
                    case Code.Dup: s.Push(s.Stack[s.Stack.Count - 1]); return next;
                    case Code.Pop: s.Pop(); return next;
                    case Code.Ldnull: s.Push(Null); return next;
                    case Code.Ldstr: s.Push(Thing); return next;
                    case Code.Ldc_I4_M1: case Code.Ldc_I4_0: case Code.Ldc_I4_1: case Code.Ldc_I4_2: case Code.Ldc_I4_3: case Code.Ldc_I4_4: case Code.Ldc_I4_5: case Code.Ldc_I4_6: case Code.Ldc_I4_7: case Code.Ldc_I4_8:
                        s.Push(Number(code - Code.Ldc_I4_0)); return next;
                    case Code.Ldc_I4: s.Push(Number((int)step.Operand)); return next;
                    case Code.Ldc_I4_S: s.Push(Number((sbyte)step.Operand)); return next;
                    case Code.Ldarg_0: case Code.Ldarg_1: case Code.Ldarg_2: case Code.Ldarg_3: s.Push(s.Args[code - Code.Ldarg_0]); return next;
                    case Code.Ldarg: case Code.Ldarg_S: s.Push(s.Args[ArgOf(method, step)]); return next;
                    case Code.Starg: case Code.Starg_S: s.Args[ArgOf(method, step)] = s.Pop(); return next;
                    case Code.Ldarga: case Code.Ldarga_S: s.Push(new Val("A" + ArgOf(method, step))); return next;
                    case Code.Ldloc_0: case Code.Ldloc_1: case Code.Ldloc_2: case Code.Ldloc_3: s.Push(s.Locals[code - Code.Ldloc_0]); return next;
                    case Code.Stloc_0: case Code.Stloc_1: case Code.Stloc_2: case Code.Stloc_3: s.Locals[code - Code.Stloc_0] = s.Pop(); return next;
                    case Code.Ldloc: case Code.Ldloc_S: s.Push(s.Locals[((VariableDefinition)step.Operand).Index]); return next;
                    case Code.Stloc: case Code.Stloc_S: s.Locals[((VariableDefinition)step.Operand).Index] = s.Pop(); return next;
                    case Code.Ldloca: case Code.Ldloca_S: s.Push(new Val("L" + ((VariableDefinition)step.Operand).Index)); return next;
                    case Code.Br: case Code.Br_S: return new[] { (Instruction)step.Operand };
                    case Code.Leave: case Code.Leave_S: s.Stack.Clear(); return new[] { (Instruction)step.Operand };
                    case Code.Throw: case Code.Rethrow: case Code.Endfinally: case Code.Endfilter: return End;
                    case Code.Brtrue: case Code.Brtrue_S: return Where(s.Pop().True, step);
                    case Code.Brfalse: case Code.Brfalse_S: { var its = s.Pop().True; return Where(its == null ? its : !its, step); }
                    case Code.Beq: case Code.Beq_S: return Where(Same(s.Pop(), s.Pop()), step);
                    case Code.Bne_Un: case Code.Bne_Un_S: { var same = Same(s.Pop(), s.Pop()); return Where(same == null ? same : !same, step); }
                    case Code.Bgt: case Code.Bgt_S: case Code.Blt: case Code.Blt_S: case Code.Bge: case Code.Bge_S: case Code.Ble: case Code.Ble_S:
                    {
                        Val b = s.Pop(), a = s.Pop();
                        if (a.Kind != 'n' || b.Kind != 'n') return Where(null, step);
                        string how = step.OpCode.Name.Substring(0, 3);
                        return Where(how == "bgt" ? a.Num > b.Num : how == "blt" ? a.Num < b.Num : how == "bge" ? a.Num >= b.Num : a.Num <= b.Num, step);
                    }
                    case Code.Switch:
                    {
                        var ways = (Instruction[])step.Operand;
                        var on = s.Pop();
                        return on.Kind != 'n' ? ways.Concat(next).ToArray() : on.Num >= 0 && on.Num < ways.Length ? new[] { ways[on.Num] } : next;
                    }
                    case Code.Ceq: { var same = Same(s.Pop(), s.Pop()); s.Push(same == null ? Unknown : Number(same.Value)); return next; }
                    case Code.Cgt: case Code.Clt: case Code.Cgt_Un: case Code.Clt_Un:
                    {
                        Val b = s.Pop(), a = s.Pop();
                        s.Push(a.Kind == 'n' && b.Kind == 'n' ? Number(code == Code.Cgt || code == Code.Cgt_Un ? a.Num > b.Num : a.Num < b.Num) : code == Code.Cgt_Un && b.IsNull && a.Known ? Number(!a.IsNull) : Unknown);
                        return next;
                    }
                    case Code.Isinst: { var it = s.Pop(); s.Push(it.IsNull ? Null : Unknown); return next; }
                    case Code.Castclass: return next;
                    case Code.Box: s.Pop(); s.Push(Thing); return next;
                    case Code.Stind_I: case Code.Stind_I1: case Code.Stind_I2: case Code.Stind_I4: case Code.Stind_I8: case Code.Stind_R4: case Code.Stind_R8: case Code.Stind_Ref: case Code.Stobj:
                        s.Pop(); s.Forget(s.Pop()); return next;
                    case Code.Initobj: s.Forget(s.Pop()); return next;
                    case Code.Ldftn: s.Push(new Val('f', 0, Of((MethodReference)step.Operand))); return next;
                    case Code.Ldvirtftn: s.Pop(); s.Push(new Val('f', 0, Of((MethodReference)step.Operand))); return next;
                    case Code.Ldlen: { var its = s.Pop(); if (its.IsNull) { wrong = "the length of a list that is not there yet"; return End; } s.Push(its.Kind == 'e' ? Number(0) : Unknown); return next; }
                    case Code.Ldelem_Ref: { s.Pop(); var its = s.Pop(); if (its.IsNull) { wrong = "a place in a list that is not there yet"; return End; } s.Push(its.Kind == 'a' ? its.Of! : Unknown); return next; }
                    case Code.Ldsfld: case Code.Ldsflda:
                    {
                        var field = (FieldReference)step.Operand;
                        if (field.Name == Wizards) s.Push(_wizards);
                        else if (!IsOfTests(field.DeclaringType) || Of(field) is not { } own) s.Push(Unknown);
                        else if (code == Code.Ldsflda) { DefaultOf(own); s.Push(new Val("F" + NameOf(own))); }
                        else s.Push(s.Fields.TryGetValue(NameOf(own), out var is_) ? is_ : DefaultOf(own));
                        return next;
                    }
                    case Code.Stsfld:
                    {
                        var value = s.Pop();
                        if (IsOfTests(((FieldReference)step.Operand).DeclaringType) && Of((FieldReference)step.Operand) is { } own) { DefaultOf(own); s.Set(NameOf(own), value); }
                        return next;
                    }
                    case Code.Ldfld: case Code.Ldflda:
                    {
                        var field = (FieldReference)step.Operand;
                        var of = s.Pop();
                        if (of.IsNull) { wrong = $"{field.DeclaringType.Name}.{field.Name} of nothing"; return End; }
                        if (of.Kind == 't' && Of(field) is { } own)
                        {
                            string key = KeyOf(of, own);
                            s.Push(code == Code.Ldflda ? new Val("F" + key) : s.Fields.TryGetValue(key, out var is_) ? is_ : Default(key));
                        }
                        else s.Push(of.Kind == 'w' && code == Code.Ldfld && _fromStart.Contains(field.Name) ? Null : Unknown);
                        return next;
                    }
                    case Code.Stfld:
                    {
                        var value = s.Pop();
                        var of = s.Pop();
                        var field = (FieldReference)step.Operand;
                        if (of.IsNull) { wrong = $"{field.DeclaringType.Name}.{field.Name} of nothing is set"; return End; }
                        if (of.Kind == 't' && Of(field) is { } own) s.Set(KeyOf(of, own), value);
                        return next;
                    }
                    case Code.Newobj: return Made(step, s, caught) ? next : End;
                    case Code.Call: case Code.Callvirt: return Called(step, s, caught, ref wrong) ? next : End;
                }
                // Any other: so many away, one unknown for each that it puts there.
                for (int i = Taken(step.OpCode.StackBehaviourPop); i > 0 && s.Stack.Count > 0; i--) s.Pop();
                for (int i = Put(step.OpCode.StackBehaviourPush); i > 0; i--) s.Push(Unknown);
                return next;
            }

            private static Instruction[] Where(bool? jumps, Instruction step) =>
                jumps == null ? new[] { (Instruction)step.Operand, step.Next } : new[] { jumps.Value ? (Instruction)step.Operand : step.Next };

            private static bool? Same(Val a, Val b) => a.Kind == 'n' && b.Kind == 'n' ? a.Num == b.Num : a.Kind == 'm' || b.Kind == 'm' ? Few(a) != 0 && Few(b) != 0 && (Few(a) & Few(b)) == 0 ? false : (bool?)null : a.Known && b.Known && (a.IsNull || b.IsNull) ? a.IsNull && b.IsNull : (bool?)null;

            private static int ArgOf(MethodDefinition method, Instruction step)
            {
                var p = (ParameterDefinition)step.Operand;
                return p.Index + (method.HasThis ? 1 : 0); // "this" has index -1
            }

            // Each is looked up once: the same few thousand names stand in millions of steps.
            private static readonly Dictionary<MethodReference, MethodDefinition?> _methods = new Dictionary<MethodReference, MethodDefinition?>();
            private static readonly Dictionary<FieldReference, FieldDefinition?> _fields = new Dictionary<FieldReference, FieldDefinition?>();

            private static MethodDefinition? Of(MethodReference method)
            {
                if (_methods.TryGetValue(method, out var known)) return known;
                try { known = method.Resolve(); }
                catch (AssemblyResolutionException) { }
                return _methods[method] = known;
            }

            private static FieldDefinition? Of(FieldReference field) => _fields.TryGetValue(field, out var known) ? known : _fields[field] = field.Resolve();

            private static bool IsOfTheMod(MethodReference method) => method.DeclaringType.Scope is ModuleDefinition;

            private Val[] ArgsOf(MethodReference method, State s, bool withThis)
            {
                var args = new Val[method.Parameters.Count + (withThis ? 1 : 0)];
                for (int i = args.Length - 1; i >= 0; i--) args[i] = s.Pop();
                for (int i = 0; i < method.Parameters.Count; i++) if (method.Parameters[i].ParameterType.IsByReference) s.Forget(args[i + args.Length - method.Parameters.Count]);
                return args;
            }

            private bool Made(Instruction step, State s, bool caught)
            {
                var ctor = (MethodReference)step.Operand;
                var args = ArgsOf(ctor, s, false);
                if (args.Length == 2 && args[1].Kind == 'f') { s.Push(new Val('d', 0, args[1].Code, null, args[0])); return true; }
                var it = Thing;
                if (IsOfTheMod(ctor) && Of(ctor) is { HasBody: true } made)
                {
                    if (made.DeclaringType.Name.Contains("DisplayClass")) it = new Val('t', 0, null, made.DeclaringType); // what a lambda has taken along
                    // What the test makes once and keeps: the player of its keys, what it reports.
                    else if (step.Next.OpCode == OpCodes.Stfld && step.Next.Operand is FieldDefinition { IsInitOnly: true } keeps && IsOfTests(keeps.DeclaringType)) it = new Val(made.DeclaringType, keeps.Name + "/");
                    if (Run(made, new[] { it }.Concat(args).ToArray(), ref s.Fields, caught) == null) return false;
                }
                s.Push(it);
                return true;
            }

            private Val? Call(Val what, Val[] args, State s, bool caught)
            {
                if (what.Kind != 'd' || what.Code == null) return Unknown;
                return Run(what.Code, what.Code.HasThis ? new[] { what.Of! }.Concat(args).ToArray() : args, ref s.Fields, caught);
            }

            private bool Called(Instruction step, State s, bool caught, ref string? wrong)
            {
                var called = (MethodReference)step.Operand;
                var args = ArgsOf(called, s, called.HasThis);
                bool gives = called.ReturnType.MetadataType != MetadataType.Void;
                string of = called.DeclaringType.Name, name = called.Name;
                if (called.HasThis && args[0].IsNull && (step.OpCode == OpCodes.Callvirt || !IsOfTheMod(called))) { wrong = $"{of}.{name} of nothing"; return false; }

                Val? result = Unknown;
                if (name == "get_IsHostRole") result = Number(_host);
                else if (of == "InputCapture" && name == "SetScriptedProvider") { if (args[0].Kind == 'd') EveryPicture.Add(args[0]); }
                else if (of == "Pump" && name == "Add") EveryPicture.AddRange(args.Where(a => a.Kind == 'd'));
                else if ((name == "op_Equality" || name == "op_Inequality") && args.Length == 2)
                {
                    var same = Same(args[0], args[1]);
                    result = same == null ? Unknown : Number(same.Value == (name == "op_Equality"));
                }
                else if (name == "op_Implicit" && called.ReturnType.MetadataType == MetadataType.Boolean) { if (args[0].True is { } there) result = Number(there); }
                else if (name == "Invoke" && args[0].Kind == 'd') result = Call(args[0], args.Skip(1).ToArray(), s, caught);
                else if (of == "Enumerable" && args.Length > 0) result = Listed(name, args, s, caught, ref wrong);
                else if (of == "Array" && !called.HasThis && args.Length > 0 && args[0].IsNull) wrong = $"Array.{name} of nothing";
                else if (IsOfTheMod(called) && Of(called) is { } method)
                {
                    if (step.OpCode == OpCodes.Callvirt && args[0].Kind == 't' && method.IsVirtual) method = Own(args[0].Type!, method);
                    if (method.HasBody) result = Run(method, args, ref s.Fields, caught);
                }
                if (result == null || wrong != null) return false;
                if (gives) s.Push(result);
                return true;
            }

            // The method as this class of test has it.
            private static MethodDefinition Own(TypeDefinition type, MethodDefinition method)
            {
                for (TypeDefinition? t = type; t != null && t != method.DeclaringType; t = t.BaseType?.Resolve())
                    if (t.Methods.FirstOrDefault(m => m.IsVirtual && m.Name == method.Name && m.Parameters.Count == method.Parameters.Count) is { } own) return own;
                return method;
            }

            private Val? Listed(string name, Val[] args, State s, bool caught, ref string? wrong)
            {
                var list = args[0];
                if (list.IsNull) { wrong = $"{name}() of a list that is not there yet"; return Unknown; }
                if (list.Kind == 'e')
                {
                    if (name == "First" || name == "Last" || name == "Single" || name == "Max" || name == "Min") wrong = $"{name}() of nobody";
                    return name == "Any" || name == "Count" ? Number(0) : name == "All" ? Number(1) : name == "FirstOrDefault" || name == "LastOrDefault" ? Unknown : Nothing;
                }
                if (list.Kind != 'a') return Unknown;
                Val? said = Unknown;
                if (args.Length == 2 && args[1].Kind == 'd') said = Call(args[1], new[] { list.Of! }.Concat(Enumerable.Repeat(Unknown, 3)).Take(args[1].Code == null ? 1 : args[1].Code!.Parameters.Count).ToArray(), s, caught);
                if (said == null) return null;
                bool never = args.Length == 2 && said.True == false;
                switch (name)
                {
                    case "Where": return never ? Nothing : list;
                    case "OfType": return list.Of!.IsNull ? Nothing : Unknown;
                    case "Take": case "Skip": case "ToArray": case "ToList": case "Reverse": case "Cast": return list;
                    case "Any": return never ? Number(0) : Unknown;
                    case "First": case "Single": case "Last": if (never) wrong = $"{name}() of nobody"; return args.Length == 1 ? list.Of! : Unknown;
                    case "FirstOrDefault": case "LastOrDefault": case "SingleOrDefault": return never || args.Length == 1 && list.Of!.IsNull ? Null : Unknown;
                    default: return Unknown;
                }
            }

            private static int Taken(StackBehaviour how)
            {
                switch (how)
                {
                    case StackBehaviour.Pop0: return 0;
                    case StackBehaviour.Pop1: case StackBehaviour.Popi: case StackBehaviour.Popref: return 1;
                    case StackBehaviour.Pop1_pop1: case StackBehaviour.Popi_pop1: case StackBehaviour.Popi_popi: case StackBehaviour.Popi_popi8: case StackBehaviour.Popi_popr4: case StackBehaviour.Popi_popr8:
                    case StackBehaviour.Popref_pop1: case StackBehaviour.Popref_popi: return 2;
                    default: return 3;
                }
            }

            private static int Put(StackBehaviour how) => how == StackBehaviour.Push0 ? 0 : how == StackBehaviour.Push1_push1 ? 2 : 1;
        }

        private static readonly Dictionary<FieldDefinition, string> Names = new Dictionary<FieldDefinition, string>(); // Cecil puts it together anew each time
        private static string NameOf(FieldDefinition field) => Names.TryGetValue(field, out string? name) ? name : Names[field] = field.FullName;

        private static string Name(MethodDefinition method)
        {
            var type = method.DeclaringType;
            string own = method.Name.StartsWith("<", StringComparison.Ordinal) ? "a lambda of " + method.Name.Substring(1).Split('>')[0] : method.Name;
            while (type.DeclaringType != null && type.Name.StartsWith("<", StringComparison.Ordinal)) type = type.DeclaringType;
            return type.Name + "." + own;
        }

        // What a wizard gets in Player.Start or in what that calls, and not in Awake already.
        private static HashSet<string> FromStart(TypeDefinition player)
        {
            HashSet<string> Set(string first)
            {
                var fields = new HashSet<string>();
                var seen = new HashSet<string>();
                void Look(MethodDefinition? method)
                {
                    if (method == null || !method.HasBody || !seen.Add(method.FullName)) return;
                    foreach (var step in method.Body.Instructions)
                    {
                        if (step.OpCode == OpCodes.Stfld && ((FieldReference)step.Operand) is { } field && !field.FieldType.IsValueType && (field.DeclaringType.Name == "Player" || field.DeclaringType.Name == "Entity"))
                            fields.Add(field.Name);
                        if ((step.OpCode == OpCodes.Call || step.OpCode == OpCodes.Callvirt) && ((MethodReference)step.Operand) is { HasThis: true } to)
                            for (var type = player; type != null; type = type.BaseType as TypeDefinition)
                                if (to.DeclaringType.Name == type.Name || type == player && to.DeclaringType.Name == "Entity")
                                    Look(type.Methods.FirstOrDefault(m => m.HasBody && m.Name == to.Name && m.Parameters.Count == to.Parameters.Count));
                    }
                }
                Look(player.Methods.FirstOrDefault(m => m.Name == first));
                return fields;
            }
            var all = Set("Start");
            all.ExceptWith(Set("Awake"));
            return all;
        }

        internal static List<string> Faults(string dll, string managed)
        {
            var player = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll")).GetType("Player");
            var fromStart = FromStart(player);
            var faults = new[] { "fsm", "assignedSkills", "hud" }.Where(field => !fromStart.Contains(field)).Select(field => $"a wizard gets {field} before its Start: tools/PatchCheck/TooEarly.cs").ToList();
            var places = new DefaultAssemblyResolver();
            foreach (string place in new[] { managed, Path.Combine(managed, "../../BepInEx/core"), Path.GetDirectoryName(Path.GetFullPath(dll))! }) places.AddSearchDirectory(place);
            var mod = ModuleDefinition.ReadModule(dll, new ReaderParameters { AssemblyResolver = places });
            const string Tests = "WolMultiplayer.AutoTest.";
            var all = mod.GetTypes().Where(type => type.FullName.StartsWith(Tests, StringComparison.Ordinal) && type.DeclaringType == null).ToList();
            if (all.Count == 0) return faults; // the players' build
            return faults.Concat(Of(all, Tests, fromStart)).ToList();
        }

        private static List<TypeDefinition> Line(TypeDefinition type)
        {
            var line = new List<TypeDefinition>();
            for (TypeDefinition? t = type; t != null && t.Module == type.Module; t = t.BaseType?.Resolve()) line.Add(t);
            return line;
        }

        private static IEnumerable<string> Of(List<TypeDefinition> types, string tests, HashSet<string> fromStart)
        {
            var wizards = new Dictionary<string, Val>
            {
                { "at the title, where there are no wizards", Null }, { "while there is no wizard at its place", new Val('a', 0, null, null, Null) }, { "for a wizard whose Start has not run", new Val('a', 0, null, null, Raw) },
            };
            var found = new Dictionary<string, List<string>>(); // fault: in which tests
            int gone = 0, scripts = 0;
            // What a walk left undone looks like a field that nothing was ever written to: a test whose table had grown by three cells got four faults that are none (OUTWITHCAST, 31 Dec 2026).
            var unfinished = new HashSet<string>();
            void Add(Walk walk, string when, string test)
            {
                if (walk.RanOut) unfinished.Add(test);
                if (unfinished.Contains(test)) return;
                foreach (string fault in walk.Faults)
                {
                    string line = $"{fault}, {when}";
                    if (!found.TryGetValue(line, out var where)) found[line] = where = new List<string>();
                    if (!where.Contains(test)) where.Add(test);
                }
            }

            foreach (var type in types)
            {
                foreach (var begins in type.Methods.Where(m => m.IsStatic && m.HasBody && (m.Name == "Init" || m.Name == "Ensure" || m.Name == "Apply")))
                {
                    var first = new Walk(tests, fromStart, Null, false);
                    var fields = NoFields;
                    first.Run(begins, begins.Parameters.Select(_ => Thing).ToArray(), ref fields);
                    foreach (var when in wizards)
                        foreach (var each in first.EveryPicture)
                        {
                            var walk = new Walk(tests, fromStart, when.Value, false);
                            var its = fields;
                            if (each.Code != null) walk.Run(each.Code, Start(each), ref its);
                            Add(walk, when.Key, type.Name);
                        }
                }
                var line = Line(type);
                if (type.IsAbstract || !line.Any(t => t.Interfaces.Any(i => i.InterfaceType.Name == "IAutoTestScenario"))) continue;
                gone++;
                foreach (bool host in new[] { true, false })
                {
                    var it = new Val('t', 0, null, type);
                    var ctor = type.Methods.First(m => m.IsConstructor && !m.IsStatic);
                    var made = new Walk(tests, fromStart, Null, host);
                    var fields = NoFields;
                    made.Run(ctor, new[] { it }.Concat(ctor.Parameters.Select(p => p.ParameterType.IsValueType ? Unknown : Thing)).ToArray(), ref fields);
                    Add(made, "in its constructor", type.Name);
                    var each = made.EveryPicture.ToList();
                    // Scripts that are put on later, by the class itself.
                    foreach (var later in line.SelectMany(t => t.Methods).Where(m => m.HasBody && !m.IsConstructor && m.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "SetScriptedProvider" })))
                        foreach (var put in later.Body.Instructions.Where(i => i.OpCode == OpCodes.Ldftn && ((MethodReference)i.Operand).ReturnType.Name == "InputState"))
                            if (((MethodReference)put.Operand).Resolve() is { } code && line.Contains(code.DeclaringType) && !each.Any(e => e.Code == code)) each.Add(new Val('d', 0, code, null, it));
                    scripts += each.Count;
                    foreach (var when in wizards)
                    {
                        foreach (var one in each.Where(e => e.Code != null))
                        {
                            var walk = new Walk(tests, fromStart, when.Value, host);
                            var its = fields;
                            walk.Run(one.Code!, Start(one), ref its);
                            Add(walk, when.Key, type.Name);
                        }
                        var tick = line.SelectMany(t => t.Methods).First(m => m.Name == "Tick" && m.Parameters.Count == 1);
                        var phase = tick.DeclaringType.Fields.FirstOrDefault(f => f.Name == "_phase" && tick.DeclaringType.Name == "SoakSession");
                        for (int at = 0; at < (phase == null ? 1 : when.Value.IsNull ? 3 : 4); at++) // Start, Join, Hub, Play
                        {
                            if (phase == null && !when.Value.IsNull) break; // further than its first Tick only a run can tell
                            var walk = new Walk(tests, fromStart, when.Value, host);
                            var its = new Dictionary<string, Val>(fields);
                            if (phase != null) its[NameOf(phase)] = Number(at);
                            walk.Run(tick, new[] { it, Unknown }, ref its);
                            Add(walk, when.Key, type.Name);
                        }
                    }
                }
            }
            if (gone == 0 || scripts == 0) yield return "no test, or none with a script, was found to look through: tools/PatchCheck/TooEarly.cs";
            foreach (string test in unfinished) yield return $"{test} was not gone through to its end: more than {MostSteps} steps of its code. Nothing is said about it; raise MostSteps in tools/PatchCheck/TooEarly.cs";
            foreach (var fault in found.OrderBy(f => f.Key, StringComparer.Ordinal))
                yield return $"{fault.Key}: {string.Join(", ", fault.Value.Take(4).ToArray())}{(fault.Value.Count > 4 ? $" and {fault.Value.Count - 4} more" : "")}. It would end the run: ask first whether it is its turn, or whether they are there";
        }

        /// <summary>null, or what this check does not see.</summary>
        internal static string? FindsFaults()
        {
            var own = Opened.Of(typeof(TooEarly).Assembly.Location).GetTypes().First(type => type.Name == nameof(TooEarly)).NestedTypes;
            List<string> Of_(string name) => Of(own.Where(type => type.Name == name).ToList(), "WolMultiplayer.PatchCheck.TooEarly/", new HashSet<string> { "fsm", "assignedSkills" }).ToList();
            var early = Of_(nameof(TakesFirst));
            if (!early.Any(fault => fault.Contains("KeepCold > TakesFirst.Wizard") && fault.Contains("at the title"))) return "that a test's script takes a wizard at the title screen";
            if (!early.Any(fault => fault.Contains("KeepCold: ") && fault.Contains("Start has not run"))) return "that a test's script asks for the arcana of a wizard that has none yet";
            var right = Of_(nameof(AsksFirst));
            return right.Count > 0 ? "that a test's script asks first whether it is its turn: " + right[0] : null;
        }

        // For FindsFaults: RefusedColdProof as it was in the runs that ended at the title, and as it is.
        private interface IAutoTestScenario { void Tick(float now); }
        private interface IScenarioHost { bool IsHostRole { get; } }
        private sealed class InputState { }
        private sealed class Cooldown { internal int Charges = 0; }
        private sealed class Skill { internal readonly Cooldown Cooldown = new Cooldown(); }
        private sealed class Player { internal readonly object? fsm = null; internal readonly Skill[]? assignedSkills = null; }
        private static class GameController { internal static readonly Player[]? playerScripts = null; }
        private static class InputCapture { internal static void SetScriptedProvider(Func<InputState>? asked) { } }

        private abstract class Script : IAutoTestScenario
        {
            protected bool Keeps;
            protected Script(IScenarioHost test) { if (!test.IsHostRole) InputCapture.SetScriptedProvider(Poll); }
            public void Tick(float now) => Keeps = now > 100f;
            private InputState Poll()
            {
                KeepCold();
                return new InputState();
            }
            protected abstract void KeepCold();
        }

        private sealed class TakesFirst : Script
        {
            private TakesFirst(IScenarioHost test) : base(test) { }
            private static Player Wizard(int slot) => GameController.playerScripts![slot];
            protected override void KeepCold()
            {
                var wizard = Wizard(1);
                if (wizard == null) return;
                var cooldown = wizard.assignedSkills![5].Cooldown;
                if (Keeps) cooldown.Charges = 0;
            }
        }

        private sealed class AsksFirst : Script
        {
            private AsksFirst(IScenarioHost test) : base(test) { }
            protected override void KeepCold()
            {
                if (GameController.playerScripts is { } all && all[0] != null && all[0].fsm != null) all[0].assignedSkills![5].Cooldown.Charges = 1;
                if (Keeps) GameController.playerScripts![1].assignedSkills![5].Cooldown.Charges = 0;
            }
        }

        private static Val[] Start(Val each) => (each.Code!.HasThis ? new[] { each.Of! } : new Val[0]).Concat(each.Code.Parameters.Select(_ => Unknown)).ToArray();
    }
}

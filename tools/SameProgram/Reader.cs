using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.SameProgram
{
    /// <summary>
    /// Goes through the methods of one build of the mod and says of each, step by step, what it reads, writes, calls and where it jumps. A read through FieldRef or FieldInfo.GetValue, a write through
    /// SetValue and a call through MethodInfo.Invoke are said like the direct one of the same member of the same class.
    /// </summary>
    internal sealed class Reader
    {
        private const string Harmony = "HarmonyLib.AccessTools";
        internal readonly ModuleDefinition Mod;
        internal readonly HashSet<string> NotUnderstood = new HashSet<string>();
        internal int Reads, Writes, Calls; // through a lookup by name
        private int _gathers;
        private Value _returned;
        private readonly HashSet<string> _several = new HashSet<string>(); // fields that get one lookup here and another there
        private readonly Dictionary<string, Value> _holders = new Dictionary<string, Value>(); // the static fields of the mod that hold a lookup

        internal Reader(ModuleDefinition mod)
        {
            Mod = mod;
            // wherever a static field gets a lookup; one holder may be made of another one
            var makers = TypesOf(mod).SelectMany(t => t.Methods).Where(m => m.HasBody && m.Body.Instructions.Any(i => i.OpCode.Code == Code.Stsfld && HoldsLookups((FieldReference)i.Operand))).ToList();
            for (_gathers = 2; _gathers > 0; _gathers--)
                foreach (var maker in makers) Steps(maker, out _);
            foreach (string name in _several) _holders.Remove(name);
            Reads = Writes = Calls = 0;
        }

        internal static IEnumerable<TypeDefinition> TypesOf(ModuleDefinition module) => module.Types.SelectMany(WithNested);
        private static IEnumerable<TypeDefinition> WithNested(TypeDefinition type) => new[] { type }.Concat(type.NestedTypes.SelectMany(WithNested));

        /// <summary>The compiler numbers what it makes (lambdas, local functions, iterators) by the place of the method in its class, which moves when a field before it goes.</summary>
        internal static string Name(string name)
        {
            name = Regex.Replace(name, @"__\d+_(\d+)", "__#_$1");
            name = Regex.Replace(name, @"__\d+(?![_\d#])", "__#");
            name = Regex.Replace(name, @"(DisplayClass)\d+_", "$1#_");
            return Regex.Replace(name, @"\|\d+_", "|#_");
        }

        internal static bool IsGame(ModuleDefinition module) => module.Name.StartsWith("Assembly-CSharp", StringComparison.Ordinal);

        private static bool IsGameMember(MemberReference member) => member.DeclaringType.Resolve() is { } type && IsGame(type.Module);

        private static IEnumerable<TypeDefinition> Upwards(TypeReference type)
        {
            for (var at = type?.Resolve(); at != null; at = at.BaseType?.Resolve()) yield return at;
        }

        private static FieldDefinition FieldOf(TypeReference type, string name) => Upwards(type).SelectMany(t => t.Fields).FirstOrDefault(f => f.Name == name);

        private static MethodDefinition MethodOf(TypeReference type, string name, string[] takes) =>
            Upwards(type).SelectMany(t => t.Methods).FirstOrDefault(m => m.Name == name && (takes == null || m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(takes)));

        private static string NameOf(FieldReference field) => Name((field.Resolve()?.DeclaringType ?? field.DeclaringType).FullName + "::" + field.Name);

        /// <summary>The compiler names the method that was there first, a lookup the one that overrides it. Called by the object's type both are the same.</summary>
        private static MethodDefinition First(MethodDefinition method)
        {
            while (method != null && method.IsVirtual && !method.IsNewSlot)
            {
                var above = Upwards(method.DeclaringType.BaseType).SelectMany(t => t.Methods).FirstOrDefault(m => m.IsVirtual && m.Name == method.Name && !m.HasGenericParameters
                    && m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(method.Parameters.Select(p => p.ParameterType.FullName)));
                if (above == null) break;
                method = above;
            }
            return method;
        }

        private static string NameOf(MethodReference method)
        {
            string Of(IEnumerable<TypeReference> types) => "<" + string.Join(",", types.Select(t => t.FullName)) + ">";
            var plain = method.GetElementMethod();
            return Name((First(plain.Resolve())?.DeclaringType ?? plain.DeclaringType).FullName + (method.DeclaringType is GenericInstanceType type ? Of(type.GenericArguments) : "") + "::" + method.Name
                + (method is GenericInstanceMethod made ? Of(made.GenericArguments) : "") + "(" + string.Join(",", method.Parameters.Select(p => p.ParameterType.FullName)) + ")");
        }

        private static Value AddressOf(Value of, FieldReference field, bool byReflection)
        {
            string type = (field.Resolve() ?? field).FieldType.FullName;
            of = Uncast(of, field.DeclaringType);
            var inner = Value.Of((of == null ? "" : (of.Kind == ValueKind.Address ? of.Inner : of) + ".") + "{" + NameOf(field) + "}", type);
            inner.ByReflection = byReflection;
            inner.Is = (field.Resolve() ?? field).FieldType;
            return new Value { Kind = ValueKind.Address, Words = "&" + inner.Words, Inner = inner, Type = type, ByReflection = byReflection, Owner = of };
        }

        /// <summary>A lookup took any object and looked for the member in the class that it was made for; directly the object is cast to that class first. Only a cast to this very class is left out.</summary>
        private static Value Uncast(Value value, TypeReference declares) => value?.Cast != null && value.Type == declares.FullName ? value.Cast : value;

        private static bool HoldsLookups(FieldReference field) => IsLookupType(field.FieldType);
        private static bool IsLookupType(TypeReference type) =>
            type.FullName is "System.Reflection.FieldInfo" or "System.Reflection.MethodInfo" or "System.Type" || type.GetElementType().FullName.StartsWith(Harmony + "/", StringComparison.Ordinal);

        /// <summary>A helper of the mod that looks a name up for its caller.</summary>
        private Value ByHelper(MethodReference called, Value[] given)
        {
            if (!IsLookupType(called.ReturnType) || !(called.Resolve() is { IsStatic: true, HasBody: true } helper) || helper.Module != Mod || _deep > 3) return null;
            _deep++;
            var (reads, writes, calls) = (Reads, Writes, Calls);
            _returned = null;
            Steps(helper, out _, given);
            (Reads, Writes, Calls) = (reads, writes, calls);
            _deep--;
            var found = _returned;
            _returned = null;
            return found != null && IsLookup(found) ? found : null;
        }
        private int _deep;

        private static Value Unboxed(Value value) => value?.Kind == ValueKind.Boxed ? value.Inner : value;

        private static int LocalOf(Instruction line) =>
            line.Operand is VariableDefinition v ? v.Index : int.Parse(line.OpCode.Name.Substring(line.OpCode.Name.LastIndexOf('.') + 1), CultureInfo.InvariantCulture);

        /// <summary>What the method does, and the classes of the game whose static part it sets off by naming something static of them.</summary>
        internal List<string> Steps(MethodDefinition method, out HashSet<string> starts, Value[] with = null)
        {
            var said = new List<string>();
            var named = starts = new HashSet<string>();
            var lines = method.Body.Instructions;
            var place = new Dictionary<Instruction, int>();
            for (int i = 0; i < lines.Count; i++) place[lines[i]] = i;

            // parts that are always gone through from their first line to their last
            var begins = new SortedSet<int> { 0 };
            var caught = new Dictionary<int, string>();
            foreach (var line in lines)
            {
                var targets = line.Operand is Instruction one ? new[] { one } : line.Operand as Instruction[];
                if (targets == null) continue;
                foreach (var target in targets) begins.Add(place[target]);
                if (place[line] + 1 < lines.Count) begins.Add(place[line] + 1);
            }
            foreach (var handler in method.Body.ExceptionHandlers)
            {
                begins.Add(place[handler.TryStart]);
                begins.Add(place[handler.HandlerStart]);
                caught[place[handler.HandlerStart]] = handler.HandlerType.ToString();
                if (handler.FilterStart == null) continue;
                begins.Add(place[handler.FilterStart]);
                caught[place[handler.FilterStart]] = "Filter";
            }
            var order = begins.ToList();
            string Part(int line) => "P" + order.FindLastIndex(b => b <= line);

            var locals = new Dictionary<int, int>(); // numbered as they come: a temporary of the compiler more or less changes the numbers
            string Local(int index) => "l" + (locals.TryGetValue(index, out int known) ? known : locals[index] = locals.Count);
            var kept = new Dictionary<int, Value>(); // locals that hold an address or a lookup
            var once = new HashSet<int>(lines.Where(l => l.OpCode.Name.StartsWith("stloc", StringComparison.Ordinal)).Select(l => LocalOf(l)).GroupBy(i => i).Where(g => g.Count() == 1).Select(g => g.Key));
            once.ExceptWith(lines.Where(l => l.OpCode.Name.StartsWith("ldloca", StringComparison.Ordinal)).Select(l => LocalOf(l)));
            var carried = new Dictionary<int, Value[]>(); // part -> what lies on the stack as it begins; null: not one and the same on every way
            var rewritten = lines.Where(l => l.OpCode.Name.StartsWith("starg", StringComparison.Ordinal)).Select(l => "a" + ((ParameterDefinition)l.Operand).Index).ToList();
            var steady = new HashSet<string>(method.Parameters.Select(p => "a" + p.Index).Except(rewritten));
            var stack = new Stack<Value>();
            bool goesOn = false;

            Value Pop()
            {
                if (stack.Count > 0) return stack.Pop();
                NotUnderstood.Add("an empty stack in " + method.FullName);
                return Value.Of("?");
            }
            void Push(Value value) => stack.Push(value);
            void Say(string words) => said.Add("  " + words);
            // An argument, or an address in one, is the same after the jump: written as what it is, as FieldRef makes the address before the value is known and a direct write after it.
            bool Stays(Value value) => IsLookup(value) || (value.Kind == ValueKind.Address ? value.Owner != null && Stays(value.Owner)
                : value.Cast != null ? Stays(value.Cast) : value.Words == "this" || steady.Contains(value.Words));
            void Carry(params int[] to)
            {
                var values = stack.Reverse().ToArray();
                for (int i = 0; i < values.Length; i++)
                    if (!Stays(values[i]) || to.Any(part => carried.TryGetValue(part, out var there) && (i >= there.Length || there[i]?.Words != values[i].Words)))
                    {
                        Say($"carries {i}: {values[i]}");
                        values[i] = null;
                    }
                foreach (int part in to) carried[part] = values;
            }
            Value Load(Value from)
            {
                if (from.Kind != ValueKind.Address) { Say("read *" + from); return Value.Of("*" + from).AsTold(); }
                if (from.ByReflection) Reads++;
                Say("read " + from.Inner);
                return new Value { Words = from.Inner.Words, Type = from.Inner.Type, Is = from.Inner.Is, ByReflection = from.ByReflection, Told = true };
            }
            void Store(Value to, Value value)
            {
                if (to.Kind == ValueKind.Address && to.ByReflection) Writes++;
                Say((to.Kind == ValueKind.Address ? to.Inner.ToString() : "*" + to) + " = " + value);
            }
            void Names(TypeReference type)
            {
                var of = type.Resolve();
                if (of != null && IsGame(of.Module) && of.Methods.Any(m => m.IsConstructor && m.IsStatic)) named.Add(of.FullName);
            }

            for (int at = 0; at < lines.Count; at++)
            {
                if (begins.Contains(at))
                {
                    if (goesOn && stack.Count > 0) Carry(at);
                    stack.Clear();
                    caught.TryGetValue(at, out string handler);
                    said.Add($"{Part(at)}: {handler}");
                    if (handler == "Catch" || handler == "Filter") Push(Value.Of("the exception"));
                    else if (carried.TryGetValue(at, out var deep)) for (int i = 0; i < deep.Length; i++) Push(deep[i] ?? Value.Of("carried " + i));
                }
                goesOn = true;
                var line = lines[at];
                var code = line.OpCode;
                string name = code.Name;
                object of = line.Operand;
                int Index() => LocalOf(line);

                if (name == "nop" || name == "readonly." || name == "volatile." || name == "unaligned." || name == "tail.") continue;
                if (name == "constrained.") { Say("as a " + Name(of.ToString())); continue; }
                if (name.StartsWith("ldarg", StringComparison.Ordinal))
                {
                    int index = of is ParameterDefinition p ? p.Index : Index() - (method.HasThis ? 1 : 0);
                    var argument = with != null && index >= 0 && index < with.Length ? with[index] : Value.Of(index < 0 ? "this" : "a" + index);
                    Push(name.StartsWith("ldarga", StringComparison.Ordinal) ? new Value { Kind = ValueKind.Address, Words = "&" + argument, Inner = argument } : argument);
                    continue;
                }
                if (name.StartsWith("starg", StringComparison.Ordinal)) { Say($"a{((ParameterDefinition)of).Index} = {Pop()}"); continue; }
                if (name.StartsWith("ldloca", StringComparison.Ordinal)) { var local = Value.Of(Local(Index())); Push(new Value { Kind = ValueKind.Address, Words = "&" + local, Inner = local }); continue; }
                if (name.StartsWith("ldloc", StringComparison.Ordinal)) { Push(kept.TryGetValue(Index(), out var it) ? it : Value.Of(Local(Index()))); continue; }
                if (name.StartsWith("stloc", StringComparison.Ordinal))
                {
                    var value = Pop();
                    if (IsLookup(value) || value.Kind == ValueKind.Address || value.Told && once.Contains(Index())) { kept[Index()] = value; continue; }
                    kept.Remove(Index());
                    Say(Local(Index()) + " = " + value);
                    continue;
                }
                if (name.StartsWith("ldc.", StringComparison.Ordinal))
                {
                    Push(Value.Of(of == null ? name.Replace("ldc.i4.", "").Replace("m1", "-1") : Convert.ToString(of, CultureInfo.InvariantCulture) + (of is float ? "f" : of is double ? "d" : of is long ? "L" : "")));
                    continue;
                }

                switch (name)
                {
                    case "ldnull": Push(Value.Of("null")); continue;
                    case "ldstr": Push(new Value { Kind = ValueKind.Text, Words = "\"" + of + "\"", Type = (string)of }); continue;
                    case "ldtoken": Push(new Value { Words = Name(of.ToString()), Member = of as MemberReference }); continue;
                    case "sizeof": Push(Value.Of("size of " + of)); continue;
                    case "dup": { var value = Pop(); Push(value); Push(value); continue; }
                    case "pop": { var value = Pop(); if (value.Kind != ValueKind.Nothing) Say("leaves " + value); continue; }
                    case "ldsfld":
                    {
                        var field = (FieldReference)of;
                        if (_holders.TryGetValue(NameOf(field), out var holder)) { Push(holder); continue; }
                        Names(field.DeclaringType);
                        Push(Load(AddressOf(null, field, false)));
                        continue;
                    }
                    case "ldsflda": Names(((FieldReference)of).DeclaringType); Push(AddressOf(null, (FieldReference)of, false)); continue;
                    case "stsfld":
                    {
                        var field = (FieldReference)of;
                        var value = Pop();
                        string holder = NameOf(field);
                        if (IsLookup(value))
                        {
                            if (_gathers > 0) { if (_holders.TryGetValue(holder, out var there) && there.Words != value.Words) _several.Add(holder); _holders[holder] = value; }
                            if (_holders.ContainsKey(holder)) continue;
                        }
                        if (_gathers == 0 && value.Words == "null" && _holders.ContainsKey(holder)) continue;
                        Names(field.DeclaringType);
                        Store(AddressOf(null, field, false), value);
                        continue;
                    }
                    case "ldfld": Push(Load(AddressOf(Pop(), (FieldReference)of, false))); continue;
                    case "ldflda": Push(AddressOf(Pop(), (FieldReference)of, false)); continue;
                    case "stfld": { var value = Pop(); var field = (FieldReference)of; Store(AddressOf(Pop(), field, false), IsGameMember(field) ? Uncast(value, field.FieldType) : value); continue; }
                    case "ldobj": Push(Load(Pop())); continue;
                    case "stobj": { var value = Pop(); Store(Pop(), value); continue; }
                    case "initobj": Store(Pop(), Value.Of("default(" + Name(of.ToString()) + ")")); continue;
                    case "box": { var value = Pop(); Push(new Value { Kind = ValueKind.Boxed, Words = $"box<{Name(of.ToString())}>({value})", Inner = value }); continue; }
                    case "castclass":
                    case "unbox.any":
                    {
                        // what came by reflection is an object and has to be cast to what it is; the direct one is that
                        var value = Pop();
                        if (value.ByReflection && IsA(value, of.ToString())) { Push(value); continue; }
                        var cast = Value.Of($"cast<{Name(of.ToString())}>({value})", of.ToString());
                        if (name == "castclass") cast.Cast = value;
                        cast.Told = value.Told;
                        Push(cast);
                        continue;
                    }
                    case "isinst":
                    {
                        var value = Pop();
                        var asked = value.ByReflection && value.Type == of.ToString() ? value : Value.Of($"as<{Name(of.ToString())}>({value})", of.ToString());
                        asked.Told = value.Told;
                        Push(asked);
                        continue;
                    }
                    case "newarr":
                    {
                        var size = Pop();
                        bool arguments = of.ToString() == "System.Object" || of.ToString() == "System.Type";
                        Push(arguments && int.TryParse(size.Words, out int n) ? new Value { Kind = ValueKind.Array, Items = new Value[n] } : Value.Of($"new {Name(of.ToString())}[{size}]"));
                        continue;
                    }
                    case "ldlen": { var length = Value.Of($"System.Array::get_Length()({Pop()})"); length.IsLength = true; Push(length); continue; }
                    case "ldftn": Push(Value.Of("the method " + NameOf((MethodReference)of))); continue;
                    case "ldvirtftn": Push(Value.Of($"the method {NameOf((MethodReference)of)} of {Pop()}")); continue;
                    case "ret":
                    {
                        if (method.ReturnType.FullName == "System.Void") Say("returns");
                        else { var value = Pop(); _returned = _returned != null && _returned.Words != value.Words ? Value.Of("?") : value; Say("returns " + value); }
                        goesOn = false;
                        continue;
                    }
                    case "throw": Say("throws " + Pop()); goesOn = false; continue;
                    case "rethrow": case "endfinally": Say(name); goesOn = false; continue;
                    case "endfilter": Say(name + " " + Pop()); goesOn = false; continue;
                    case "switch":
                    {
                        var targets = (Instruction[])of;
                        Say($"goes by {Pop()} to " + string.Join(" ", targets.Select(t => Part(place[t]))));
                        if (stack.Count > 0) Carry(targets.Select(t => place[t]).Append(at + 1).ToArray());
                        stack.Clear();
                        continue;
                    }
                }

                if (name.StartsWith("ldelema", StringComparison.Ordinal))
                {
                    var index = Pop();
                    var inner = Value.Of($"{Pop()}[{index}]");
                    Push(new Value { Kind = ValueKind.Address, Words = "&" + inner, Inner = inner });
                    continue;
                }
                if (name.StartsWith("ldelem", StringComparison.Ordinal)) { var index = Pop(); var item = Value.Of($"{Pop()}[{index}]").AsTold(); Say("read " + item); Push(item); continue; }
                if (name.StartsWith("stelem", StringComparison.Ordinal))
                {
                    var value = Pop();
                    var index = Pop();
                    var array = Pop();
                    if (array.Items != null && int.TryParse(index.Words, out int i) && i < array.Items.Length) array.Items[i] = value;
                    else Say($"{array}[{index}] = {value}");
                    continue;
                }
                if (name.StartsWith("ldind", StringComparison.Ordinal)) { Push(Load(Pop())); continue; }
                if (name.StartsWith("stind", StringComparison.Ordinal)) { var value = Pop(); Store(Pop(), value); continue; }

                if (of is Instruction goal)
                {
                    string jump = name.EndsWith(".s", StringComparison.Ordinal) ? name.Substring(0, name.Length - 2) : name;
                    string by = "";
                    bool always = jump == "br" || jump == "leave";
                    if (jump == "leave") stack.Clear();
                    else if (!always) { var second = jump == "brtrue" || jump == "brfalse" ? null : Pop(); by = $" {Pop()} {second}"; }
                    if (stack.Count > 0) Carry(always ? new[] { place[goal] } : new[] { place[goal], at + 1 });
                    Say($"{jump}{by} -> {Part(place[goal])}");
                    stack.Clear();
                    goesOn = false; // what lies on the stack is said already
                    continue;
                }

                if (of is MethodReference called)
                {
                    var given = new Value[called.Parameters.Count];
                    for (int i = given.Length - 1; i >= 0; i--) given[i] = Pop();
                    bool makes = name == "newobj";
                    var on = called.HasThis && !makes ? Uncast(Pop(), called.DeclaringType) : null;
                    bool basic = name == "call" && on != null && called.Resolve() is { IsVirtual: true, DeclaringType: { IsValueType: false } }; // base.Method()
                    if (IsGameMember(called)) for (int i = 0; i < given.Length; i++) given[i] = Uncast(given[i], called.Parameters[i].ParameterType);
                    if ((Lookup(called, given) ?? ByHelper(called, given)) is { } found) { Push(found); continue; }
                    if (Through(called, on, given) is { } through)
                    {
                        if (through.Kind == ValueKind.Address) { Push(through); continue; }               // FieldRef: read or written by what comes next
                        if (called.Name == "GetValue") { Push(Load(through.Inner)); continue; }
                        if (called.Name == "SetValue") { Store(through.Inner, Unboxed(given[1])); continue; }
                        Calls++;
                        Say("call " + through);
                        Push(through);
                        continue;
                    }
                    if (called.Resolve() is { IsStatic: true } || makes) Names(called.DeclaringType);
                    string words = (makes ? "new " : basic ? "base " : "") + NameOf(called) + "(" + string.Join("; ", (on == null ? given : given.Prepend(on)).Select(v => v.ToString())) + ")";
                    bool length = words.StartsWith("System.Array::get_Length()(", StringComparison.Ordinal);
                    if (!length) Say("call " + words); // as ldlen
                    if (!makes && called.ReturnType.FullName == "System.Void") continue;
                    var result = Value.Of(words, (makes ? called.DeclaringType : called.ReturnType).FullName);
                    result.Told = !length;
                    Push(result);
                    continue;
                }

                if (code.StackBehaviourPop == StackBehaviour.Pop1_pop1) { var second = Pop(); Push(Value.Of($"({Pop()} {name} {second})")); continue; }
                if (code.StackBehaviourPop == StackBehaviour.Pop1 && name == "conv.i4" && stack.Count > 0 && stack.Peek().IsLength) { continue; }
                if (code.StackBehaviourPop == StackBehaviour.Pop1) { Push(Value.Of($"{name}({Pop()})")); continue; }
                NotUnderstood.Add(name + " in " + method.FullName);
            }
            return said;
        }

        /// <summary>What a lookup gave is an object; a cast to what it is anyway, or to what that is made of, asks nothing.</summary>
        private static bool IsA(Value value, string type) => value.Type == type || type == "System.Array" && value.Is is ArrayType || value.Is != null && !(value.Is is ArrayType) && Upwards(value.Is).Any(t => t.FullName == type);

        private static bool IsLookup(Value value) => value.Kind is ValueKind.FieldByName or ValueKind.MethodByName or ValueKind.FieldRef or ValueKind.StaticFieldRef || value.Kind == ValueKind.TypeOf && value.ByReflection;

        /// <summary>The member that AccessTools or typeof is asked for, or null: another call, or one whose names are not written there.</summary>
        private static Value Lookup(MethodReference called, Value[] given)
        {
            if (called.DeclaringType.FullName == "System.Type" && called.Name == "GetTypeFromHandle")
                return new Value { Kind = ValueKind.TypeOf, Words = "typeof(" + given[0] + ")", Member = given[0].Member };
            if (called.DeclaringType.FullName != Harmony) return null;
            string name = given.FirstOrDefault(v => v.Kind == ValueKind.Text)?.Type;
            if (name == null)
            {
                // a ref made of a field that was looked up before
                if (given.Length != 1 || given[0].Kind != ValueKind.FieldByName || !called.Name.EndsWith("FieldRefAccess", StringComparison.Ordinal)) return null;
                var known = (FieldDefinition)given[0].Member;
                return new Value { Kind = known.IsStatic ? ValueKind.StaticFieldRef : ValueKind.FieldRef, Words = "ref " + NameOf(known), Member = known };
            }
            var type = given[0].Kind == ValueKind.TypeOf ? given[0].Member as TypeReference : null;
            var made = (called as GenericInstanceMethod)?.GenericArguments;
            if (type == null && given[0].Kind == ValueKind.Text && made?.Count == 2) type = made[0];
            if (type == null) return null;
            switch (called.Name)
            {
                case "Field":
                case "DeclaredField":
                    return FieldOf(type, name) is { } field ? new Value { Kind = ValueKind.FieldByName, Words = "field " + NameOf(field), Member = field } : null;
                case "FieldRefAccess":
                    return FieldOf(type, name) is { } own ? new Value { Kind = ValueKind.FieldRef, Words = "ref " + NameOf(own), Member = own } : null;
                case "StaticFieldRefAccess":
                    return !(FieldOf(type, name) is { } shared) ? null : called.ReturnType.IsByReference ? AddressOf(null, shared, true)
                        : new Value { Kind = ValueKind.StaticFieldRef, Words = "static ref " + NameOf(shared), Member = shared };
                case "PropertyGetter":
                case "PropertySetter":
                case "DeclaredPropertyGetter":
                case "DeclaredPropertySetter":
                    return MethodOf(type, (called.Name.EndsWith("Getter", StringComparison.Ordinal) ? "get_" : "set_") + name, null) is { } half ? new Value { Kind = ValueKind.MethodByName, Words = "method " + NameOf(half), Member = half } : null;
                case "Inner":
                    return type.Resolve()?.NestedTypes.FirstOrDefault(t => t.Name == name) is { } inner ? new Value { Kind = ValueKind.TypeOf, Words = "typeof(" + Name(inner.FullName) + ")", Member = inner, ByReflection = true } : null;
                case "Method":
                case "DeclaredMethod":
                    var takes = given.Length > 2 && given[2].Items != null && given[2].Items.All(i => i?.Member is TypeReference) ? given[2].Items.Select(i => ((TypeReference)i.Member).FullName).ToArray() : null;
                    return MethodOf(type, name, takes) is { } method ? new Value { Kind = ValueKind.MethodByName, Words = "method " + NameOf(method), Member = method } : null;
                default: return null;
            }
        }

        /// <summary>What is read, written or called through a lookup, or null. Of GetValue and SetValue: the address, as Inner.</summary>
        private static Value Through(MethodReference called, Value on, Value[] given)
        {
            if (on == null) return null;
            if (on.Kind == ValueKind.FieldRef && called.Name == "Invoke") return AddressOf(given[0], (FieldDefinition)on.Member, true);
            if (on.Kind == ValueKind.StaticFieldRef && called.Name == "Invoke") return AddressOf(null, (FieldDefinition)on.Member, true);
            if (on.Kind == ValueKind.FieldByName && (called.Name == "GetValue" || called.Name == "SetValue" && given.Length == 2))
            {
                var field = (FieldDefinition)on.Member;
                return new Value { Inner = AddressOf(field.IsStatic ? null : given[0], field, true) };
            }
            if (on.Kind != ValueKind.MethodByName || called.Name != "Invoke" || given.Length != 2 || given[1].Items == null && given[1].Words != "null") return null;
            var method = (MethodDefinition)on.Member;
            var takes = (given[1].Items ?? new Value[0]).Select((v, i) => (i < method.Parameters.Count ? Uncast(Unboxed(v), method.Parameters[i].ParameterType) : Unboxed(v))?.ToString() ?? "null");
            if (method.HasThis) takes = takes.Prepend(given[0].ToString());
            bool gives = method.ReturnType.FullName != "System.Void";
            return new Value { Kind = gives ? ValueKind.Plain : ValueKind.Nothing, Words = Value.Of(NameOf(method) + "(" + string.Join("; ", takes) + ")").Words, Type = method.ReturnType.FullName, Is = method.ReturnType, ByReflection = true, Told = true };
        }
    }
}

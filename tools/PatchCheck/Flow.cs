using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Where a value of the mod comes from and where it goes, for values that can hold a part of a type (FieldInfo, MethodInfo, Type ...) or a text: through locals, fields, arguments,
    // results, arrays, lists, lambdas and steps (coroutines). It does not ask which object a field belongs to, nor in which order things happen: it finds too many ways rather than too few.
    internal sealed class Flow
    {
        internal sealed class Node
        {
            public MethodDefinition? In; // the method, for the value of an instruction
            public Instruction? Made;    // the instruction that makes it
            public string Name = "";     // else: a field, an argument, a result
            public readonly List<Node> From = new List<Node>(), To = new List<Node>();
            public readonly List<Use> Uses = new List<Use>();
        }

        /// <summary>An instruction that takes the value, and as what: 0 = the object itself or the first argument of a static method.</summary>
        internal sealed class Use
        {
            public MethodDefinition In = null!;
            public Instruction Step = null!;
            public int At;
        }

        internal readonly Dictionary<Instruction, List<Node>[]> Inputs = new Dictionary<Instruction, List<Node>[]>();
        private readonly Dictionary<Instruction, Node> _values = new Dictionary<Instruction, Node>();
        private readonly Dictionary<object, Node> _others = new Dictionary<object, Node>(), _results = new Dictionary<object, Node>();
        private readonly Dictionary<MethodDefinition, List<MethodDefinition>> _overrides = new Dictionary<MethodDefinition, List<MethodDefinition>>();

        internal Flow(IEnumerable<TypeDefinition> types)
        {
            var all = types.ToList();
            foreach (var method in all.SelectMany(type => type.Methods).Where(one => one.IsVirtual && !one.IsNewSlot))
                for (var above = Of(method.DeclaringType.BaseType); above != null; above = Of(above.BaseType))
                    foreach (var same in above.Methods.Where(one => one.IsVirtual && one.Name == method.Name && one.Parameters.Count == method.Parameters.Count))
                    {
                        if (!_overrides.TryGetValue(same, out var list)) _overrides[same] = list = new List<MethodDefinition>();
                        list.Add(method);
                    }
            foreach (var method in all.SelectMany(type => type.Methods).Where(one => one.HasBody)) Read(method);
        }

        internal Node? Value(Instruction step) => _values.TryGetValue(step, out var node) ? node : null;

        /// <summary>Everything that this value can come from or go to.</summary>
        internal static List<Node> Reach(IEnumerable<Node> start, bool back)
        {
            var seen = new HashSet<Node>(start);
            var open = new Queue<Node>(seen);
            while (open.Count > 0)
                foreach (var next in back ? open.Dequeue().From : open.Dequeue().To)
                    if (seen.Add(next)) open.Enqueue(next);
            return seen.ToList();
        }

        internal IEnumerable<Node> All => _values.Values.Concat(_others.Values).Concat(_results.Values);

        private static TypeDefinition? Of(TypeReference? type) => type?.GetElementType() as TypeDefinition;

        // Two stacks that meet can hold different values: each place holds all of them.
        private void Read(MethodDefinition method)
        {
            var body = method.Body;
            var stacks = new Dictionary<Instruction, List<Node>[]>();
            var open = new Stack<Instruction>();
            void Meet(Instruction? at, List<Node>[] stack)
            {
                if (at == null) return;
                if (!stacks.TryGetValue(at, out var there)) { stacks[at] = stack.Select(one => one.ToList()).ToArray(); open.Push(at); return; }
                bool more = false;
                for (int i = 0; i < there.Length && i < stack.Length; i++)
                    foreach (var one in stack[i])
                        if (!there[i].Contains(one)) { there[i].Add(one); more = true; }
                if (more) open.Push(at);
            }
            Meet(body.Instructions.FirstOrDefault(), new List<Node>[0]);
            foreach (var handler in body.ExceptionHandlers)
            {
                var none = handler.HandlerType == ExceptionHandlerType.Catch || handler.HandlerType == ExceptionHandlerType.Filter ? new[] { new List<Node>() } : new List<Node>[0];
                Meet(handler.HandlerStart, none);
                if (handler.FilterStart != null) Meet(handler.FilterStart, none);
            }
            while (open.Count > 0)
            {
                var step = open.Pop();
                var stack = stacks[step].ToList();
                int pops = Lookups.Pops(step);
                if (step.OpCode.Code == Code.Ret) pops = stack.Count;
                if (pops > stack.Count) pops = stack.Count;
                var taken = stack.GetRange(stack.Count - pops, pops).ToArray();
                stack.RemoveRange(stack.Count - pops, pops);
                Inputs[step] = taken;
                if (step.OpCode.Code == Code.Dup) { stack.Add(taken[0]); stack.Add(taken[0]); }
                else if (Lookups.Pushes(step) > 0)
                {
                    if (!_values.TryGetValue(step, out var made)) _values[step] = made = new Node { In = method, Made = step };
                    stack.Add(new List<Node> { made });
                }
                var flow = step.OpCode.FlowControl;
                if (step.Operand is Instruction target) Meet(target, step.OpCode.Code == Code.Leave || step.OpCode.Code == Code.Leave_S ? new List<Node>[0] : stack.ToArray());
                if (step.Operand is Instruction[] targets) foreach (var one in targets) Meet(one, stack.ToArray());
                if (flow != FlowControl.Branch && flow != FlowControl.Return && flow != FlowControl.Throw) Meet(step.Next, stack.ToArray());
            }
            foreach (var step in body.Instructions) if (Inputs.TryGetValue(step, out var taken)) Join(method, step, taken);
        }

        private void Join(MethodDefinition method, Instruction step, List<Node>[] taken)
        {
            for (int i = 0; i < taken.Length; i++)
                foreach (var one in taken[i]) one.Uses.Add(new Use { In = method, Step = step, At = i });
            var made = Value(step);
            switch (step.OpCode.Code)
            {
                case Code.Castclass: case Code.Isinst: case Code.Box: case Code.Unbox: case Code.Unbox_Any: Link(taken[0], made!); return;
                case Code.Ldelem_Ref: case Code.Ldelem_Any: case Code.Ldind_Ref: case Code.Ldobj: Link(taken[0], made!); return;
                case Code.Stelem_Ref: case Code.Stelem_Any: PutInto(taken[2], taken[0]); return;
                case Code.Stind_Ref: case Code.Stobj: PutInto(taken[1], taken[0]); return;
                case Code.Ret: if (taken.Length > 0) Link(taken[0], Result(method)); return;
                case Code.Ldftn: case Code.Ldvirtftn: if (step.Operand is MethodReference lambda && lambda.GetElementMethod() is MethodDefinition own) Link(Result(own), made!); return; // calling it gives that
            }
            string name = step.OpCode.Name;
            if (step.Operand is FieldReference field && Resolved(field) is { } known && MayHold(field.FieldType))
            {
                if (name.StartsWith("st", StringComparison.Ordinal)) Link(taken[taken.Length - 1], Other(known, known.Name));
                else Link(Other(known, known.Name), made!);
            }
            else if (LocalOf(method, step) is { } local && MayHold(local.VariableType))
            {
                if (name.StartsWith("st", StringComparison.Ordinal)) Link(taken[0], Other(local, "a local"));
                else Link(Other(local, "a local"), made!);
            }
            else if (ArgumentOf(method, step) is { } argument && MayHold(argument.ParameterType))
            {
                if (name.StartsWith("st", StringComparison.Ordinal)) Link(taken[0], Other(argument, argument.Name));
                else Link(Other(argument, argument.Name), made!);
            }
            else if (step.Operand is MethodReference called && step.OpCode.FlowControl == FlowControl.Call) Call(called, step, taken, made);
        }

        private void Call(MethodReference called, Instruction step, List<Node>[] taken, Node? made)
        {
            int first = taken.Length - called.Parameters.Count; // 1 if the object stands before the arguments
            if (called.GetElementMethod() is MethodDefinition own && own.HasBody || called.GetElementMethod() is MethodDefinition { IsAbstract: true })
            {
                own = (MethodDefinition)called.GetElementMethod();
                foreach (var one in new[] { own }.Concat(_overrides.TryGetValue(own, out var others) ? others : new List<MethodDefinition>()))
                {
                    for (int i = 0; i < one.Parameters.Count; i++)
                        if (MayHold(one.Parameters[i].ParameterType)) Link(taken[first + i], Other(one.Parameters[i], one.Parameters[i].Name));
                    if (made != null && !own.IsConstructor) Link(Result(one), made);
                }
                // A step (coroutine, yield) is an object of a class of its own, which holds what it gives.
                if (made != null && own.IsConstructor && own.DeclaringType.Fields.FirstOrDefault(one => one.Name == "<>2__current") is { } current && MayHold(current.FieldType)) Link(Other(current, current.Name), made);
                return;
            }
            if (Reflected.IsLookup(called) || Reflected.IsUse(called) || called.ReturnType.FullName == "System.String" || called.ReturnType.FullName == "System.Type" && called.Name != "GetTypeFromHandle") return; // something new begins here
            // Of another library: what is given in can lie in the object afterwards, can come out again, and can be given to each lambda that goes in with it.
            if (made != null && MayHold(called.ReturnType))
                foreach (var one in taken) foreach (var node in one) if (CanHold(node)) Link(node, made);
            if (first == 1 && called.DeclaringType.Name != "String")
                for (int i = 1; i < taken.Length; i++) PutInto(taken[i].Where(CanHold).ToList(), taken[0]);
            for (int i = first; i < taken.Length; i++) // TryGetValue(key, out it)
                if (called.Parameters[i - first].ParameterType is ByReferenceType && first == 1)
                    PutInto(taken[0].Where(CanHold).ToList(), taken[i].Where(CanHold).ToList());
            foreach (var given in taken.SelectMany(one => one))
                if (given.Made?.OpCode.Code == Code.Newobj || given.Made?.Operand is FieldReference)
                    foreach (var lambda in Lambdas(given))
                        foreach (var argument in lambda.Parameters.Where(one => MayHold(one.ParameterType)))
                            foreach (var node in taken.SelectMany(one => one)) if (node != given && CanHold(node)) Link(node, Other(argument, argument.Name));
        }

        /// <summary>Whether this value can be a part of a type or hold one. A text, a number and a wizard are none, whatever they are handed in with.</summary>
        internal static bool CanHold(Node node)
        {
            if (!(node.Made is { } step)) return true;
            if (step.Operand is MethodReference called) return step.OpCode.Code != Code.Newobj ? step.OpCode.Code == Code.Ldftn || step.OpCode.Code == Code.Ldvirtftn || MayHold(called.ReturnType) : MayHold(called.DeclaringType);
            if (step.Operand is FieldReference field) return MayHold(field.FieldType);
            if (LocalOf(node.In!, step) is { } local) return MayHold(local.VariableType);
            if (step.OpCode.Name.StartsWith("ldarg", StringComparison.Ordinal)) return ArgumentOf(node.In!, step) is { } argument && MayHold(argument.ParameterType);
            switch (step.OpCode.Code)
            {
                case Code.Ldtoken: case Code.Ldelem_Ref: case Code.Ldelem_Any: case Code.Ldind_Ref: case Code.Ldobj: return true;
                case Code.Castclass: case Code.Isinst: case Code.Unbox_Any: case Code.Newarr: return MayHold((TypeReference)step.Operand);
            }
            return false;
        }

        private IEnumerable<MethodDefinition> Lambdas(Node given)
        {
            if (given.Made!.OpCode.Code == Code.Newobj && Inputs.TryGetValue(given.Made, out var taken) && taken.Length == 2)
                return taken[1].Select(one => one.Made?.Operand).OfType<MethodReference>().Select(one => one.GetElementMethod()).OfType<MethodDefinition>();
            // kept in a field for the next time, as the compiler does with a lambda that needs nothing from outside
            if (given.Made.Operand is FieldReference { Name: var name } field && name.StartsWith("<>9__", StringComparison.Ordinal) && Resolved(field) is { } known && _others.TryGetValue(known, out var place))
                return place.From.Where(one => one.Made?.OpCode.Code == Code.Newobj).ToList().SelectMany(Lambdas);
            return new MethodDefinition[0];
        }

        // An array or a list: what goes in lies there for everybody who has it.
        private void PutInto(List<Node> values, List<Node> box)
        {
            if (values.Count == 0) return;
            foreach (var one in box)
            {
                Link(values, one);
                foreach (var above in one.From.ToList())
                    if (above.Made == null) Link(values, above);
            }
        }

        private Node Other(object key, string name) => _others.TryGetValue(key, out var node) ? node : _others[key] = new Node { Name = name };
        private Node Result(MethodDefinition method) => _results.TryGetValue(method, out var node) ? node : _results[method] = new Node { Name = method.Name + "()" };
        private static void Link(List<Node> from, Node to) { foreach (var one in from) Link(one, to); }
        private static void Link(Node from, Node to)
        {
            if (from == to || from.To.Contains(to)) return;
            from.To.Add(to);
            to.From.Add(from);
        }

        private static FieldDefinition? Resolved(FieldReference field) =>
            field as FieldDefinition ?? (field.DeclaringType.GetElementType() as TypeDefinition)?.Fields.FirstOrDefault(one => one.Name == field.Name);

        private static VariableDefinition? LocalOf(MethodDefinition method, Instruction step)
        {
            if (step.Operand is VariableDefinition named) return named;
            int at = step.OpCode.Code - Code.Ldloc_0;
            if (at < 0 || at > 3) at = step.OpCode.Code - Code.Stloc_0;
            return at >= 0 && at <= 3 ? method.Body.Variables[at] : null;
        }

        private static ParameterDefinition? ArgumentOf(MethodDefinition method, Instruction step)
        {
            if (step.Operand is ParameterDefinition named) return named;
            int at = step.OpCode.Code - Code.Ldarg_0;
            if (at < 0 || at > 3) return null;
            if (method.HasThis) at--;
            return at >= 0 && at < method.Parameters.Count ? method.Parameters[at] : null;
        }

        private static readonly HashSet<string> Holders = new HashSet<string>
        {
            "System.Object", "System.String", "System.Type", "System.Array", "System.Delegate", "System.Collections.IEnumerable", "System.Collections.IEnumerator", "System.Collections.IList",
            "System.Collections.ICollection", "System.Collections.ArrayList", "System.Collections.IDictionary", "System.Collections.DictionaryEntry", "System.Reflection.ICustomAttributeProvider",
        };

        private static bool MayHold(TypeReference type)
        {
            switch (type)
            {
                case GenericParameter _: return true;
                case GenericInstanceType filled: return filled.GenericArguments.Any(MayHold);
                case TypeSpecification inside: return MayHold(inside.ElementType);
            }
            return Holders.Contains(type.FullName) || Reflected.IsPart(type);
        }
    }
}

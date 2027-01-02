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
    // The mod and its tests find the game's methods and fields by name. A name that is gone gives null, or an exception as the class is first used. A name that
    // two methods have throws: parry-relic ended at its first line, because RockDebrisEmitter has two EmitSingle (2026-12-28_18-55-24). The patches of the mod
    // are put on in Check.cs, but not what tests patch, nor what is looked up when it is first needed. So every call of AccessTools and HarmonyMethod with a
    // type and a name that stand in the code is made here once: it has to find one, and the right kind. Also through a helper that hands on its arguments, as Own(name).
    // What takes its type or name from a variable otherwise is counted.
    internal static class Lookups
    {
        // Class.Method Type.name, and why it may find nothing.
        private static readonly Dictionary<string, string> Reviewed = new Dictionary<string, string>
        {
            { "AttackTouchSync..cctor MulticastDelegate.prev", "only the game's Mono has it, and the mod does without where it is missing" },
        };

        internal sealed class Found
        {
            public readonly List<string> Faults = new List<string>(), Open = new List<string>();
            public int Judged;
            public readonly Dictionary<string, FieldInfo> Fields = new Dictionary<string, FieldInfo>();
            public readonly Dictionary<MethodDefinition, List<Handed>> Helpers = new Dictionary<MethodDefinition, List<Handed>>();
        }

        // A lookup in a helper that takes its type or name from an argument of the helper.
        internal sealed class Handed
        {
            public string Called = "";
            public object?[] Values = new object?[0];
            public Type[] Generics = new Type[0];
        }

        internal sealed class Parameter { public int Number; }

        internal static List<string> Faults(Assembly mod, string dll)
        {
            var found = Read(mod, File.ReadAllBytes(dll), type => true);
            Console.WriteLine($"{found.Judged} lookups by name judged, {found.Open.Count} take their type or name from a variable");
            if (Environment.GetEnvironmentVariable("LOOKUPS") != null) foreach (string open in found.Open) Console.WriteLine("  open: " + open);
            var faults = found.Faults.Where(fault => !Reviewed.Keys.Any(key => fault.StartsWith(key + ": ", StringComparison.Ordinal))).ToList();
            faults.AddRange(Reviewed.Keys.Where(key => !found.Faults.Any(fault => fault.StartsWith(key + ": ", StringComparison.Ordinal))
                && (Builds.IsForTests(mod) || !Reviewed[key].StartsWith(Builds.DebugOnly, StringComparison.Ordinal))).Select(key => $"Lookups.cs: {key} finds one, or is not there any more"));
            return faults;
        }

        internal static Found Read(Assembly mod, byte[] dll, Func<TypeDefinition, bool> wanted)
        {
            var found = new Found();
            var methods = ModuleDefinition.ReadModule(new MemoryStream(dll)).GetTypes().Where(wanted).SelectMany(type => type.Methods).Where(one => one.HasBody).ToList();
            foreach (var method in methods)
                {
                    var code = method.Body.Instructions;
                    for (int i = 0; i < code.Count; i++)
                        if (code[i].Operand is MethodReference called && (called.DeclaringType.Name == nameof(AccessTools) && called.Parameters.Any(p => p.ParameterType.Name == "String")
                            || called.DeclaringType.Name == nameof(HarmonyMethod) && called.Name == ".ctor" && called.Parameters.Count >= 2 && called.Parameters[1].ParameterType.Name == "String"))
                            Judge(mod, method, code, i, called, found);
                }
            foreach (var method in methods)
                for (int i = 0; i < method.Body.Instructions.Count; i++)
                    if (method.Body.Instructions[i].OpCode.FlowControl == FlowControl.Call && method.Body.Instructions[i].Operand is MethodDefinition helper && found.Helpers.TryGetValue(helper, out var hands))
                    {
                        var given = Arguments(method.Body.Instructions, i, helper.Parameters.Count)?.Select(argument => Constant(mod, method, argument)).ToArray();
                        foreach (var one in hands)
                        {
                            var values = given == null ? null : one.Values.Select(value => value is Parameter own ? given[own.Number] : value).ToArray();
                            string where = Outermost(method) + "." + method.Name;
                            if (values == null || values.Any(value => value is Unknown || value is Parameter)) found.Open.Add($"{where}: {one.Called} through {helper.Name}");
                            else Ask(where, one.Called, values, one.Generics, found);
                        }
                    }
            return found;
        }

        private static void Judge(Assembly mod, MethodDefinition method, IList<Instruction> code, int at, MethodReference called, Found found)
        {
            string where = Outermost(method) + "." + method.Name;
            var arguments = Arguments(code, at, called.Parameters.Count);
            object?[]? values = arguments?.Select(argument => Constant(mod, method, argument)).ToArray();
            string name = values?.OfType<string>().FirstOrDefault() ?? "?";
            var generics = new Type[0];
            bool isOpen = values == null || values.Any(value => value is Unknown);
            if (called is GenericInstanceMethod filled)
            {
                isOpen |= filled.GenericArguments.Any(argument => argument.ContainsGenericParameter);
                if (!isOpen) generics = ((MethodInfo)mod.ManifestModule.ResolveMethod(called.MetadataToken.ToInt32())).GetGenericArguments();
            }
            if (!isOpen && values!.Any(value => value is Parameter))
            {
                if (!found.Helpers.TryGetValue(method, out var hands)) found.Helpers[method] = hands = new List<Handed>();
                hands.Add(new Handed { Called = called.Name, Values = values!, Generics = generics });
                return;
            }
            if (isOpen)
            {
                found.Open.Add($"{where}: {called.Name} {name}");
                return;
            }
            Ask(where, called.Name, values!, generics, found);
        }

        private static void Ask(string where, string called, object?[] values, Type[] generics, Found found)
        {
            string? name = values.OfType<string>().FirstOrDefault();
            if (name == null) return; // nothing is asked: a helper that also takes null
            Type? of = values.OfType<Type>().FirstOrDefault() ?? generics.FirstOrDefault();
            string key = $"{where} {of?.Name}.{name}: ";
            var asked = values.OfType<Type[]>().FirstOrDefault();
            found.Judged++;
            try
            {
                object? it;
                switch (called)
                {
                    case ".ctor":
                    case "Method": it = AccessTools.Method(of, name, asked); break;
                    case "DeclaredMethod": it = AccessTools.DeclaredMethod(of, name, asked); break;
                    case "Field": it = AccessTools.Field(of, name); break;
                    case "DeclaredField": it = AccessTools.DeclaredField(of, name); break;
                    case "Property": it = AccessTools.Property(of, name); break;
                    case "PropertyGetter": it = AccessTools.PropertyGetter(of, name); break;
                    case "PropertySetter": it = AccessTools.PropertySetter(of, name); break;
                    case "Inner": it = AccessTools.Inner(of, name); break;
                    case "TypeByName": it = AccessTools.TypeByName(name); break;
                    case "FieldRefAccess":
                    case "StaticFieldRefAccess":
                        var field = AccessTools.Field(of, name);
                        it = field;
                        if (field != null && !Holds(field.FieldType, generics.Last())) found.Faults.Add($"{key}it is a {field.FieldType.Name}, not a {generics.Last().Name}");
                        break;
                    default:
                        found.Judged--;
                        found.Faults.Add($"{key}Lookups.cs does not know {called}");
                        return;
                }
                if (it == null) found.Faults.Add($"{key}there is none, asked by {called}");
                else if (it is FieldInfo asksFor) found.Fields[key] = asksFor;
            }
            catch (AmbiguousMatchException)
            {
                found.Faults.Add($"{key}there are several, so {called} throws: say the types of its parameters");
            }
        }

        private static bool Holds(Type field, Type asked) =>
            field == asked || !field.IsValueType && asked.IsAssignableFrom(field) || field.IsEnum && Enum.GetUnderlyingType(field) == asked;

        /// <summary>Class.Method, also for a step or a lambda, which is a class or a method of its own.</summary>
        internal static string NameOf(MethodDefinition method) => Outermost(method) + "." + method.Name;

        internal static string Outermost(Type type)
        {
            while (type.DeclaringType != null && type.Name.StartsWith("<", StringComparison.Ordinal)) type = type.DeclaringType;
            return type.Name;
        }

        private static string Outermost(MethodDefinition method)
        {
            var type = method.DeclaringType;
            while (type.DeclaringType != null && type.Name.StartsWith("<", StringComparison.Ordinal)) type = type.DeclaringType;
            return type.Name;
        }

        // The instructions of each argument, or null where they do not stand one after another.
        internal static List<List<Instruction>>? Arguments(IList<Instruction> code, int at, int count)
        {
            var all = new List<List<Instruction>>();
            int end = at;
            for (int n = 0; n < count; n++)
            {
                int start = end, wanted = 1;
                while (wanted > 0)
                {
                    if (--start < 0 || code[start].OpCode.FlowControl is FlowControl.Branch or FlowControl.Cond_Branch or FlowControl.Return or FlowControl.Throw) return null;
                    wanted += Pops(code[start]) - Pushes(code[start]);
                }
                if (wanted < 0) return null;
                all.Insert(0, code.Skip(start).Take(end - start).ToList());
                end = start;
            }
            return all;
        }

        internal sealed class Unknown { }

        internal static object? Constant(Assembly mod, MethodDefinition method, List<Instruction> code)
        {
            code = code.Where(line => line.OpCode.Code != Code.Nop).ToList();
            if (code.Count == 1 && code[0].OpCode.Code == Code.Ldnull) return null;
            if (code.Count == 1 && ArgumentOf(method, code[0]) is ParameterDefinition own) return new Parameter { Number = own.Index };
            if (code.Count == 1 && code[0].OpCode.Code == Code.Ldstr) return code[0].Operand;
            if (code.Count == 2 && TypeAt(mod, code, 0) is Type type) return type;
            if (code.Count >= 2 && code[1].OpCode.Code == Code.Newarr && ((TypeReference)code[1].Operand).Name == "Type")
            {
                // new[] { typeof(A), typeof(B).MakeByRefType() }: dup, number, type, store
                var types = new List<Type>();
                for (int i = 2; i < code.Count; i++)
                {
                    if (code[i].OpCode.Code == Code.Dup || code[i].OpCode.Code == Code.Stelem_Ref || code[i].OpCode.Name.StartsWith("ldc.i4", StringComparison.Ordinal)) continue;
                    if (code[i].Operand is MethodReference { Name: "MakeByRefType" } && types.Count > 0) types[types.Count - 1] = types.Last().MakeByRefType();
                    else if (TypeAt(mod, code, i) is Type one)
                    {
                        types.Add(one);
                        i++;
                    }
                    else return new Unknown();
                }
                return types.ToArray();
            }
            if (code.Count == 1 && code[0].Operand is FieldReference { Name: "EmptyTypes" }) return Type.EmptyTypes;
            if (code.Count == 1 && code[0].OpCode.Name.StartsWith("ldc", StringComparison.Ordinal)) return 0;
            return new Unknown();
        }

        private static ParameterDefinition? ArgumentOf(MethodDefinition method, Instruction line)
        {
            if (line.Operand is ParameterDefinition named) return line.OpCode.Name.StartsWith("ldarg", StringComparison.Ordinal) && !line.OpCode.Name.StartsWith("ldarga", StringComparison.Ordinal) ? named : null;
            int at = line.OpCode.Code - Code.Ldarg_0 - (method.HasThis ? 1 : 0);
            return line.OpCode.Code >= Code.Ldarg_0 && line.OpCode.Code <= Code.Ldarg_3 && at >= 0 ? method.Parameters[at] : null;
        }

        private static Type? TypeAt(Assembly mod, List<Instruction> code, int at) =>
            at + 1 < code.Count && code[at].OpCode.Code == Code.Ldtoken && code[at].Operand is TypeReference type && !type.ContainsGenericParameter
                && code[at + 1].Operand is MethodReference { Name: "GetTypeFromHandle" } ? mod.ManifestModule.ResolveType(type.MetadataToken.ToInt32()) : null;

        internal static int Pushes(Instruction line)
        {
            if (line.Operand is MethodReference called && line.OpCode.FlowControl == FlowControl.Call)
                return line.OpCode.Code == Code.Newobj || called.ReturnType.FullName != "System.Void" ? 1 : 0;
            switch (line.OpCode.StackBehaviourPush)
            {
                case StackBehaviour.Push0: return 0;
                case StackBehaviour.Push1_push1: return 2;
                default: return 1;
            }
        }

        internal static int Pops(Instruction line)
        {
            if (line.Operand is MethodReference called && line.OpCode.FlowControl == FlowControl.Call)
                return called.Parameters.Count + (called.HasThis && line.OpCode.Code != Code.Newobj ? 1 : 0);
            switch (line.OpCode.StackBehaviourPop)
            {
                case StackBehaviour.Pop0: return 0;
                case StackBehaviour.Pop1: case StackBehaviour.Popi: case StackBehaviour.Popref: return 1;
                case StackBehaviour.Pop1_pop1: case StackBehaviour.Popi_pop1: case StackBehaviour.Popi_popi: case StackBehaviour.Popi_popi8:
                case StackBehaviour.Popi_popr4: case StackBehaviour.Popi_popr8: case StackBehaviour.Popref_pop1: case StackBehaviour.Popref_popi: return 2;
                case StackBehaviour.PopAll: return 99;
                default: return 3;
            }
        }

        /// <summary>null, or what this check overlooks in a class that is made for it.</summary>
        internal static string? FindsFaults()
        {
            var own = typeof(Sample).Assembly;
            var found = Read(own, File.ReadAllBytes(own.Location), type => type.Name == nameof(Sample) && type.DeclaringType?.Name == nameof(Lookups));
            foreach (string wanted in new[] { "Twice: there are several", "Gone: there is none", "_gone: there is none", "_count: it is a Int32, not a String", "Lost: there is none", "Handed: there is none" })
                if (found.Faults.Count(fault => fault.Contains("." + wanted)) != 1) return "a lookup by name that fails (" + wanted + ")";
            if (found.Faults.Count != 6) return "that a lookup by name is right: " + string.Join("; ", found.Faults.ToArray());
            return found.Judged == 11 && found.Open.Count == 1 ? null : $"all lookups by name ({found.Judged} judged, {found.Open.Count} open)";
        }

        internal sealed class Sample
        {
            private int _count = 1;

            private int Twice(int one) => _count + one;
            private int Twice(ref string one) => one.Length;
            private class There { }

            internal void Wrong(string name)
            {
                AccessTools.DeclaredMethod(typeof(Sample), nameof(Twice));
                AccessTools.Method(typeof(Sample), "Gone");
                AccessTools.Field(typeof(Sample), "_gone");
                AccessTools.FieldRefAccess<Sample, string>(nameof(_count));
                AccessTools.Inner(typeof(Sample), "Lost");
                AccessTools.Method(typeof(Sample), name + name);
                Own("Handed");
            }

            private static MethodInfo Own(string name) => AccessTools.Method(typeof(Sample), name);

            internal void Right()
            {
                Own(nameof(Own));
                AccessTools.DeclaredMethod(typeof(Sample), nameof(Twice), new[] { typeof(string).MakeByRefType() });
                AccessTools.Method(typeof(Sample), nameof(Right));
                AccessTools.FieldRefAccess<Sample, int>(nameof(_count));
                AccessTools.Inner(typeof(Sample), nameof(There));
            }
        }
    }
}

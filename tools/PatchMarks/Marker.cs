using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

namespace WolMultiplayer.PatchMarks
{
    // A mark is one byte that is set when a place is reached. Kinds:
    //   ran    the method was called
    //   false  it returned false (a prefix: the game's method was left out)
    //   true   it returned true
    //   sets   it wrote to something it was given by reference, such as the game's result. Not its own __state, which only its other half reads
    //   acts   it called or wrote something behind a condition
    //   also   a method that AlsoFile names was called, patch or not
    internal static class Marker
    {
        private sealed class Place
        {
            public Instruction At = null!;
            public string Kind = "";
            public int Line;
        }

        private const string AlsoFile = "tools/PatchMarks/also.txt"; // whole names as tools/SameProgram writes them (list=), one in a line; # begins a remark
        private static string[] Also
        {
            get // found from where this program lies, as the harness starts it from any folder
            {
                for (string folder = Path.GetDirectoryName(typeof(Marker).Assembly.Location)!; folder != null; folder = Path.GetDirectoryName(folder)!)
                    if (File.Exists(Path.Combine(folder, "also.txt"))) return File.ReadAllLines(Path.Combine(folder, "also.txt"));
                return new string[0];
            }
        }

        /// <summary>The compiler numbers lambdas, local functions and iterators by the place of their method in its class. The same rule as Reader.Name of tools/SameProgram.</summary>
        private static string Unnumbered(string name)
        {
            name = Regex.Replace(name, @"__\d+_(\d+)", "__#_$1");
            name = Regex.Replace(name, @"__\d+(?![_\d#])", "__#");
            name = Regex.Replace(name, @"(DisplayClass)\d+_", "$1#_");
            return Regex.Replace(name, @"\|\d+_", "|#_");
        }

        /// <summary>One mark at the beginning of each method that is named. Several of one name have one mark each. Gives back the names that nothing has.</summary>
        internal static List<string> MarkAlso(IEnumerable<TypeDefinition> types, IEnumerable<string> wanted, FieldReference did, List<string> names)
        {
            var open = new HashSet<string>(wanted.Select(one => Regex.Replace(one.Trim(), @" #\d+$", "")).Where(one => one != "" && one[0] != '#'));
            var found = new HashSet<string>();
            foreach (var method in types.SelectMany(one => one.Methods).Where(one => one.HasBody).ToList())
            {
                string name = Unnumbered(method.FullName);
                if (!open.Contains(name)) continue;
                found.Add(name);
                method.Body.SimplifyMacros();
                Put(method.Body.GetILProcessor(), method.Body.Instructions[0], did, names.Count);
                names.Add(method.FullName.Replace('|', '!') + "|0|also");
                method.Body.OptimizeMacros();
            }
            open.ExceptWith(found);
            return open.ToList();
        }

        internal static int Run(string dll, string core, string managed, string lists)
        {
            var names = new List<string>();
            byte[] made;
            var from = new MemoryStream(File.ReadAllBytes(dll));
            using (var resolver = new DefaultAssemblyResolver())
            {
                resolver.AddSearchDirectory(core);
                resolver.AddSearchDirectory(managed);
                using var mod = ReadWithLines(from, dll, resolver);
                var marks = mod.GetType("WolMultiplayer.Diagnostics.PatchMarks");
                if (marks == null) { Console.WriteLine("PatchMarks: not a test build"); return 2; }
                if (mod.Resources.Any(one => one.Name == "patch-marks")) { Console.WriteLine("PatchMarks: has its marks already"); return 0; }
                var did = marks.Fields.First(field => field.Name == "Did");
                int most = (int)marks.Fields.First(field => field.Name == "Most").Constant;

                foreach (var method in Patches(mod)) Mark(method, did, names);
                foreach (string gone in MarkAlso(mod.GetTypes(), Also, did, names)) Console.WriteLine("PatchMarks: " + AlsoFile + " names what is not there: " + gone);
                if (names.Count > most) { Console.WriteLine($"PatchMarks: {names.Count} places, more than PatchMarks.Most"); return 1; }
                string text = string.Join("\n", names.ToArray());
                string id = BitConverter.ToString(MD5.Create().ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "").Substring(0, 12);
                mod.Resources.Add(new EmbeddedResource("patch-marks", ManifestResourceAttributes.Private, Encoding.ASCII.GetBytes(id + " " + names.Count)));
                mod.Resources.Add(new EmbeddedResource("patch-mark-places", ManifestResourceAttributes.Private, Encoding.UTF8.GetBytes(text))); // for a scenario that asks itself
                Directory.CreateDirectory(lists);
                File.WriteAllText(Path.Combine(lists, id + ".txt"), text);
                var to = new MemoryStream();
                mod.Write(to);
                made = to.ToArray();
            }
            File.WriteAllBytes(dll, made);
            Console.WriteLine($"PatchMarks: {names.Count} places in {names.Select(one => one.Split('|')[0]).Distinct().Count()} methods");
            return 0;
        }

        private static ModuleDefinition ReadWithLines(MemoryStream from, string dll, DefaultAssemblyResolver resolver)
        {
            string lines = Path.ChangeExtension(dll, ".pdb");
            if (File.Exists(lines))
                try
                {
                    return ModuleDefinition.ReadModule(from, new ReaderParameters
                    {
                        AssemblyResolver = resolver, ReadSymbols = true, SymbolReaderProvider = new PortablePdbReaderProvider(), SymbolStream = new MemoryStream(File.ReadAllBytes(lines))
                    });
                }
                catch (Exception e) when (!(e is OutOfMemoryException))
                {
                    Console.WriteLine($"PatchMarks: without line numbers ({e.Message})");
                    from.Position = 0;
                }
            return ModuleDefinition.ReadModule(from, new ReaderParameters { AssemblyResolver = resolver });
        }

        // Patches are methods with Harmony's mark, or named in a text of their own class (nameof is one), or of another class if they take what only a patch
        // gets. A few more are in it too.
        private static IEnumerable<MethodDefinition> Patches(ModuleDefinition mod)
        {
            var everywhere = Texts(mod.GetTypes());
            foreach (var type in mod.Types.Where(type => type.Namespace == "WolMultiplayer" || type.Namespace == "WolMultiplayer.Network"))
            {
                var all = WithNested(type).ToList();
                var texts = Texts(all);
                foreach (var method in all.SelectMany(one => one.Methods))
                    if (method.IsStatic && method.HasBody && !method.IsConstructor && !method.IsGetter && !method.IsSetter
                        && (texts.Contains(method.Name) || everywhere.Contains(method.Name) && method.Parameters.Any(one => one.Name.StartsWith("__")) || method.CustomAttributes.Any(OfHarmony)
                            || method.DeclaringType.CustomAttributes.Any(OfHarmony) && (method.Name == "Prefix" || method.Name == "Postfix" || method.Name == "Finalizer")))
                        yield return method;
            }
        }

        private static HashSet<string> Texts(IEnumerable<TypeDefinition> types) => new HashSet<string>(types.SelectMany(one => one.Methods).Where(method => method.HasBody)
            .SelectMany(method => method.Body.Instructions).Where(step => step.OpCode == OpCodes.Ldstr).Select(step => (string)step.Operand));

        private static bool OfHarmony(CustomAttribute one) => one.AttributeType.Name.StartsWith("Harmony") && one.AttributeType.Name != "HarmonyTranspiler";

        private static IEnumerable<TypeDefinition> WithNested(TypeDefinition type) => new[] { type }.Concat(type.NestedTypes.SelectMany(WithNested));

        internal static void Mark(MethodDefinition method, FieldReference did, List<string> names)
        {
            method.Body.SimplifyMacros();
            var places = Places(method);
            bool asked = method.ReturnType.FullName == "System.Boolean" && CanBeBoth(method.Body.Instructions); // before anything is put in
            string name = method.DeclaringType.Name + "." + method.Name;
            int same = names.Count(one => one.StartsWith(name + "|") && one.EndsWith("|ran")); // an overload, or a class of that name elsewhere
            if (same > 0) name += "#" + (same + 1);
            var writer = method.Body.GetILProcessor();
            var counted = new Dictionary<string, int>();
            foreach (var place in places)
            {
                int nth = counted[place.Kind] = counted.TryGetValue(place.Kind, out int before) ? before + 1 : 1;
                Put(writer, place.At, did, names.Count);
                names.Add($"{name}|{place.Line}|{(nth == 1 ? place.Kind : place.Kind + "." + nth)}");
            }
            if (asked) MarkReturns(method, writer, did, names, name); // always the same answer: "ran" says it all
            method.Body.OptimizeMacros();
        }

        private static List<Place> Places(MethodDefinition method)
        {
            var code = method.Body.Instructions;
            var starts = new HashSet<Instruction> { code[0] };
            foreach (var step in code)
            {
                if (step.Operand is Instruction to) starts.Add(to);
                if (step.Operand is Instruction[] many) starts.UnionWith(many);
                if (step.OpCode.FlowControl != FlowControl.Next && step.OpCode.FlowControl != FlowControl.Call && step.OpCode.FlowControl != FlowControl.Meta && step.Next != null) starts.Add(step.Next);
            }
            foreach (var part in method.Body.ExceptionHandlers) starts.Add(part.HandlerStart);

            var places = new List<Place>();
            var notes = OwnNotes(method);
            bool given = method.Parameters.Any(one => one.ParameterType.IsByReference && one.Name != "__state");
            int line = 0;
            foreach (var start in code.ToList().Where(starts.Contains))
            {
                var block = new List<Instruction>();
                for (var step = start; step != null && (step == start || !starts.Contains(step)); step = step.Next) block.Add(step);
                foreach (var step in block)
                {
                    var at = method.DebugInformation.GetSequencePoint(step);
                    if (at != null && !at.IsHidden) { line = at.StartLine; break; }
                }
                bool first = start == code[0];
                bool sets = given && block.Any(step => IsStoreThrough(step) && !notes.Contains(step));
                bool acts = block.Any(Acts);
                if (first) places.Add(new Place { At = start, Kind = "ran", Line = line });
                if (sets) places.Add(new Place { At = start, Kind = "sets", Line = line });
                else if (acts) places.Add(new Place { At = start, Kind = first ? "acts-always" : "acts", Line = line });
            }
            return places;
        }

        // The writes to __state (ISSUES O188: six patches that only took a note counted as patches that change the game of who plays alone). Which address a
        // write uses lies on the stack, and "a ? b : c" stands between the two, so the stack is followed along every way through the method.
        private static HashSet<Instruction> OwnNotes(MethodDefinition method)
        {
            var notes = new HashSet<Instruction>();
            if (!method.Parameters.Any(IsNote)) return notes;
            var others = new HashSet<Instruction>();
            var seen = new Dictionary<Instruction, bool[]>(); // before each step: which of what lies on the stack is the address of __state
            var open = new Stack<KeyValuePair<Instruction, bool[]>>();
            open.Push(new KeyValuePair<Instruction, bool[]>(method.Body.Instructions[0], new bool[0]));
            foreach (var part in method.Body.ExceptionHandlers)
            {
                bool gets = part.HandlerType == ExceptionHandlerType.Catch || part.HandlerType == ExceptionHandlerType.Filter;
                open.Push(new KeyValuePair<Instruction, bool[]>(part.HandlerStart, new bool[gets ? 1 : 0]));
                if (part.FilterStart != null) open.Push(new KeyValuePair<Instruction, bool[]>(part.FilterStart, new bool[1]));
            }
            while (open.Count > 0)
            {
                var next = open.Pop();
                var step = next.Key;
                var stack = next.Value;
                if (seen.TryGetValue(step, out var known))
                {
                    stack = stack.Select((one, i) => one && known[i]).ToArray();
                    if (stack.SequenceEqual(known)) continue;
                }
                seen[step] = stack;
                if (IsStoreThrough(step)) (stack[stack.Length - 2] ? notes : others).Add(step);
                int taken = Taken(step, method, stack.Length);
                var after = stack.Take(stack.Length - taken).ToList();
                bool address = step.OpCode == OpCodes.Ldarg && IsNote((ParameterDefinition)step.Operand) || step.OpCode == OpCodes.Dup && stack[stack.Length - 1];
                for (int i = Put(step); i > 0; i--) after.Add(address);
                var flow = step.OpCode.FlowControl;
                bool leaves = step.OpCode == OpCodes.Leave || step.OpCode == OpCodes.Leave_S;
                var left = leaves ? new bool[0] : after.ToArray();
                if (step.Operand is Instruction to) open.Push(new KeyValuePair<Instruction, bool[]>(to, left));
                if (step.Operand is Instruction[] many) foreach (var one in many) open.Push(new KeyValuePair<Instruction, bool[]>(one, left));
                if (step.Next != null && flow != FlowControl.Branch && flow != FlowControl.Return && flow != FlowControl.Throw) open.Push(new KeyValuePair<Instruction, bool[]>(step.Next, left));
            }
            notes.ExceptWith(others);
            return notes;
        }

        private static bool IsNote(ParameterDefinition one) => one.Name == "__state" && one.ParameterType.IsByReference;

        private static int Taken(Instruction step, MethodDefinition method, int all)
        {
            if (step.Operand is MethodReference called && step.OpCode.FlowControl == FlowControl.Call)
                return called.Parameters.Count + (called.HasThis && !called.ExplicitThis && step.OpCode != OpCodes.Newobj ? 1 : 0);
            switch (step.OpCode.StackBehaviourPop)
            {
                case StackBehaviour.Pop0: return 0;
                case StackBehaviour.Pop1: case StackBehaviour.Popi: case StackBehaviour.Popref: return 1;
                case StackBehaviour.Pop1_pop1: case StackBehaviour.Popi_pop1: case StackBehaviour.Popi_popi: case StackBehaviour.Popi_popi8: case StackBehaviour.Popi_popr4:
                case StackBehaviour.Popi_popr8: case StackBehaviour.Popref_pop1: case StackBehaviour.Popref_popi: return 2;
                case StackBehaviour.PopAll: return all;
                case StackBehaviour.Varpop when step.OpCode == OpCodes.Ret: return method.ReturnType.FullName == "System.Void" ? 0 : 1;
                case StackBehaviour.Varpop: throw new NotSupportedException($"{method.FullName}: {step}");
                default: return 3;
            }
        }

        private static int Put(Instruction step)
        {
            if (step.OpCode == OpCodes.Newobj) return 1;
            if (step.Operand is MethodReference called && step.OpCode.FlowControl == FlowControl.Call) return called.ReturnType.FullName == "System.Void" ? 0 : 1;
            switch (step.OpCode.StackBehaviourPush)
            {
                case StackBehaviour.Push0: return 0;
                case StackBehaviour.Push1_push1: return 2;
                case StackBehaviour.Varpush: throw new NotSupportedException(step.ToString());
                default: return 1;
            }
        }

        private static bool IsStoreThrough(Instruction step) => step.OpCode.Name.StartsWith("stind") || step.OpCode == OpCodes.Stobj;

        // Asking and writing to the log is not doing.
        private static bool Acts(Instruction step)
        {
            if (step.OpCode == OpCodes.Stfld || step.OpCode == OpCodes.Stsfld || IsStoreThrough(step) || step.OpCode.Name.StartsWith("stelem")) return true;
            if (step.OpCode != OpCodes.Call && step.OpCode != OpCodes.Callvirt || !(step.Operand is MethodReference called)) return false;
            string type = called.DeclaringType.Name;
            if (type == "ThrottledLog" || type == "ManualLogSource" || type == "CoverageProbe" || type == "String") return false;
            if (called.ReturnType.FullName == "System.Void") return true;
            return !called.HasThis && called.ReturnType.FullName != "System.Boolean" && !called.Name.StartsWith("get_") && !called.Name.StartsWith("op_")
                && called.DeclaringType.Namespace.StartsWith("WolMultiplayer");
        }

        // In place of the step itself, so that every jump to it comes through the mark. What lies on the stack stays there.
        private static void Put(ILProcessor writer, Instruction at, FieldReference did, int number)
        {
            var step = Instruction.Create(OpCodes.Nop);
            step.OpCode = at.OpCode;
            step.Operand = at.Operand;
            writer.InsertAfter(at, step);
            at.OpCode = OpCodes.Ldsfld;
            at.Operand = did;
            writer.InsertAfter(at, writer.Create(OpCodes.Stelem_I1));
            writer.InsertAfter(at, writer.Create(OpCodes.Ldc_I4, 1));
            writer.InsertAfter(at, writer.Create(OpCodes.Ldc_I4, number));
        }

        private static void MarkReturns(MethodDefinition method, ILProcessor writer, FieldReference did, List<string> names, string name)
        {
            var code = method.Body.Instructions;
            int no = names.Count;
            names.Add($"{name}|0|false");
            names.Add($"{name}|0|true");
            foreach (var end in code.Where(step => step.OpCode == OpCodes.Ret).ToList())
            {
                // dup, not not (0 or 1), and that is which of the two
                var last = Instruction.Create(OpCodes.Ret);
                writer.InsertAfter(end, last);
                end.OpCode = OpCodes.Dup;
                var yes = writer.Create(OpCodes.Ldsfld, did);
                foreach (var step in new[]
                {
                    writer.Create(OpCodes.Brtrue, yes), writer.Create(OpCodes.Ldsfld, did), writer.Create(OpCodes.Ldc_I4, no), writer.Create(OpCodes.Ldc_I4, 1),
                    writer.Create(OpCodes.Stelem_I1), writer.Create(OpCodes.Br, last), yes, writer.Create(OpCodes.Ldc_I4, no + 1), writer.Create(OpCodes.Ldc_I4, 1),
                    writer.Create(OpCodes.Stelem_I1)
                }) writer.InsertBefore(last, step);
            }
        }

        // By the numbers that are written there; what is worked out can be both.
        private static bool CanBeBoth(ICollection<Instruction> code)
        {
            bool no = false, yes = false;
            var jumpedTo = new HashSet<Instruction?>(code.Select(step => step.Operand as Instruction)); // then the value comes from several places
            void Take(Instruction to)
            {
                var value = jumpedTo.Contains(to) ? null : to.Previous;
                if (value?.OpCode == OpCodes.Ldc_I4 && (int)value.Operand == 0) no = true;
                else if (value?.OpCode == OpCodes.Ldc_I4) yes = true;
                else no = yes = true;
            }
            foreach (var end in code.Where(step => step.OpCode == OpCodes.Ret))
            {
                var value = end.Previous;
                if (value?.OpCode != OpCodes.Ldloc) { Take(end); continue; }
                foreach (var kept in code.Where(step => step.OpCode == OpCodes.Stloc && step.Operand == value.Operand)) Take(kept);
            }
            return no && yes;
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Outliving takes a static for emptied if the end of a session calls its Clear(). Whether that empties all of it nobody asked: the number of the round in ToldAgain and two new
    // tables of PositionHistory stayed as the session left them, and only a run of the game said so (host-leaves 2026-12-29_16-05-16). So each field of an object that has a Clear()
    // is touched by that, or by what it calls on itself, if anything else of the class changes it; or SessionResidue says why not (the game's check reads the same rows).
    // The same for a class whose only such method is called Forget() or Reset(): the two ways that HangWatch compares set their count to 0 and kept their places, and again only a
    // run of the game said so (roles 2026-12-31_18-14-47).
    internal static class Emptied
    {
        private static readonly string[] Empties = { "Clear", "Forget", "Reset" };

        /// <summary>Test builds only: players' builds have not the list of the game's check.</summary>
        internal static List<string> Faults(string dll, Assembly mod)
        {
            var residue = mod.GetType("WolMultiplayer.AutoTest.SessionResidue");
            if (residue == null) return new List<string>();
            var there = (IDictionary)residue.GetField("Harmless", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null);
            var module = Opened.Of(dll);
            var left = Left(module, out int classes);
            var faults = left.Where(name => !there.Contains(name)).Select(name =>
                $"{name} is not touched by the Clear(), Forget() or Reset() of its class, though the class changes it: empty it there, or say in SessionResidue why it does no harm").ToList();
            if (classes < 20) faults.Add($"only {classes} classes with a Clear() found: Emptied.cs does not see them any more");
            return faults;
        }

        internal static List<string> Left(ModuleDefinition mod, out int classes)
        {
            var left = new List<string>();
            classes = 0;
            foreach (var type in mod.GetTypes().Where(type => !Growing.ForTests(type)))
            {
                var bodies = type.Methods.Where(method => method.HasBody).ToList();
                var clear = Empties.Select(name => bodies.FirstOrDefault(method => method.Name == name && !method.IsStatic && method.Parameters.Count == 0)).FirstOrDefault(method => method != null);
                if (clear == null) continue;
                classes++;
                var touched = new HashSet<string>();
                var seen = new HashSet<MethodDefinition>();
                var queue = new Queue<MethodDefinition>(new[] { clear });
                while (queue.Count > 0)
                {
                    var one = queue.Dequeue();
                    if (!seen.Add(one)) continue;
                    foreach (var step in one.Body.Instructions)
                        if (Of(step, type) is string name) touched.Add(name);
                        else if (step.Operand is MethodReference called && called.DeclaringType.GetElementType().FullName == type.FullName)
                            foreach (var body in bodies.Where(body => body.Name == called.Name && body.Parameters.Count == called.Parameters.Count)) queue.Enqueue(body);
                }
                foreach (var method in bodies.Where(method => !method.IsConstructor && !seen.Contains(method)))
                {
                    var code = method.Body.Instructions;
                    for (int i = 0; i < code.Count; i++)
                        if (Of(code[i], type) is string name && !touched.Contains(name) && (code[i].OpCode == OpCodes.Stfld || code[i].OpCode == OpCodes.Ldflda || Changed(code, i)))
                        {
                            touched.Add(name);
                            left.Add(type.Name + "." + name);
                        }
                }
            }
            left.Sort(StringComparer.Ordinal);
            return left;
        }

        private static string? Of(Instruction step, TypeDefinition type) => step.Operand is FieldReference field && !(step.OpCode == OpCodes.Ldsfld || step.OpCode == OpCodes.Stsfld || step.OpCode == OpCodes.Ldsflda)
            && field.DeclaringType.GetElementType().FullName == type.FullName ? field.Name.Replace(">k__BackingField", "").Replace("<", "") : null;

        // A table or a list that is written in the statement that reads the field.
        private static bool Changed(Mono.Collections.Generic.Collection<Instruction> code, int at)
        {
            var held = ((FieldReference)code[at].Operand).FieldType;
            for (int k = at + 1; k < code.Count && k < at + 12; k++)
            {
                if (held is ArrayType && (code[k].OpCode.Name.StartsWith("stelem") || code[k].OpCode == OpCodes.Ldelema)) return true;
                if (code[k].Operand is MethodReference called && called.DeclaringType.GetElementType().FullName == held.GetElementType().FullName && Outliving.Changes.Contains(called.Name)) return true;
                if (code[k].OpCode == OpCodes.Ret || code[k].OpCode.Name.StartsWith("st")) return false;
            }
            return false;
        }

        /// <summary>null: of the sample it names what its Clear() leaves, and only that.</summary>
        internal static string? FindsFaults()
        {
            var own = Opened.Of(typeof(Emptied).Assembly.Location);
            string found = string.Join(" ", Left(own, out _).Where(name => name.StartsWith("EmptiedSample", StringComparison.Ordinal)).ToArray());
            return found == "EmptiedSample._left EmptiedSample._table EmptiedSampleForgets._places" ? null : "what a Clear() leaves: of its sample it names " + found;
        }

        private struct EmptiedSampleForgets
        {
            private int[] _places;
            private int _count;

            internal void Note() { _places ??= new int[1]; _places[0] = 1; _count++; }
            internal void Forget() => _count = 0;
        }

        private sealed class EmptiedSample
        {
            private readonly List<int> _list = new List<int>();
            private readonly int[] _table = new int[1], _wiped = new int[1];
            private readonly int _always = 3;
            private int _left, _emptied, _below;

            internal void Note() { _left++; _emptied++; _below = _always; _list.Add(1); _table[0] = 1; _wiped[0] = 1; }
            internal void Clear() { _emptied = 0; _list.Clear(); Array.Clear(_wiped, 0, 1); More(); }
            private void More() => _below = 0;
        }
    }
}

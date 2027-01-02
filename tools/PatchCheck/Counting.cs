using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A count that is held against a number of the host's goes wrong without a sound if that number belongs to an earlier look, cast or life: a guest's Air
    // Sentry always seemed to have shot enough, and a ball of lightning took the word about the one before it. So every count of the mod has a row in
    // coverage/counts.tsv that says what names it on the other screen, and what becomes of a word that comes too early or too late.
    // A count is a field that goes up or down by one somewhere (one of the game's too, by a FieldRef) and that the mod reads. One that only tests read is none: it decides nothing.
    // Not found: a count that is kept in a list as its length, and a number of the host's that is held against no count.
    internal static class Counting
    {
        private const string List = "coverage/counts.tsv"; // Class.field, kind, words, [before=...; after=...]
        private static readonly string[] Kinds = { "word", "name", "here" };

        internal static List<string> Faults(string dll)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            var mod = Opened.Of(dll); return Compare(Found(mod), rows, Builds.IsForTests(mod));
        }

        internal static List<string> Compare(ICollection<string> found, List<string[]> rows, bool tests)
        {
            var faults = found.Where(count => rows.All(row => row[0] != count))
                .Select(count => $"{count} counts, and {List} does not say what names it on the other screen").ToList();
            foreach (var row in rows)
            {
                if (row.Length >= 3 && Builds.OfPlayers(row[2], tests, found.Contains(row[0])) is string fault)
                {
                    if (fault != "") faults.Add($"{List}: {row[0]} {fault}");
                }
                else if (!found.Contains(row[0])) faults.Add($"{List}: {row[0]} counts no more, or nobody reads it");
                if (row.Length < 3 || !Kinds.Contains(row[1]) || row[2].Trim().Length < 10) faults.Add($"{List}: {row[0]} needs word, name or here, and why");
                else if (row[1] == "word" && (row.Length < 4 || !row[3].Contains("before=") || !row[3].Contains("after=")))
                    faults.Add($"{List}: {row[0]} is held against a word: before=...; after=...");
            }
            return faults;
        }

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var own = Opened.Of(typeof(Counting).Assembly.Location);
            {
                var found = Found(own).Where(name => name.StartsWith("CountingSample.") || name.StartsWith("One.")).OrderBy(name => name, StringComparer.Ordinal).ToArray();
                const string wanted = "CountingSample.At CountingSample.Each CountingSample.Named CountingSample._own One.Made";
                if (string.Join(" ", found) != wanted) return $"every way to count: found {string.Join(" ", found)} instead of {wanted}";
            }
            var row = new[] { "A.B", "word", "the cast and its number", "before=kept; after=refused" };
            if (Compare(new[] { "A.B" }, new List<string[]> { row }, true).Count != 0) return "that a count with its row is right";
            if (Compare(new[] { "A.B", "A.C" }, new List<string[]> { row }, true).Count != 1) return "a count without a row";
            if (Compare(new string[0], new List<string[]> { row }, true).Count != 1) return "a row without its count";
            return Compare(new[] { "A.B" }, new List<string[]> { row.Take(3).ToArray() }, true).Count == 1 ? null : "a word without before and after";
        }

        internal static SortedDictionary<string, string>.KeyCollection Found(ModuleDefinition mod)
        {
            var counted = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var read = new HashSet<string>();
            foreach (var type in mod.GetTypes().Where(type => !Growing.ForTests(type)))
                foreach (var method in type.Methods.Where(method => method.HasBody)) Read(method, counted, read);
            foreach (string name in counted.Keys.Where(name => !read.Contains(name)).ToList()) counted.Remove(name);
            return counted.Keys;
        }

        private static void Read(MethodDefinition method, IDictionary<string, string> counted, HashSet<string> read)
        {
            var code = method.Body.Instructions;
            var ofCounts = new HashSet<Instruction>();
            foreach (var step in code)
                if ((step.OpCode == OpCodes.Add || step.OpCode == OpCodes.Sub) && step.Previous != null && step.Previous.OpCode == OpCodes.Ldc_I4_1 && Stored(step) is string name && name[0] != '<' // of a coroutine or a function in a method: gone with it
                    && !IsOfAnother(step, name) && Loaded(step.Previous.Previous, name) is Instruction load)
                {
                    counted[name] = method.Name;
                    if (!IsUsedAfter(step)) ofCounts.Add(load);
                }
            foreach (var step in code)
            {
                if (ofCounts.Contains(step)) continue;
                if (step.Operand is FieldReference field && step.OpCode.Name.StartsWith("ldfld") | step.OpCode.Name.StartsWith("ldsfld") | step.OpCode.Name.StartsWith("ldflda"))
                {
                    string of = NameOf(field);
                    if (!(method.IsGetter && field.Name.StartsWith("<")) && !IsCleared(step)) read.Add(of);
                }
                else if (step.Operand is MethodReference called && called.Name.StartsWith("get_") && called.DeclaringType.Scope == method.DeclaringType.Scope) read.Add(NameOf(called));
            }
        }

        private static string NameOf(MemberReference member)
        {
            string name = member.Name;
            if (name.StartsWith("get_") || name.StartsWith("set_")) name = name.Substring(4);
            else if (name.StartsWith("<") && name.IndexOf('>') is int end && end > 0) name = name.Substring(1, end - 1);
            return member.DeclaringType.Name.Split('`')[0] + "." + name;
        }

        // thing.count = other.number + 1 sets it and does not count: what the 1 is added to is a field of another name. The same line through a FieldRef was taken for a count.
        private static bool IsOfAnother(Instruction add, string name)
        {
            for (var step = add.Next; step != null; step = step.Next)
                if (!IsStep(step))
                {
                    if (step.OpCode != OpCodes.Stfld && step.OpCode != OpCodes.Stsfld) return false;
                    break;
                }
            return add.Previous.Previous is { Operand: FieldReference from } && NameOf(from) != name;
        }

        private static bool IsStep(Instruction step) =>
            step.OpCode.Name.StartsWith("conv.") || step.OpCode == OpCodes.Dup || step.OpCode.Name.StartsWith("stloc") || step.OpCode.Name.StartsWith("ldloc");

        /// <summary>Where the sum goes: a field, a property, a place in an array, or an entry of a dictionary.</summary>
        private static string? Stored(Instruction add)
        {
            var step = add.Next;
            for (int i = 0; i < 6 && step != null && IsStep(step); i++) step = step.Next;
            if (step == null) return null;
            if ((step.OpCode == OpCodes.Stfld || step.OpCode == OpCodes.Stsfld) && step.Operand is FieldReference field) return NameOf(field);
            if (step.Operand is MethodReference called && called.Name == "set_Item") return Holder(add, false);
            if (step.Operand is MethodReference property && property.Name.StartsWith("set_")) return NameOf(property);
            return step.OpCode.Name.StartsWith("stind") || step.OpCode.Name.StartsWith("stelem") ? Holder(add, true) : null;
        }

        // The field whose address or whose array or dictionary was loaded last before the sum.
        /// <param name="byAddress">Else it is an entry of a dictionary.</param>
        private static string? Holder(Instruction add, bool byAddress)
        {
            var step = add.Previous;
            for (int i = 0; i < 30 && step != null; i++, step = step.Previous)
            {
                if (byAddress && (step.OpCode == OpCodes.Ldflda || step.OpCode == OpCodes.Ldsflda)) return NameOf((FieldReference)step.Operand);
                if ((step.OpCode == OpCodes.Ldfld || step.OpCode == OpCodes.Ldsfld) && step.Operand is FieldReference field
                    && (field.FieldType.IsArray || field.FieldType.Name.StartsWith("Dictionary") || field.FieldType.Name.StartsWith("FieldRef"))) return NameOf(field);
            }
            return null;
        }

        private static Instruction? Loaded(Instruction? step, string name)
        {
            for (int i = 0; i < 30 && step != null; i++, step = step.Previous)
                if (step.Operand is FieldReference field && NameOf(field) == name || step.Operand is MethodReference called && called.Name.StartsWith("get_") && NameOf(called) == name) return step;
            return null;
        }

        // x = _count++ or f(++_count): the number goes on to somebody.
        private static bool IsUsedAfter(Instruction add)
        {
            for (var step = add.Next; step != null && IsStep(step); step = step.Next)
                if (step.OpCode == OpCodes.Dup || step.OpCode.Name.StartsWith("stloc")) return true;
            for (var step = add.Previous; step != null && step.Offset > add.Offset - 12; step = step.Previous)
                if (step.OpCode == OpCodes.Dup && step.Next.OpCode == OpCodes.Ldc_I4_1) return true;
            return add.Previous.Previous is Instruction value && value.OpCode.Name.StartsWith("ldloc");
        }

        // The array itself for Array.Clear, or its length.
        private static bool IsCleared(Instruction step) =>
            step.Next != null && step.Next.OpCode == OpCodes.Ldlen || step.Next?.Next?.Next?.Operand is MethodReference called && called.DeclaringType.Name == "Array" && called.Name == "Clear";

        private sealed class CountingSample // never runs: each way to count that the mod has
        {
            private struct One { public int Made; }
            private readonly int[] Each = new int[4];
            private readonly Dictionary<int, int> At = new Dictionary<int, int>();
            private readonly Dictionary<int, One> _all = new Dictionary<int, One>();
            private int _own, _stat, _last;
            private byte Named { get; set; }

            internal int Use(int slot)
            {
                _own++;
                _stat++; // nobody reads it
                Each[slot]++;
                At[slot]++;
                _all.TryGetValue(slot, out var one);
                one.Made++;
                _all[slot] = one;
                byte name = Named++;
                if (_last < _own) _last = _own + 1; // set after another number, not counted
                return _last + _own + Each[slot] + At[slot] + _all[slot].Made + name;
            }
        }
    }
}

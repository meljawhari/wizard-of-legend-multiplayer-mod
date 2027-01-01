using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Nine steps of helpers and the wall steps passed while a guest saw the thing somewhere else: they asked the mod where it had meant to put it. So every value that the mod
    // only writes and only the tests read has a row in coverage/believed.tsv: what looks at the thing itself?
    // Not found: a value that the mod reads as well (its own tables), one behind a method or a property, and one of an object that is not static.
    internal static class Believed
    {
        private const string List = "coverage/believed.tsv", Tests = "WolMultiplayer.AutoTest"; // field, kind, why
        private static readonly string[] Kinds = { "moment", "thing", "looked", "compared", "open" };

        internal static List<string> Faults(string dll)
        {
            if (FindsFaults() is string blind) return new List<string> { "tools/PatchCheck/Believed.cs does not notice " + blind };
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var mod = Opened.Of(dll);
            {
                if (!Builds.IsForTests(mod)) return new List<string>(); // the players' build has no tests in it
                var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
                var noted = Noted(mod);
                Console.WriteLine($"{noted.Count} values of the mod are read by tests alone; nobody has looked yet at {rows.Count(row => row.Length > 1 && row[1] == "open")} of them");
                var faults = Compare(noted, rows);
                if (noted.Count == 0) faults.Add("no value is read by tests alone: tools/PatchCheck/Believed.cs looks for the wrong thing");
                return faults;
            }
        }

        private static ICollection<string> Noted(ModuleDefinition mod)
        {
            HashSet<string> written = new HashSet<string>(), read = new HashSet<string>(), asked = new HashSet<string>();
            foreach (var type in mod.GetTypes())
            {
                bool test = IsOfTheTests(type);
                foreach (var step in type.Methods.Where(method => method.HasBody).SelectMany(method => method.Body.Instructions))
                {
                    if (!(step.Operand is FieldReference field) || field.DeclaringType.Scope != mod || step.OpCode != OpCodes.Ldsfld && step.OpCode != OpCodes.Ldsflda && step.OpCode != OpCodes.Stsfld) continue;
                    if (field.Name[0] == '<' || IsOfTheTests(field.DeclaringType.Resolve())) continue;
                    string name = field.DeclaringType.Name + "." + field.Name;
                    if (test)
                    {
                        if (step.OpCode != OpCodes.Stsfld) asked.Add(name);
                    }
                    else (OnlyWrites(step, field) ? written : read).Add(name);
                }
            }
            asked.IntersectWith(written);
            asked.ExceptWith(read);
            return asked;
        }

        private static bool IsOfTheTests(TypeDefinition type)
        {
            while (type.DeclaringType != null) type = type.DeclaringType;
            return type.Namespace == Tests || type.Namespace.StartsWith(Tests + ".", StringComparison.Ordinal);
        }

        // Written, counted up, or a place or an entry in it is.
        private static bool OnlyWrites(Instruction step, FieldReference field)
        {
            if (step.OpCode == OpCodes.Stsfld) return true;
            const int Near = 14; // instructions: one line of code
            var next = step.Next;
            for (int i = 0; i < Near && next != null; i++, next = next.Next)
            {
                if (next.OpCode == OpCodes.Stsfld && next.Operand is FieldReference to && to.FullName == field.FullName) return true;
                if (next.OpCode == OpCodes.Ldelema || next.OpCode.Name.StartsWith("stelem", StringComparison.Ordinal)) return true;
                if (next.Operand is MethodReference called && Array.IndexOf(Fills, called.Name) >= 0) return true;
                if (next.OpCode.FlowControl == FlowControl.Branch || next.OpCode.FlowControl == FlowControl.Return) return false;
            }
            return false;
        }

        private static readonly string[] Fills = { "Add", "Clear", "Remove", "set_Item", "Enqueue" };

        internal static List<string> Compare(ICollection<string> noted, List<string[]> rows)
        {
            var faults = noted.Where(one => rows.All(row => row[0] != one)).OrderBy(one => one, StringComparer.Ordinal)
                .Select(one => $"only tests read {one}, which the mod writes itself: say in {List} what looks at the thing itself, or let the step look").ToList();
            foreach (var row in rows)
                if (!noted.Contains(row[0])) faults.Add($"{List}: {row[0]} is no value that only tests read (any more)");
                else if (row.Length != 3 || Array.IndexOf(Kinds, row[1]) < 0 || row[2].Trim().Length < 10) faults.Add($"{List}: {row[0]} needs {string.Join(", ", Kinds)}, and why");
            faults.AddRange(rows.GroupBy(row => row[0]).Where(same => same.Count() > 1).Select(same => $"{List}: {same.Key} is there twice"));
            return faults;
        }

        // Samples, for the check of this check.
        private static class Specimen
        {
            internal static int Counted, Used;
            internal static readonly int[] OfEach = new int[4];

            internal static void Count(int slot)
            {
                Counted++;
                OfEach[slot]++;
            }

            internal static bool Uses() => ++Used > 3 && Used < 9;
            internal static int Asks(int slot) => OfEach[slot];
        }

        /// <summary>null, or what this check would not notice.</summary>
        private static string? FindsFaults()
        {
            var own = Opened.Of(typeof(Believed).Assembly.Location);
            {
                var type = own.GetTypes().First(one => one.FullName.EndsWith("Believed/Specimen", StringComparison.Ordinal));
                bool Only(string method, string field) => type.Methods.First(one => one.Name == method).Body.Instructions
                    .Where(step => step.Operand is FieldReference asked && asked.Name == field).All(step => OnlyWrites(step, (FieldReference)step.Operand));
                if (!Only(nameof(Specimen.Count), nameof(Specimen.Counted)) || !Only(nameof(Specimen.Count), nameof(Specimen.OfEach))) return "a value that the mod only counts up";
                if (Only(nameof(Specimen.Uses), nameof(Specimen.Used)) || Only(nameof(Specimen.Asks), nameof(Specimen.OfEach))) return "that the mod goes by a value itself";
            }
            var row = new[] { "A.B", "thing", "asked of the shot itself" };
            if (Compare(new[] { "A.B" }, new List<string[]>()).Count != 1) return "a value for tests without a row";
            if (Compare(new string[0], new List<string[]> { row }).Count != 1) return "a row of a value that is gone";
            return Compare(new[] { "A.B" }, new List<string[]> { row }).Count == 0 ? null : "that a value has its row";
        }
    }
}

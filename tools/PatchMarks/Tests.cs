using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;

namespace WolMultiplayer.PatchMarks
{
    // As patches are written. Marked in a copy of this program, and run there.
    internal static class Sample
    {
        internal static readonly byte[] Did = new byte[200];
        internal static int Done;

        internal static bool Holds(int number)
        {
            if (number > 5) return true;
            Done++;
            return false;
        }

        // ISSUES 755: the condition is never true.
        internal static bool LetsThrough(int number) => number > 5 || number < -5;

        internal static bool AlwaysHolds() => false;

        internal static void Changes(int number, ref int result)
        {
            if (number != 0) result = number > 5 ? Twice(number) : -number;
        }

        // ISSUES O188: a note for the patch's other half is no change to the game.
        internal static void Notes(int number, ref int result, out KeyValuePair<bool, int> __state, out bool plain)
        {
            __state = number > 5 ? new KeyValuePair<bool, int>(true, Twice(number)) : default(KeyValuePair<bool, int>);
            plain = number > 5;
            if (number > 100) result = 1;
        }

        internal static void OnlyNotes(int number, ref int result, out bool __state)
        {
            __state = number > 5 && number < 50;
            if (number > 100) result = 1;
        }

        internal static void Acts(object? thing)
        {
            if (thing == null) return;
            try { Twice(thing.ToString().Length); if (Done > 1000) throw new InvalidOperationException(); }
            catch (InvalidOperationException) { Done = 0; }
            finally { Done += 10; }
        }

        internal static int Which(int number)
        {
            switch (number)
            {
                case 0: return Twice(4);
                case 1: return 1;
                case 2: return Twice(1);
                default: foreach (int one in new List<int> { 1, 2 }) number += one; return number;
            }
        }

        internal static int Twice(int number) { Done++; return 2 * number; }
    }

    internal static class AlsoSample
    {
        internal static int Named(int number) => number > 2 ? 2 * number : 0;
        internal static int Unnamed(int number) => number;
        internal static int Lambda(int number) { Func<int, int> more = one => one + 1; return more(number); }
    }

    internal static class Tests
    {
        private static int _failed;

        private static string Number(TypeDefinition type) =>
            System.Text.RegularExpressions.Regex.Match(type.NestedTypes.SelectMany(one => one.Methods).First(one => one.Name.StartsWith("<Lambda>")).Name, @"b__(\d+)").Groups[1].Value;

        internal static int Run()
        {
            var names = new List<string>();
            byte[] made;
            using (var own = ModuleDefinition.ReadModule(Assembly.GetExecutingAssembly().Location))
            {
                var sample = own.GetType(typeof(Sample).FullName);
                foreach (var method in sample.Methods.Where(one => one.IsStatic && !one.IsConstructor).ToList()) Marker.Mark(method, sample.Fields.First(field => field.Name == "Did"), names);
                var also = own.GetType(typeof(AlsoSample).FullName);
                string wanted = also.Methods.First(one => one.Name == nameof(AlsoSample.Named)).FullName;
                Equal("System.Void Nobody::Here()", string.Join(" ", Marker.MarkAlso(new[] { also }.Concat(also.NestedTypes), new[] { "# a remark", "", wanted, "System.Void Nobody::Here()",
                    also.NestedTypes.SelectMany(one => one.Methods).First(one => one.Name.StartsWith("<Lambda>")).FullName.Replace("b__" + Number(also), "b__#") }, sample.Fields.First(field => field.Name == "Did"), names).ToArray()), "a name that nothing has is said");
                var to = new MemoryStream();
                own.Write(to);
                made = to.ToArray();
            }
            string Sets(string method) => string.Join(" ", names.Where(one => one.StartsWith("Sample." + method + "|") && one.Contains("|sets")).Select(one => one.Split('|')[2]).ToArray());
            Equal("sets", Sets("OnlyNotes"), "only the result is the game's");
            Equal("sets sets.2", Sets("Notes"), "the result and what else it was given");
            var marked = Assembly.Load(made).GetType(typeof(Sample).FullName);
            object? Call(string name, params object?[] with) => marked.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, with);
            var did = (byte[])marked.GetField("Did", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            string Found()
            {
                var reached = new HashSet<string>();
                Idle.Take(names.ToArray(), did, reached);
                return string.Join(" ", Idle.Find(names.ToArray(), reached).Select(one => one.Key.Substring(7) + one.Value[0]).OrderBy(one => one, StringComparer.Ordinal).ToArray());
            }

            Equal("Acts1 AlwaysHolds1 Changes1 Holds1 LetsThrough1 Notes1 OnlyNotes1 Twice1 Which1", Found(), "nothing was called");
            var result = new object?[] { 0, 7 };
            Equal(true, Call("Holds", 9), "still what it was");
            Equal(false, Call("LetsThrough", 3), "still what it was");
            Equal(false, Call("AlwaysHolds"), "still what it was");
            Call("Changes", result);
            Call("Acts", new object?[] { null });
            Equal(1, Call("Which", 1), "still what it was");
            Equal("Acts4 Changes2 Holds3 LetsThrough5 Notes1 OnlyNotes1 Twice1 Which4", Found(), "called, and none did what it is for");

            Equal(false, Call("Holds", 2), "the game's method held");
            Equal(true, Call("LetsThrough", 9), "one let through");
            result[0] = 9;
            Call("Changes", result);
            Equal(18, result[1], "the result, with something on the stack at a mark");
            Call("Acts", "four");
            Equal(8, Call("Which", 0), "the first of several");
            Equal(6, Call("Which", 3), "a loop");
            foreach (int number in new[] { 1, 20, 200 })
            {
                Call("Notes", number, 0, null, null);
                Call("OnlyNotes", number, 0, null);
            }
            Equal("", Found(), "each did it once");

            // Methods that are no patches, by their names. None of them counts as a patch that never did anything.
            var others = Assembly.Load(made).GetType(typeof(AlsoSample).FullName);
            int At(string part) => names.FindIndex(one => one.EndsWith("|also") && one.Contains(part));
            Equal(2, names.Count(one => one.EndsWith("|also")), "only those that were named");
            others = marked.Assembly.GetType(typeof(AlsoSample).FullName);
            Equal(6, others.GetMethod("Named", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { 3 }), "still what it was");
            Equal(1, (int)did[At("::Named(")], "it was called");
            Equal(0, (int)did[At("<Lambda>")], "it was not called");
            Equal(4, others.GetMethod("Lambda", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { 3 }), "a lambda, still what it was");
            Equal(1, (int)did[At("<Lambda>")], "found though the compiler numbers it");
            Equal("", Found(), "no patch, so nothing that never did anything");

            // The gate: only a reason lets a patch pass that never did anything, and what no test makes is named all the same.
            var idle = new[] { "A.Guard", "A.Untested", "A.Forgotten", "A.Empty" }.Select(one => new KeyValuePair<string, string>(one, "1 never called")).ToList();
            var answers = new Dictionary<string, string> { { "A.Guard", "A.Guard\ta guard" }, { "A.Untested", "A.Untested\tno test: a rare moment" }, { "A.Empty", "A.Empty\t " } };
            Equal("A.Forgotten A.Empty", string.Join(" ", Idle.Unexplained(idle, answers).ToArray()), "without a reason it stops the gate");
            Equal("A.Untested: a rare moment", string.Join(" ", Idle.Untested(idle, answers).ToArray()), "named though it passes");
            // A row that only luck has reached stays.
            var mine = new[] { "A.Guard|1|ran", "A.Guard|2|false", "A.Untested|3|ran", "B.Other|4|ran" };
            Equal("A.Untested", string.Join(" ", Idle.Busy(mine, new byte[] { 1, 0, 1, 1 }, answers).ToArray()), "a guard that held nothing back did not do what it is for");
            Equal("A.Guard", string.Join(" ", Idle.Busy(mine, new byte[] { 1, 1, 0, 0 }, answers).ToArray()), "this one did");
            Equal(true, Idle.Judge(true, new List<string> { "late-join-replay" }, 2794).Contains("in 1 of 2794 games (late-join-replay)"), "how often, and in which test");
            Equal("is gone: take it off", Idle.Judge(false, new List<string>(), 2794), "nothing by that name is left");
            Console.WriteLine(_failed == 0 ? "PatchMarks: its tests passed" : $"PatchMarks: {_failed} of its tests failed");
            return _failed == 0 ? 0 : 1;
        }

        private static void Equal(object? wanted, object? got, string what)
        {
            if (Equals(wanted, got)) return;
            _failed++;
            Console.WriteLine($"FAIL {what}: '{got}' instead of '{wanted}'");
        }
    }
}

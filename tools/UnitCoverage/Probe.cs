// Added to the unit tests by tools/UnitCoverage; never part of a normal build of them.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace WolMultiplayer.Tests
{
    public static class Probe
    {
        private static readonly bool[] Ran = new bool[100000], WasTrue = new bool[100000], WasFalse = new bool[100000], Reached = new bool[100000];
        private static int _change = -1;

        public static void S(int statement) => Ran[statement] = true;

        public static bool B(int condition, bool value)
        {
            (value ? WasTrue : WasFalse)[condition] = true;
            return value;
        }

        // Is this change of the code the one to try?
        public static bool M(int change)
        {
            Reached[change] = true;
            return change == _change;
        }

        // map <file>             runs every test, one after the other, and writes what it went through
        // change <n> <tests...>  runs these tests with one change made; exit code 1: noticed, 0: not
        private static int Main(string[] args)
        {
            // RunnerTests start this program again as a worker of the runner, not as a measurement.
            if (args[0].StartsWith("--")) return Program.Main(args);
            // Some tests read files of the repository and look for them from their own folder upwards.
            AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", Environment.GetEnvironmentVariable("UNIT_COVERAGE_ROOT"));
            var tests = typeof(Probe).Assembly.GetTypes()
                .SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                .Where(m => m.GetCustomAttribute<TestAttribute>() != null)
                .OrderBy(Name, StringComparer.Ordinal).ToList();
            if (args[0] == "change")
            {
                _change = int.Parse(args[1]);
                foreach (string name in args.Skip(2))
                    if (!Passes(tests.First(t => Name(t) == name))) return 1;
                return 0;
            }
            var lines = new List<string>();
            foreach (var test in tests)
            {
                Array.Clear(Reached, 0, Reached.Length);
                var clock = Stopwatch.StartNew();
                bool passed = Passes(test);
                lines.Add($"test\t{Name(test)}\t{clock.ElapsedMilliseconds}\t{(passed ? "pass" : "FAIL")}\t{List(Reached)}");
            }
            lines.Add("ran\t" + List(Ran));
            lines.Add("true\t" + List(WasTrue));
            lines.Add("false\t" + List(WasFalse));
            File.WriteAllLines(args[1], lines);
            return 0;
        }

        private static string Name(MethodInfo m) => m.DeclaringType!.Name + "." + m.Name;

        private static string List(bool[] marks) => string.Join(",", Enumerable.Range(0, marks.Length).Where(i => marks[i]));

        private static bool Passes(MethodInfo test)
        {
            var got = new Collected();
            bool threw = false;
            var thread = new Thread(() =>
            {
                Collected.Current.Value = got;
                try { test.Invoke(null, null); }
                catch (Exception e) { threw = !(e.InnerException is SkipException); }
            }) { IsBackground = true };
            thread.Start();
            thread.Join();
            lock (got.Failures) lock (Collected.Outside.Failures)
                return !threw && got.Failures.Count == 0 && Collected.Outside.Failures.Count == 0;
        }
    }
}

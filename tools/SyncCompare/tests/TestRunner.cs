// Any static method marked [Test] is run. The runner is that of WolMultiplayer.Tests (Workers.cs): several processes, in each one test after the other.
// Side by side in ONE process they waited for each other: they make many short-lived lists, and all threads stand still whenever those are collected.
// Arguments: optional substrings; only tests whose "Class.Method" contains one of them run.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using WolMultiplayer.Tests; // Workers.cs

namespace SyncCompare.Tests
{
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class TestAttribute : Attribute { public bool Long; } // begins first

    internal static class T
    {
        [ThreadStatic] private static List<string>? _failures;  // of the test that this thread runs
        internal static List<string> Failures => _failures ??= new List<string>();
        [ThreadStatic] private static List<string>? _notes;
        internal static List<string> Notes => _notes ??= new List<string>();    // printed after the test's name
        [ThreadStatic] internal static int WithItselfDone; // CompareTests, in this test. Here, as the tests of Catalog share this runner but not that class
        internal static int Checks;

        internal static void Check(bool ok, string what)
        {
            Interlocked.Increment(ref Checks);
            if (!ok) Failures.Add(what);
        }
    }

    internal static class TestRunner
    {
        private static int Main(string[] args)
        {
            var wrong = new List<string>();
            var all = Found.In<TestAttribute>(typeof(TestRunner).Assembly.GetTypes(), wrong, m => false, m => m.Long ? 1 : 0);
            if (args.Length == 2 && args[0] == Worker.Word) return Worker.Serve(args[1], all, Run, () => Worker.Last(Volatile.Read(ref T.Checks), new string[0]));
            return Runner.RunAll(all, wrong, args);
        }

        // On a thread of its own, which is the only one that knows its failures.
        private static Answer Run(int number, Found test)
        {
            var answer = new Answer { Test = number };
            var thread = new Thread(() =>
            {
                var took = Stopwatch.StartNew();
                var before = Process.GetCurrentProcess().TotalProcessorTime;
                int checks = Volatile.Read(ref T.Checks);
                try { test.Method.Invoke(null, null); }
                catch (TargetInvocationException e) { T.Failures.Add("unhandled " + e.InnerException); }
                answer.Failures = T.Failures;
                answer.Notes = T.Notes;
                answer.Seconds = took.Elapsed.TotalSeconds;
                answer.Computed = (Process.GetCurrentProcess().TotalProcessorTime - before).TotalSeconds;
                answer.ChecksSoFar = Volatile.Read(ref T.Checks);
                answer.Checks = answer.ChecksSoFar - checks;
            }) { IsBackground = true };
            thread.Start();
            var clock = new Silence();
            while (clock.Ms <= HangsMs) if (thread.Join(20)) return answer;
            return new Answer { Test = number, Finished = false, Failures = { $"hangs: not over after {HangsMs / 1000} s" }, ChecksSoFar = Volatile.Read(ref T.Checks) };
        }

        private const int HangsMs = 600000;
    }
}

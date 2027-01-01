// Hand-rolled test runner (no test framework is available offline).
// A test is any static method marked [Test]; new files under tests/ need no registration.
// Arguments: optional substrings; only tests whose "Class.Method" contains one of them run.
// The tests run in several processes at once (Workers.cs), in each of them one after the other: the mod is full of static
// fields, and so no two tests ever share one at the same time. Nothing has to be marked for that.
// [Test(Waits = true)] marks a test that mostly sits in a timeout and shares nothing with others:
// those run all at once, in a process of their own.
// [Test(Parts = n)] marks one that computes for many seconds: those begin first, and with more than 1 it runs as n tests at once, each of which tries its
// share of the orders (Orders.Try). A mark that is missing costs time and nothing else.
// UNIT_WORKERS=<n>: how many processes (else as many as .NET may use processors, at most 8: DOTNET_PROCESSOR_COUNT limits that).
// UNIT_TIMES=<file>: name, seconds, seconds of computing (all threads), checks and process of every test.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace WolMultiplayer.Tests
{
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class TestAttribute : Attribute { public bool Waits; public int Parts; }

    // What one test collected. It follows the test into the threads the test (or the code under
    // test) starts, so tests can run at the same time.
    internal sealed class Collected
    {
        internal static readonly AsyncLocal<Collected?> Current = new AsyncLocal<Collected?>();
        internal static readonly Collected Outside = new Collected(); // a thread of no test
        internal static Collected Now => Current.Value ?? Outside;

        internal int Checks;
        internal int Signs; // of life: a long test on a busy computer is not one that hangs
        internal readonly List<string> Failures = new List<string>();
        internal readonly List<string> Defects = new List<string>();
        internal readonly List<string> Log = new List<string>();
    }

    internal sealed class SkipException : Exception
    {
        public SkipException(string why) : base(why) { }
    }

    internal static class T
    {
        internal static int Checks;
        internal static int Threads = 4; // how many a test may start to compute with; 1 in the processes of the runner
        internal static int Part, Parts = 1; // which share of its orders this test is to try (TestAttribute.Parts)

        internal static void Check(bool ok, string what)
        {
            Interlocked.Increment(ref Checks);
            Interlocked.Increment(ref Collected.Now.Checks);
            GoesOn();
            if (!ok) { var list = Collected.Now.Failures; lock (list) list.Add(what); }
        }

        // For a test with many rounds that check nothing while all is well.
        internal static void GoesOn() => Interlocked.Increment(ref Collected.Now.Signs);

        internal static void Equal<TValue>(TValue expected, TValue actual, string what) =>
            Check(EqualityComparer<TValue>.Default.Equals(expected, actual),
                  $"{what}: expected {expected}, got {actual}");

        internal static void Throws<TException>(Action a, string what) where TException : Exception
        {
            try { a(); }
            catch (TException) { Check(true, what); return; }
            catch (Exception e)
            {
                Check(false, $"{what}: expected {typeof(TException).Name}, got {e.GetType().Name}: {e.Message}");
                return;
            }
            Check(false, $"{what}: expected {typeof(TException).Name}, nothing was thrown");
        }

        // A product defect a test can demonstrate but whose fix belongs to another work package:
        // printed on every run, does not fail it.
        internal static void KnownDefect(bool present, string what)
        {
            if (present) { var list = Collected.Now.Defects; lock (list) list.Add(what); }
        }

        internal static void Skip(string why) => throw new SkipException(why);

        // A defect whose fix is in a package that may not be merged yet (see Merged in the csproj):
        // reported while it is not, a failure once it is.
        internal static void Pending(bool present, bool fixMerged, string what)
        {
            if (fixMerged) Check(!present, what);
            else KnownDefect(present, what);
        }
    }

    internal static class Program
    {
        internal const int TestTimeoutMs = 60000;

        private static List<string> Copy(List<string> list)
        {
            lock (list) return list.ToList();
        }

        /// <summary>Runs one test on a thread of its own.</summary>
        internal static Answer Run(int number, Found test, int timeoutMs)
        {
            T.Threads = 1;
            T.Part = test.Part;
            T.Parts = Math.Max(1, test.Parts);
            var got = new Collected();
            Exception? error = null;
            double seconds = 0, computed = 0;
            var thread = new Thread(() =>
            {
                Collected.Current.Value = got;
                var before = Process.GetCurrentProcess().TotalProcessorTime;
                var took = Stopwatch.StartNew();
                try { test.Method.Invoke(null, null); }
                catch (TargetInvocationException e) { error = e.InnerException; }
                catch (Exception e) { error = e; }
                seconds = took.Elapsed.TotalSeconds;
                computed = (Process.GetCurrentProcess().TotalProcessorTime - before).TotalSeconds;
            }) { IsBackground = true };
            thread.Start();
            var answer = new Answer { Test = number, Finished = Wait.End(thread, timeoutMs, () => Volatile.Read(ref got.Signs), out double without) };
            if (without > timeoutMs) answer.Notes.Add($"got no processor for {without / 1000:0} s: no hang (Silence.cs)"); // 993 called it one
            answer.Failures = Copy(got.Failures);
            if (!answer.Finished) answer.Failures.Add($"hangs: no sign of life for {timeoutMs / 1000.0:0.#} s, {WhereItWaits(thread)}");
            else if (error is SkipException) answer.Skip = error.Message;
            else if (error != null) answer.Failures.Add("unhandled " + error);
            answer.Defects = Copy(got.Defects);
            var log = Copy(got.Log);
            answer.Log = log.Skip(Math.Max(0, log.Count - 10)).ToList();
            answer.Seconds = seconds;
            answer.Computed = computed;
            answer.Checks = Volatile.Read(ref got.Checks);
            answer.ChecksSoFar = Volatile.Read(ref T.Checks);
            return answer;
        }

        /// <summary>The call in which a hanging test waits. Two tests of the connection hung once each in a full set (30 December), and nothing said where.
        /// Whoever waits in the runtime can be interrupted, and shows its way there as it is; whoever computes, or waits in Windows itself, cannot.</summary>
        private static string WhereItWaits(Thread thread)
        {
            string way = "";
            void Look(object? _, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
            {
                if (e.Exception is ThreadInterruptedException && Thread.CurrentThread == thread && way == "") Volatile.Write(ref way, new StackTrace(false).ToString());
            }
            AppDomain.CurrentDomain.FirstChanceException += Look;
            try
            {
                thread.Interrupt();
                Wait.Until(() => Volatile.Read(ref way) != "", 1000);
            }
            finally { AppDomain.CurrentDomain.FirstChanceException -= Look; }
            var calls = way.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("at ") && !l.Contains(nameof(WhereItWaits)) && !l.Contains("ExceptionServices")).Take(14).Select(l => l.Substring(3)).ToArray();
            return calls.Length == 0 ? "and does not wait: it computes, or waits in Windows itself" : "waits in " + string.Join(" < ", calls);
        }

        internal static int Serve(string pipe, List<Found> tests, Func<Found, int> timeoutMs) => Worker.Serve(pipe, tests,
            (number, test) => Run(number, test, timeoutMs(test)), () => Worker.Last(Volatile.Read(ref T.Checks), Copy(Collected.Outside.Failures)));

        internal static int Main(string[] args)
        {
            // A decimal comma, on every thread: the games of a test run write numbers as in en-US (AutoTest/OwnWorld.cs), some players' do not.
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.DefaultThreadCurrentCulture =
                System.Globalization.CultureInfo.GetCultureInfo("de-DE");
            var wrong = new List<string>();
            var all = Found.In<TestAttribute>(typeof(Program).Assembly.GetTypes(), wrong, m => m.Waits, m => m.Parts);
            if (args.Length == 2 && args[0] == Worker.Word) return Serve(args[1], all, _ => TestTimeoutMs);
            if (args.Length == 2 && args[0] == RunnerTests.Word)
                return Serve(args[1], RunnerTests.Faulty, RunnerTests.TimeoutMs);
            return Runner.RunAll(all, wrong, args);
        }
    }
}

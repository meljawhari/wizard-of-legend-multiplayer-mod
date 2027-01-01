// Hand-rolled test runner, same style as WolMultiplayer.Tests (no test framework is available offline).
// A test is any static method marked [Test]. Arguments: optional substrings of "Class.Method".
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;

namespace NetChaos.Tests
{
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class TestAttribute : Attribute { }

    internal static class T
    {
        private static readonly List<string> _failures = new List<string>();
        internal static int Checks;

        internal static void Check(bool ok, string what)
        {
            Interlocked.Increment(ref Checks);
            if (!ok) lock (_failures) _failures.Add(what);
        }

        internal static void Equal<TValue>(TValue expected, TValue actual, string what) =>
            Check(EqualityComparer<TValue>.Default.Equals(expected, actual), $"{what}: expected {expected}, got {actual}");

        internal static void Between(double low, double high, double actual, string what) =>
            Check(actual >= low && actual <= high, $"{what}: expected {low} to {high}, got {actual}");

        internal static string Throws<TException>(Action a, string what) where TException : Exception
        {
            try { a(); }
            catch (TException e) { Check(true, what); return e.Message; }
            Check(false, $"{what}: expected {typeof(TException).Name}, nothing was thrown");
            return "";
        }

        internal static bool WaitFor(Func<bool> done, int timeoutMs)
        {
            var clock = new WolMultiplayer.Tests.Silence();
            while (!done())
            {
                if (clock.Ms > timeoutMs) return false;
                Thread.Sleep(2);
            }
            return true;
        }

        internal static string[] TakeFailures()
        {
            lock (_failures) { var a = _failures.ToArray(); _failures.Clear(); return a; }
        }
    }

    // Several copies of this repository are tested on one computer at the same time: each run has a hundred ports of its own.
    internal static class TestPorts
    {
        internal static int First { get; private set; }

        // The lock holds until the process ends, however it ends.
        internal static IDisposable Take()
        {
            for (int first = 18000; first < 28000; first += 100)
            {
                var mine = new Mutex(false, "WolNetChaosTests" + first);
                bool got;
                try { got = mine.WaitOne(0); }
                catch (AbandonedMutexException) { got = true; }
                if (got && Enumerable.Range(first, 100).All(IsFree))
                {
                    First = first;
                    Console.WriteLine($"UDP ports {first} to {first + 99}");
                    return mine;
                }
                mine.Dispose();
            }
            throw new InvalidOperationException("no hundred free UDP ports");
        }

        private static bool IsFree(int port)
        {
            try { using var s = new UdpClient(new IPEndPoint(IPAddress.Loopback, port)); return true; }
            catch (SocketException) { return false; }
        }
    }

    internal static class TestRunner
    {
        private const int TestTimeoutMs = 60000;

        private static int Main(string[] args)
        {
            using var _ = TestPorts.Take();
            return RunTests(args);
        }

        private static int RunTests(string[] args)
        {
            var tests = typeof(TestRunner).Assembly.GetTypes()
                .SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                .Where(m => m.GetCustomAttribute<TestAttribute>() != null)
                .Select(m => (Name: m.DeclaringType!.Name + "." + m.Name, Method: m))
                .Where(x => args.Length == 0 || args.Any(a => x.Name.Contains(a, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(x => x.Name, StringComparer.Ordinal)
                .ToList();

            int failed = 0;
            foreach (var (name, method) in tests)
            {
                Exception? error = null;
                var thread = new Thread(() =>
                {
                    try { method.Invoke(null, null); }
                    catch (TargetInvocationException e) { error = e.InnerException; }
                }) { IsBackground = true };
                thread.Start();
                var clock = new WolMultiplayer.Tests.Silence();
                bool finished;
                while (!(finished = thread.Join(20)) && clock.Ms <= TestTimeoutMs) { }

                var failures = T.TakeFailures().ToList();
                if (!finished) failures.Add($"still running after {TestTimeoutMs / 1000} s");
                if (error != null) failures.Add("unhandled " + error);
                Console.WriteLine((failures.Count > 0 ? "FAIL " : "PASS ") + name);
                foreach (var f in failures.Take(20)) Console.WriteLine("     " + f);
                if (failures.Count > 0) failed++;
            }

            Console.WriteLine($"{tests.Count - failed} passed, {failed} failed, {T.Checks} checks");
            // Nothing ran is a failure: a broken filter or discovery must not look green.
            return failed > 0 || tests.Count == 0 ? 1 : 0;
        }
    }
}

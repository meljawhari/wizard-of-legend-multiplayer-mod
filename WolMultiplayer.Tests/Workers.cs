// Runs the tests in several processes. The first process finds them, hands them out one by one to the others (the same program again, with
// the name of a pipe) and is the only one that counts and reports. What a worker does not answer for is a failure: a test that hangs or ends
// its process is named, its process replaced, and the rest still runs.
// The tests of tools/SyncCompare and tools/Catalog use this file too (their TestRunner.cs): nothing in it knows what a test is made of.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading;

namespace WolMultiplayer.Tests
{
    /// <summary>On a class whose tests start other programs: these run one after the other. A full computer can take a minute to start one, and longer for several.</summary>
    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class StartsProgramsAttribute : Attribute { }

    internal sealed class Found
    {
        internal string Name = "";
        internal MethodInfo Method = null!;
        internal bool Waits, StartsPrograms;
        internal int Part, Parts; // Parts: 0 = short, 1 = long, more = cut up, and this is number Part of them, from 0

        private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        internal static bool CanRun(MethodInfo method) => method.IsStatic && method.GetParameters().Length == 0 && !method.ContainsGenericParameters;

        /// <summary>Every test in the types, in order of name. wrong: marked, but nothing that can be run.</summary>
        internal static List<Found> In<TMark>(IEnumerable<Type> types, List<string> wrong, Func<TMark, bool> waits, Func<TMark, int> parts) where TMark : Attribute
        {
            var all = new List<Found>();
            foreach (var method in types.SelectMany(t => t.GetMethods(Any)))
            {
                var mark = method.GetCustomAttribute<TMark>();
                if (mark == null) continue;
                string name = method.DeclaringType!.Name + "." + method.Name;
                if (!CanRun(method)) wrong.Add(name);
                else
                    for (int part = 0, n = parts(mark); part < Math.Max(1, n); part++)
                        all.Add(new Found { Name = n > 1 ? $"{name}, part {part + 1} of {n}" : name, Method = method, Waits = waits(mark), Part = part, Parts = n,
                            StartsPrograms = method.DeclaringType.GetCustomAttribute<StartsProgramsAttribute>() != null });
            }
            return all.OrderBy(t => t.Name, StringComparer.Ordinal).ToList();
        }
    }

    /// <summary>What a worker says about one test, or at its end about itself (Test = -1).</summary>
    internal sealed class Answer
    {
        public int Test { get; set; }
        public bool Finished { get; set; } = true;
        public string? Skip { get; set; }
        public double Seconds { get; set; }
        /// <summary>By all threads of the process. Of tests that wait together it says nothing about the single one.</summary>
        public double Computed { get; set; }
        public int Checks { get; set; }
        /// <summary>All checks in this process until now, also those of no test.</summary>
        public int ChecksSoFar { get; set; }
        public List<string> Failures { get; set; } = new List<string>();
        public List<string> Defects { get; set; } = new List<string>();
        public List<string> Log { get; set; } = new List<string>();
        /// <summary>Said under its name, also if all is well.</summary>
        public List<string> Notes { get; set; } = new List<string>();
    }

    /// <summary>A process that runs tests for the first one.</summary>
    internal static class Worker
    {
        internal const string Word = "--worker";

        /// <summary>Runs one test and says how it went.</summary>
        internal delegate Answer Run(int number, Found test);

        internal static Answer Last(int checks, IEnumerable<string> failures) => new Answer { Test = -1, Failures = failures.ToList(), ChecksSoFar = checks };

        /// <summary>Each line is "[number] [name]", or several of them with tabs between: those run at once. An empty line is the end.</summary>
        internal static int Serve(string pipeName, List<Found> all, Run run, Func<Answer> last)
        {
            using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            pipe.Connect(60000);
            var reader = new StreamReader(pipe);
            var writer = new StreamWriter(pipe) { AutoFlush = true };
            void Say(Answer answer) { lock (writer) writer.WriteLine(JsonSerializer.Serialize(answer)); }

            var orders = new BlockingCollection<string>();
            new Thread(() =>
            {
                try { while (reader.ReadLine() is string line) orders.Add(line); }
                catch (IOException) { }
                Environment.Exit(3); // the first process is gone or wants no more of this one, whatever a test is doing now
            }) { IsBackground = true }.Start();

            while (true)
            {
                string order = orders.Take();
                if (order.Length == 0) break;
                var together = new List<Thread>();
                foreach (string one in order.Split('\t'))
                {
                    string[] said = one.Split(' ', 2);
                    int number = int.Parse(said[0]);
                    if (all[number].Name != said[1]) throw new InvalidOperationException("another list of tests: " + one);
                    var thread = new Thread(() => Say(run(number, all[number])));
                    together.Add(thread);
                    thread.Start();
                }
                foreach (var thread in together) thread.Join();
            }
            Say(last());
            orders.Take(); // stays until the first process has read that and lets go
            return 0;
        }
    }

    /// <summary>The first process.</summary>
    internal sealed class Runner
    {
        private readonly List<Found> _all;
        private readonly Func<string, ProcessStartInfo> _start;
        private readonly TextWriter _out;
        internal TextWriter? Errors; // gets what the workers write there
        private readonly object _gate = new object();
        private readonly Queue<int> _long, _programs, _left;
        private readonly int[] _answers;
        private readonly List<string> _times = new List<string>();
        private readonly List<string> _stray = new List<string>();
        private int _processes, _passed, _failed, _skipped, _defects;
        private long _checks;

        /// <param name="start">How to start a worker that listens on the pipe of this name.</param>
        internal Runner(List<Found> all, IEnumerable<int> chosen, Func<string, ProcessStartInfo> start, TextWriter output)
        {
            _all = all;
            _start = start;
            _out = output;
            _answers = new int[all.Count];
            Chosen = chosen.ToList();
            _long = new Queue<int>(Chosen.Where(i => all[i].Parts > 0 && !all[i].Waits && !all[i].StartsPrograms).OrderByDescending(i => all[i].Parts));
            _programs = new Queue<int>(Chosen.Where(i => all[i].StartsPrograms && !all[i].Waits));
            _left = new Queue<int>(Chosen.Where(i => all[i].Parts == 0 && !all[i].Waits && !all[i].StartsPrograms));
        }

        private List<int> Chosen { get; }

        internal int Run(int workers, List<string> wrong, string? timesFile)
        {
            var took = Stopwatch.StartNew();
            foreach (string name in wrong) Fail(name, new List<string> { "is marked as a test, but only a static method without parameters can be one" });

            var waiting = Chosen.Where(i => _all[i].Waits).ToArray();
            workers = Math.Max(1, workers);
            // The long ones first, so that none is left for the end. Beside them one process more with those that start programs, in order,
            // and then with the others, of which most wait more than they compute.
            // So there is never more than one busy thread too many.
            var others = new List<Thread>();
            int busy = Math.Min(workers, _long.Count + _left.Count);
            if (waiting.Length > 0) others.Add(Begin(0, Once(waiting)));
            for (int place = 1; place <= busy; place++) others.Add(Begin(place, () => Next(_long) ?? Next(_left)));
            if (_programs.Count > 0 || _long.Count > 0 && _left.Count > 0) others.Add(Begin(busy + 1, () => Next(_programs) ?? Next(_left)));
            foreach (var thread in others) thread.Join();

            foreach (int i in Chosen.Where(i => _answers[i] != 1)) Fail(_all[i].Name, new List<string> { $"was run {_answers[i]} times instead of once" });
            if (_stray.Count > 0) Fail("a thread that belongs to no test", _stray);
            if (timesFile != null) File.WriteAllLines(timesFile, _times.OrderBy(t => t, StringComparer.Ordinal));

            _out.WriteLine($"{took.Elapsed.TotalSeconds:0} s in {_processes} processes");
            _out.WriteLine($"{_passed} passed, {_failed} failed, {_skipped} skipped, {_checks} checks, {_defects} known defect(s)");
            // Nothing ran is a failure: a broken filter or discovery must not look green.
            return _failed > 0 || Chosen.Count == 0 ? 1 : 0;
        }

        private Thread Begin(int place, Func<int[]?> next)
        {
            var thread = new Thread(() => Safely(() => Serve(place, next)));
            thread.Start();
            return thread;
        }

        private int[]? Next(Queue<int> tests)
        {
            lock (_gate) return tests.Count > 0 ? new[] { tests.Dequeue() } : null;
        }

        private static Func<int[]?> Once(int[]? tests) => () => { var now = tests; tests = null; return now; };

        private void Safely(Action serve)
        {
            try { serve(); }
            catch (Exception e) { Fail("the runner itself", new List<string> { e.ToString() }); }
        }

        // One worker after the other in this place, until there is nothing left to hand out.
        private void Serve(int place, Func<int[]?> next)
        {
            for (int[]? order = next(); order != null;)
            {
                string name = "wol-unit-" + Guid.NewGuid().ToString("N");
                using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                var info = _start(name);
                info.RedirectStandardError = true;
                using var process = Process.Start(info) ?? throw new InvalidOperationException("no process");
                var words = new LastWords(process, Errors);
                try
                {
                    var connected = pipe.WaitForConnectionAsync();
                    while (!connected.Wait(50))
                        if (process.HasExited) throw new InvalidOperationException($"a worker ended before it began, exit code {process.ExitCode}; {string.Join(" | ", words.Said())}");
                    lock (_gate) _processes++;
                    var reader = new StreamReader(pipe);
                    var writer = new StreamWriter(pipe) { AutoFlush = true };
                    int checks = 0;
                    var before = new List<string>(); // what this process ran
                    bool useful = true;
                    for (; order != null && useful; order = next())
                    {
                        Tell(writer, string.Join("\t", order.Select(i => $"{i} {_all[i].Name}")));
                        var open = new HashSet<int>(order);
                        while (open.Count > 0)
                        {
                            var answer = Read(reader);
                            if (answer == null)
                            {
                                process.WaitForExit(60000);
                                string how = !process.HasExited ? "still there" : process.ExitCode == Ended ? $"exit code {Ended}: ended from outside, as by a time limit, which says nothing about the test" : $"exit code {process.ExitCode}";
                                var said = words.Said();
                                foreach (int i in open) { Count(i); Fail(_all[i].Name, new List<string> { $"its process ended before the test did ({how})" }.Concat(said).ToList(), before); }
                                useful = false;
                                break;
                            }
                            if (!open.Remove(answer.Test)) throw new InvalidOperationException("an answer about a test that was not asked for: " + answer.Test);
                            checks = Math.Max(checks, answer.ChecksSoFar);
                            Report(answer, place, before);
                            useful &= answer.Finished; // what hangs still changes what the tests after it look at
                        }
                        before.AddRange(order.Select(i => _all[i].Name));
                    }
                    if (useful)
                    {
                        Tell(writer, "");
                        var last = Read(reader);
                        if (last == null || last.Test != -1) lock (_gate) _stray.Add("a process ended without its last word, after " + before.LastOrDefault() + "; " + string.Join(" | ", words.Said()));
                        else { checks = last.ChecksSoFar; lock (_gate) _stray.AddRange(last.Failures); }
                    }
                    lock (_gate) _checks += checks;
                }
                finally
                {
                    if (!process.HasExited) try { process.Kill(true); } catch (InvalidOperationException) { } // it ended just now
                }
            }
        }

        private static void Tell(StreamWriter writer, string order)
        {
            try { writer.WriteLine(order); }
            catch (IOException) { } // it is gone: the next Read says so
        }

        // "timeout 170" around a whole set ended its workers, and four tests that were right stood there as failures (2026-12-30). It stays one: not everything was run.
        private const int Ended = 128 + 15; // SIGTERM

        private static Answer? Read(StreamReader reader)
        {
            try { return reader.ReadLine() is string line ? JsonSerializer.Deserialize<Answer>(line) : null; }
            catch (IOException) { return null; }
        }

        private void Count(int test) { lock (_gate) _answers[test]++; }

        private void Report(Answer answer, int place, List<string> before)
        {
            string name = _all[answer.Test].Name;
            Count(answer.Test);
            lock (_gate)
            {
                _times.Add(FormattableString.Invariant($"{name}\t{answer.Seconds:0.000}\t{answer.Computed:0.000}\t{answer.Checks}\t{place}"));
                if (answer.Failures.Count > 0) Fail(name, answer.Failures, before, answer.Log);
                else if (answer.Skip != null) { _skipped++; _out.WriteLine($"SKIP {name}: {answer.Skip}"); }
                else { _passed++; _out.WriteLine("PASS " + name + (answer.Seconds < 0.3 ? "" : $" ({answer.Seconds:0.0} s)")); }
                foreach (string note in answer.Notes) _out.WriteLine("     " + note);
                foreach (string defect in answer.Defects) { _defects++; _out.WriteLine("     KNOWN DEFECT: " + defect); }
            }
        }

        private void Fail(string name, List<string> why, List<string>? before = null, List<string>? log = null)
        {
            lock (_gate)
            {
                _failed++;
                _out.WriteLine("FAIL " + name);
                foreach (string line in why.Take(20)) _out.WriteLine("     " + line);
                if (why.Count > 20) _out.WriteLine($"     ... {why.Count - 20} more");
                foreach (string line in log ?? new List<string>()) _out.WriteLine("     log: " + line);
                // Alone it may pass: then one of these left something behind.
                if (before != null && before.Count > 0) _out.WriteLine("     ran before it in the same process: " + string.Join(" ", before.AsEnumerable().Reverse().Take(5)) + (before.Count > 5 ? $" and {before.Count - 5} more" : ""));
            }
        }

        // What a worker writes as it dies: the exception that nobody caught, of whichever thread, and the first lines of its way. The answer of its tests goes through the pipe, so
        // only its exit code was told (-532462766, 2026-12-30 21:47): the test that ran just then was red, and it was a thread that an earlier one had left behind.
        private sealed class LastWords
        {
            private const int Most = 12;
            private readonly List<string> _lines = new List<string>();
            private readonly ManualResetEventSlim _over = new ManualResetEventSlim();

            internal LastWords(Process process, TextWriter? errors)
            {
                process.ErrorDataReceived += (_, e) =>
                {
                    if (e.Data == null) { _over.Set(); return; }
                    errors?.WriteLine(e.Data);
                    lock (_lines)
                    {
                        if (e.Data.StartsWith("Unhandled exception", StringComparison.Ordinal) || e.Data.StartsWith("Stack overflow", StringComparison.Ordinal)) _lines.Clear();
                        if (e.Data.Trim().Length > 0 && _lines.Count < Most) _lines.Add(e.Data.Trim());
                    }
                };
                process.BeginErrorReadLine();
            }

            internal List<string> Said()
            {
                _over.Wait(5000); // it has ended: the rest is on its way, unless a program that it started still has the same output
                lock (_lines) return _lines.Count == 0 ? new List<string> { "it left no word of its own" } : _lines.Select(line => "its last words: " + line).ToList();
            }
        }

        /// <summary>This program once more, as a worker.</summary>
        internal static ProcessStartInfo Again(params string[] args)
        {
            var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
            info.ArgumentList.Add(typeof(Runner).Assembly.Location);
            foreach (string arg in args) info.ArgumentList.Add(arg);
            return info;
        }

        /// <summary>The run of a test program: all tests, or those whose name contains one of the words.</summary>
        internal static int RunAll(List<Found> all, List<string> wrong, string[] words)
        {
            var chosen = Enumerable.Range(0, all.Count)
                .Where(i => words.Length == 0 || words.Any(a => all[i].Name.Contains(a, StringComparison.OrdinalIgnoreCase)));
            if (!int.TryParse(Environment.GetEnvironmentVariable("UNIT_WORKERS"), out int workers)) workers = Math.Min(8, Environment.ProcessorCount); // the merge check builds beside it
            return new Runner(all, chosen, pipe => Again(Worker.Word, pipe), Console.Out) { Errors = Console.Error }.Run(workers, wrong, Environment.GetEnvironmentVariable("UNIT_TIMES"));
        }
    }
}

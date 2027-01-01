// The runner itself (Workers.cs): what fails, hangs, throws or ends its process is red, whatever runs beside it, and nothing gets lost.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace WolMultiplayer.Tests
{
    [StartsPrograms]
    internal static class RunnerTests
    {
        internal const string Word = "--faulty-worker";
        // Without a sign of life, for the four that are meant to hang. No other one has a short limit: with a tenth of a core for itself a new process needs longer than that only
        // to compile its first test, so good ones were called hanging (a hand-in of 2026-12-29 21:14, with 18 patch checks beside it: both Meets).
        private const int HangsMs = 1500;
        internal static int TimeoutMs(Found test) => test.Name is "Hangs" or "Spins" or "WaitsForever" or "MeetsNobody" ? HangsMs : Program.TestTimeoutMs;

        // Tests for a runner within the test. Without the mark, or the real run would take them for its own.
        private static class Examples
        {
            private static int _inThisProcess;

            private static void Good() => T.Check(true, "good");
            private static void GoodToo() { T.Check(true, "one"); T.Check(true, "two"); }
            private static void GoodButSlow() { Thread.Sleep(400); T.Check(true, "slow"); }
            private static void Fails() { T.Check(true, "right"); T.Check(false, "a wrong thing"); }
            private static void Throws() => throw new InvalidOperationException("thrown on purpose");
            private static void Hangs() => Thread.Sleep(Timeout.Infinite);
            private static void Spins() { while (true) { } }
            private static void EndsItsProcess() => Environment.Exit(5);
            private static void DiesOnAThread()
            {
                new Thread(() => throw new InvalidOperationException("nobody catches this one")).Start();
                Thread.Sleep(Timeout.Infinite);
            }
            private static void EndsItsProcessQuietly() => Environment.Exit(0);
            private static void LeavesOut() => T.Skip("not today");
            private static void Defect() => T.KnownDefect(true, "known since long");

            // A failed check in a thread that follows no test.
            private static void Strays()
            {
                using (ExecutionContext.SuppressFlow())
                {
                    var thread = new Thread(() => T.Check(false, "a stray fault"));
                    thread.Start();
                    thread.Join();
                }
            }

            // These two pass only if they run at the same time, and in two processes. Who is there first waits for as long as it takes, by a sign of life of the other: a second
            // process of the runner is there. If all run in one process, or the second has gone home, there is no such sign, and the runner says that this one hangs.
            private static void MeetsOne() => Meet("a", "b");
            private static void MeetsTwo() => Meet("b", "a");
            private static void MeetsNobody() => Meet("c", "d"); // alone in its run: waiting for one who never comes is no sign of life
            private static void Meet(string mine, string other)
            {
                string name = "wol-unit-meet-" + Environment.GetEnvironmentVariable(MeetingPlace) + "-";
                using var here = new EventWaitHandle(false, EventResetMode.ManualReset, name + mine);
                using var there = new EventWaitHandle(false, EventResetMode.ManualReset, name + other);
                here.Set();
                while (!there.WaitOne(100))
                    if (Started(name) >= 2) T.GoesOn(); // the other one's process is on its way, however long it takes to begin
                T.Check(true, "the other one runs beside it");
                T.Equal(1, Interlocked.Increment(ref _inThisProcess), "tests that share this static field at once");
                Thread.Sleep(100);
                Interlocked.Decrement(ref _inThisProcess);
            }

            // One after the other in one process, if there is only one.
            private static void AloneOne() => Alone();
            private static void AloneTwo() => Alone();
            private static void Alone()
            {
                T.Equal(1, Interlocked.Increment(ref _inThisProcess), "tests that share this static field at once");
                Thread.Sleep(50);
                Interlocked.Decrement(ref _inThisProcess);
            }

            // The same, and each says in which process.
            private static void PlaceOne() => SayWhere();
            private static void PlaceTwo() => SayWhere();
            private static void SayWhere() { Alone(); T.Skip("process " + Environment.ProcessId); }

            private static void WaitsWell() => Thread.Sleep(20);
            private static void WaitsForever() => Thread.Sleep(Timeout.Infinite);
        }

        private const string MeetingPlace = "WOL_UNIT_MEETING", Here = "process-";

        internal static readonly List<Found> Faulty = typeof(Examples).GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(m => m.GetParameters().Length == 0 && !m.Name.Contains('<') && m.Name != "Alone" && m.Name != "SayWhere")
            .Select(m => new Found { Name = m.Name, Method = m, Waits = m.Name.StartsWith("Waits") }).OrderBy(f => f.Name, StringComparer.Ordinal).ToList();

        private static (int Code, string[] Lines) Play(int workers, string[] names, List<string>? wrong = null, string word = Word)
        {
            var said = new StringWriter();
            string place = Guid.NewGuid().ToString("N");
            var started = new List<EventWaitHandle>();
            var chosen = names.Select(n => { int i = Faulty.FindIndex(f => f.Name == n); return i >= 0 ? i : throw new ArgumentException(n); });
            var runner = new Runner(Faulty, chosen, pipe =>
            {
                var info = Runner.Again(word, pipe);
                info.Environment[MeetingPlace] = place;
                lock (started) started.Add(new EventWaitHandle(false, EventResetMode.ManualReset, "wol-unit-meet-" + place + "-" + Here + started.Count));
                info.RedirectStandardOutput = word != Word; // what that one says is not for the reader of the real run
                return info;
            }, said);
            int code = -1;
            var run = new Thread(() => code = runner.Run(workers, wrong ?? new List<string>(), null)) { IsBackground = true };
            run.Start();
            int News() { lock (started) return started.Count + said.GetStringBuilder().Length; }
            bool ended = Wait.ForProgram(() => run.Join(200), News);
            lock (started) started.ForEach(one => one.Dispose());
            if (!ended) throw new TimeoutException("nothing new from the runner for five minutes");
            return (code, said.ToString().Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToArray());
        }

        private static string Sum((int Code, string[] Lines) run) => run.Code + ": " + run.Lines.Last();

        [Test]
        private static void AGoodRunIsGreenAndCountsAll()
        {
            var run = Play(2, new[] { "Good", "GoodToo", "GoodButSlow", "LeavesOut", "Defect", "WaitsWell" });
            T.Equal("0: 5 passed, 0 failed, 1 skipped, 4 checks, 1 known defect(s)", Sum(run), "sum");
            // From 0.3 s on the runner writes behind the name how long it took. On a full computer that is any of them.
            bool Passed(string name) => run.Lines.Any(l => l == "PASS " + name || l.StartsWith("PASS " + name + " ("));
            T.Check(Passed("Good") && Passed("GoodButSlow") && run.Lines.Contains("SKIP LeavesOut: not today"), "names: " + string.Join(" | ", run.Lines));
        }

        [Test]
        private static void EveryKindOfFaultIsRedAndTheRestStillRuns()
        {
            foreach (var (name, why) in new[] { ("Fails", "a wrong thing"), ("Throws", "thrown on purpose"), ("Hangs", "hangs: no sign of life"), ("Spins", "hangs: no sign of life"),
                ("EndsItsProcess", "exit code 5"), ("EndsItsProcessQuietly", "exit code 0"), ("WaitsForever", "Examples.WaitsForever()") })
            {
                var run = Play(1, new[] { name, "Good", "GoodToo", "WaitsWell" });
                T.Check(Sum(run).StartsWith("1: 3 passed, 1 failed, 0 skipped"), $"{name}: {Sum(run)}");
                int at = Array.IndexOf(run.Lines, "FAIL " + name);
                T.Check(at >= 0 && run.Lines[at + 1].Contains(why), $"{name} is named with its reason: {string.Join(" | ", run.Lines)}");
            }
        }

        [Test]
        private static void AWorkerThatDiesSaysOfWhat()
        {
            var run = Play(1, new[] { "DiesOnAThread", "Good" });
            T.Check(Sum(run).StartsWith("1: 1 passed, 1 failed, 0 skipped"), Sum(run));
            string all = string.Join(" | ", run.Lines);
            T.Check(all.Contains("its process ended before the test did (exit code -532462766)"), "its exit code: " + all);
            T.Check(all.Contains("InvalidOperationException: nobody catches this one") && all.Contains("its last words: at WolMultiplayer.Tests.RunnerTests.Examples"), "and what it died of, and where: " + all);
        }

        [Test]
        private static void ManyFaultsBesideEachOtherAreAllNamed()
        {
            var bad = new[] { "Fails", "Throws", "Hangs", "EndsItsProcess", "EndsItsProcessQuietly", "WaitsForever" };
            var run = Play(4, bad.Concat(new[] { "Good", "GoodToo", "WaitsWell", "AloneOne" }).ToArray());
            T.Check(Sum(run).StartsWith("1: 4 passed, 6 failed, 0 skipped"), Sum(run));
            T.Equal(string.Join(" ", bad.OrderBy(n => n)), string.Join(" ", run.Lines.Where(l => l.StartsWith("FAIL ")).Select(l => l.Substring(5)).OrderBy(n => n)), "named");
        }

        [Test]
        private static void AFaultOfNoTestIsRed()
        {
            var run = Play(1, new[] { "Good", "Strays" });
            T.Check(Sum(run).StartsWith("1: 2 passed, 1 failed"), Sum(run));
            T.Check(run.Lines.Any(l => l.Contains("a stray fault")), "said: " + string.Join(" | ", run.Lines));
        }

        [Test]
        private static void NothingFoundIsRed()
        {
            T.Check(Sum(Play(4, new string[0])).StartsWith("1: 0 passed"), "no test at all");
            var run = Play(1, new[] { "Good" }, new List<string> { "Some.Method" });
            T.Check(run.Code == 1 && run.Lines.Contains("FAIL Some.Method"), "marked, but nothing that can run");
            T.Check(!Found.CanRun(typeof(object).GetMethod("ToString")!), "not static");
            T.Check(!Found.CanRun(typeof(RunnerTests).GetMethod(nameof(Sum), BindingFlags.Static | BindingFlags.NonPublic)!), "wants a parameter");
            T.Check(Found.CanRun(typeof(RunnerTests).GetMethod(nameof(NothingFoundIsRed), BindingFlags.Static | BindingFlags.NonPublic)!), "a test");
        }

        [Test]
        private static void AWorkerThatDoesNotBeginIsRed()
        {
            var run = Play(2, new[] { "Good" }, null, "--no-such-word"); // it takes the words for a filter and finds nothing
            T.Equal(1, run.Code, "code");
            T.Check(run.Lines.Any(l => l == "FAIL Good"), "the test is named: " + string.Join(" | ", run.Lines));
        }

        [Test]
        private static void TestsRunBesideEachOtherButNeverInOneProcess()
        {
            var both = Play(2, new[] { "MeetsOne", "MeetsTwo" });
            T.Check(Sum(both).StartsWith("0: 2 passed"), "two processes, at once: " + string.Join(" | ", both.Lines));
            T.Check(Sum(Play(1, new[] { "AloneOne", "AloneTwo" })).StartsWith("0: 2 passed"), "one process, one after the other");
            // The only process of its run: nobody is on the way, so waiting is no sign of life. (Beside "WaitsWell", which gets a process of its own, it would wait on.)
            var nobody = Play(1, new[] { "MeetsNobody" });
            T.Check(Sum(nobody).StartsWith("1: 0 passed, 1 failed") && nobody.Lines.Any(l => l.Contains("hangs: no sign of life")), "who waits for nobody hangs: " + string.Join(" | ", nobody.Lines));
        }

        private const int MostProcesses = 16;

        // How many processes the runner of this run has started, whether or not they have come to anything yet. Play keeps the names.
        private static int Started(string name)
        {
            int there = 0;
            for (int i = 0; i < MostProcesses; i++)
                if (OperatingSystem.IsWindows() && EventWaitHandle.TryOpenExisting(name + Here + i, out var one)) { there++; one.Dispose(); }
            return there;
        }

        // The limit begins again with every sign, and without one it ends the wait, however slow the computer is: the signs come from the one who looks.
        [Test]
        private static void OnlySilenceIsTakenForHanging()
        {
            using var end = new ManualResetEvent(false);
            var thread = new Thread(() => end.WaitOne()) { IsBackground = true };
            thread.Start();
            int looks = 0;
            T.Check(Wait.End(thread, 30, () => { if (++looks == 20) end.Set(); return looks; }), "it gave a sign at each look, for longer than the limit");
            using var never = new ManualResetEvent(false);
            var silent = new Thread(() => never.WaitOne()) { IsBackground = true };
            silent.Start();
            T.Check(!Wait.End(silent, 30, () => 7), "no sign at all");
            never.Set();
            T.Check(Wait.End(silent, 10000), "it is through before the handle goes: a thread that comes to it later ends the process");
        }

        // OrdersTests.ASwapAndAPress, 2026-12-31 00:52: a batch of its orders computes for a second, and in a minute it had not got that second.
        [Test]
        private static void WhoGetsNoProcessorDoesNotHang()
        {
            // How much is counted after a minute without a sign, if so much of each second was computed.
            (double Counted, double Without) After(double share, bool wants, int seconds = 60)
            {
                long now = 0;
                var clock = new Silence(() => now, () => now * share, () => wants);
                for (; now < seconds * 1000; now += 20) _ = clock.Ms;
                return (clock.Ms, clock.WithoutProcessorMs);
            }
            var starved = After(0.015, true);
            T.Check(Math.Abs(starved.Counted - 900) < 1 && Math.Abs(starved.Without - 59100) < 1, $"it wants to compute and is not let: {starved}");
            T.Check(Math.Abs(After(1, true).Counted - 60000) < 1, "it computes all the time: a loop without an end");
            T.Check(Math.Abs(After(4, true).Counted - 60000) < 1, "with four threads: no more than the clock says");
            T.Check(Math.Abs(After(0, false).Counted - 60000) < 1, "everybody waits: the clock counts");
            T.Check(Math.Abs(After(0.1, true, 600).Counted - 60000) < 1, "a loop without an end that gets a tenth of a processor comes to the same limit later");

            T.Check(Silence.Wants(System.Diagnostics.ThreadState.Ready, System.Diagnostics.ThreadWaitReason.Unknown), "ready, and not let");
            T.Check(Silence.Wants(System.Diagnostics.ThreadState.Wait, System.Diagnostics.ThreadWaitReason.PageIn), "its memory is on the disk");
            T.Check(!Silence.Wants(System.Diagnostics.ThreadState.Wait, System.Diagnostics.ThreadWaitReason.UserRequest), "a lock, a sleep, an answer that does not come");
        }

        // -- Orders.cs: the search does not hang on how many threads it has --

        // Two free forks and five messages. The order of the plays is another one with several threads, what was played and what is said is not.
        private static string Searched(int threads, int most, Func<int, int, int[], bool> isWrong, int part = 0, int parts = 1)
        {
            var seen = new List<string>();
            string? wrong = Orders.Try(way =>
            {
                int a = way.Any("a", "x", "y", "z"), b = way.Any("b", "x", "y");
                var line = Enumerable.Range(0, a == 1 ? 4 : 5).Select(n => way.Line("m", n, new[] { "", "late", "lost" })).ToArray();
                lock (seen) seen.Add($"{a}{b} {string.Join("", line)}");
                return isWrong(a, b, line) ? "bad" : null;
            }, most, out int played, threads, part, parts);
            if (wrong != null) return $"{played} {wrong}";
            T.Equal(seen.Count, seen.Distinct().Count(), "orders played once each");
            T.Equal(played, seen.Count, "counted");
            return string.Join(",", seen.OrderBy(o => o, StringComparer.Ordinal));
        }

        [Test]
        private static void AnyNumberOfThreadsTriesTheSameOrders()
        {
            string one = Searched(1, 2, (a, b, line) => false);
            T.Equal(one, Searched(4, 2, (a, b, line) => false), "orders");
            // For each b: a = 1 has four messages (1 + 4*2 + 6*4 = 33 ways), else five (1 + 5*2 + 10*4 = 51).
            T.Equal(2 * (33 + 2 * 51), one.Split(',').Length, "all with at most two troubles");
            Func<int, int, int[], bool> bad = (a, b, line) => b == 1 && line[2] == 2 || a == 2 && line[1] == 1 && line[3] == 1;
            string first = Searched(1, 2, bad);
            T.Check(first.Contains("bad"), "found: " + first);
            for (int i = 0; i < 5; i++) T.Equal(first, Searched(4, 2, bad), "the first failure");
        }

        [Test]
        private static void ThePartsOfASearchAreTheWholeSearch()
        {
            bool Never(int a, int b, int[] line) => false;
            var whole = Searched(1, 2, Never).Split(',');
            foreach (int parts in new[] { 2, 3, 7 })
            {
                var each = Enumerable.Range(0, parts).Select(part => Searched(1, 2, Never, part, parts).Split(',')).ToList();
                bool IsQuiet(string order) => order.Substring(order.IndexOf(' ')).Trim('0', ' ').Length == 0;
                T.Equal(string.Join(",", whole), string.Join(",", each.SelectMany(p => p).Distinct().OrderBy(o => o, StringComparer.Ordinal)), $"{parts} parts: all orders");
                T.Equal(whole.Count(o => !IsQuiet(o)), each.Sum(p => p.Count(o => !IsQuiet(o))), $"{parts} parts: each with trouble in one part only");
                T.Check(each.All(p => p.Length > whole.Length / parts / 2), $"{parts} parts: none is empty: " + string.Join(" ", each.Select(p => p.Length)));
                foreach (string wrong in whole) // whatever one order shows, some part finds
                    T.Check(Enumerable.Range(0, parts).Any(part => Searched(1, 2, (a, b, line) => $"{a}{b} {string.Join("", line)}" == wrong, part, parts).Contains("bad")), $"{parts} parts find {wrong}");
            }
        }

        [Test]
        private static void ATestInPartsIsFoundOncePerPart()
        {
            var wrong = new List<string>();
            var all = Found.In<TestAttribute>(new[] { typeof(OrdersTests) }, wrong, m => m.Waits, m => m.Parts);
            var methods = typeof(OrdersTests).GetMethods(BindingFlags.Static | BindingFlags.NonPublic).Where(m => m.GetCustomAttribute<TestAttribute>() != null).ToList();
            T.Equal(methods.Count, all.Select(f => f.Method).Distinct().Count(), "every test");
            foreach (var its in all.GroupBy(f => f.Method))
            {
                int parts = Math.Max(1, its.Key.GetCustomAttribute<TestAttribute>()!.Parts);
                T.Equal(string.Join(" ", Enumerable.Range(0, parts)), string.Join(" ", its.Select(f => f.Part).OrderBy(p => p)), its.Key.Name);
                T.Check(its.All(f => Math.Max(1, f.Parts) == parts), its.Key.Name + " knows of how many");
            }
            T.Equal(all.Count, all.Select(f => f.Name).Distinct().Count(), "names");
        }

        // p5 of 2026-12-29: five tests that started programs at the same time showed no sign of life for a minute, on a full computer.
        [Test]
        private static void WhoStartsProgramsSaysSo()
        {
            string? root = SuiteTests.Root();
            if (root == null) return;
            var says = typeof(RunnerTests).Assembly.GetTypes().Where(t => t.GetCustomAttribute<StartsProgramsAttribute>() != null).Select(t => t.Name).OrderBy(n => n, StringComparer.Ordinal);
            var does = Directory.GetFiles(Path.Combine(root, "WolMultiplayer.Tests", "tests"), "*.cs")
                .Where(f => new[] { "Process" + ".Start(", "Process" + "StartInfo(", "Runner" + ".Again(" }.Any(File.ReadAllText(f).Contains))
                .Select(f => Path.GetFileNameWithoutExtension(f)!).OrderBy(n => n, StringComparer.Ordinal);
            T.Equal(string.Join(" ", does), string.Join(" ", says), "classes with [StartsPrograms]");
            var found = Found.In<TestAttribute>(new[] { typeof(SetupScriptTests) }, new List<string>(), m => m.Waits, m => m.Parts);
            T.Check(found.Count > 0 && found.All(f => f.StartsPrograms), "found as such");
        }

        [Test]
        private static void WhatStartsProgramsRunsInOrder()
        {
            var some = Faulty.Where(f => f.Name.StartsWith("Place")).Select(f => new Found { Name = f.Name, Method = f.Method, StartsPrograms = true }).ToList();
            foreach (var one in some) Faulty[Faulty.FindIndex(f => f.Name == one.Name)] = one;
            // They say where they ran. How many processes there were hung on how soon each of them began.
            var run = Play(4, new[] { "PlaceOne", "PlaceTwo", "MeetsOne", "MeetsTwo" });
            T.Check(Sum(run).StartsWith("0: 2 passed, 0 failed, 2 skipped"), "the others run beside each other: " + Sum(run));
            var where = run.Lines.Where(l => l.StartsWith("SKIP Place")).Select(l => l.Substring(l.IndexOf(':'))).ToList();
            T.Check(where.Count == 2 && where[0] == where[1], "both in one process, so one after the other: " + string.Join(" | ", run.Lines));
        }
    }
}

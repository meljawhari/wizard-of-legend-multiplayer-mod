// scripts/suites/*.txt and the scenarios of WolMultiplayer/AutoTest, compared as text.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    internal static class SuiteTests
    {
        private static readonly Regex Tagged = new Regex(@"^\s*\[Scenario\(""([\w\-]+)""", RegexOptions.Multiline);
        // The older scenarios stand in the switch of AutoTestRunner.cs.
        private static readonly Regex Listed = new Regex(@"^\s*case ""([\w\-]+)"":", RegexOptions.Multiline);

        [Test]
        private static void EveryScenarioIsInASuiteAndEveryLineOfASuiteIsAScenario()
        {
            string? root = Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string tests = Path.Combine(root, "WolMultiplayer", "AutoTest");
            var code = Directory.GetFiles(tests, "*.cs").SelectMany(f => Tagged.Matches(File.ReadAllText(f)))
                .Concat(Listed.Matches(File.ReadAllText(Path.Combine(tests, "AutoTestRunner.cs")))).Select(m => m.Groups[1].Value).ToHashSet();
            T.Check(code.Contains("coop-move-smoke") && code.Contains("playthrough"), "both ways to write a scenario are found");

            var suites = Directory.GetFiles(Path.Combine(root, "scripts", "suites"), "*.txt").SelectMany(File.ReadLines)
                .Select(l => l.Split('#')[0].Split(' ', '\t')[0]).Where(w => w != "" && w != "include").ToHashSet();
            var byHand = File.ReadLines(Path.Combine(root, "coverage", "not-synced.tsv")).Select(l => l.Split('\t'))
                .Where(p => p.Length == 3 && p[0] == "scenario").Select(p => p[1]).ToHashSet();

            Same("", code.Except(suites).Except(byHand), "in no suite and not in coverage/not-synced.tsv");
            Same("", suites.Except(code), "in a suite, but not in the code");
            Same("", byHand.Except(code), "in coverage/not-synced.tsv, but not in the code");
            Same("", byHand.Intersect(suites), "in coverage/not-synced.tsv and in a suite");
        }

        // A line that names no scenario or unit test there is would never show anything.
        [Test]
        private static void WhatShowsAFeatureCanRun()
        {
            string? root = Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var suites = Directory.GetFiles(Path.Combine(root, "scripts", "suites"), "*.txt").SelectMany(File.ReadLines)
                .Select(l => l.Split('#')[0].Split(' ', '\t')[0]).Where(w => w != "").ToHashSet();
            var tests = typeof(SuiteTests).Assembly.GetTypes()
                .SelectMany(t => t.GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Select(m => t.Name + "." + m.Name)).ToHashSet();
            var rows = File.ReadLines(Path.Combine(root, "coverage", "shown-by.tsv")).Where(l => l != "" && l[0] != '#').Select(l => l.Split('\t')).ToList();
            T.Check(rows.Count > 0 && rows.All(p => p.Length == 6), "six columns in every line");
            Same("", rows.Where(p => !new[] { "check", "record", "tag", "test" }.Contains(p[3]) || p.Any(c => c.Trim() == "")).Select(p => p[0] + " " + p[1]), "a proof that tools/Catalog does not know, or an empty column");
            Same("", rows.Where(p => p[3] == "test").Select(p => p[4]).Where(t => !tests.Contains(t)), "no such unit test");
            Same("", rows.Where(p => p[3] != "test").SelectMany(p => p[2].Split(','))
                .Where(s => !suites.Any(x => Regex.IsMatch(x, "^" + Regex.Escape(s).Replace(@"\*", ".*") + "$"))).Distinct(), "in no suite");
        }

        // latency= is -LatencyMs of run-autotest.ps1, which takes neither a fault profile nor TCP with it. run-suite.ps1 stops at such a line, in the middle of a night.
        [Test]
        private static void ALongLineIsNotGivenTogetherWithFaults()
        {
            string? root = Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var lines = Directory.GetFiles(Path.Combine(root, "scripts", "suites"), "*.txt").SelectMany(File.ReadLines).Select(l => l.Split('#')[0]).Where(l => l.Contains("latency=")).ToList();
            T.Check(lines.Exists(l => l.StartsWith("moments-versus ")) && lines.Exists(l => l.StartsWith("both-at-once ")), "the grid and two at one thing");
            Same("", lines.Where(l => !Regex.IsMatch(l, @"\blatency=[1-9]\d*(\s|$)") || Regex.IsMatch(l, @"\b(chaos=|tcp\b)")), "a line that run-suite.ps1 refuses");
        }

        // An empty limit fails its test, and with a distance of 0 the correction that snaps.perMin allows could never be small enough.
        [Test]
        private static void EveryFeelTestHasItsLimits()
        {
            string? root = Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var limits = Regex.Matches(File.ReadAllText(Path.Combine(root, "scripts", "suites", "feel-limits.json")), @"^\s*""([A-Za-z0-9.-]+)""\s*:\s*([^,\s]+)\s*,?\s*$", RegexOptions.Multiline)
                .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
            string[] both = { "inputDelayMs.p95", "frameMs.p95", "frameMs.p99", "hitches.perMin" }, guest = { "hostDelayMs.p95", "snaps.perMin", "snapDist.p95", "offDist.p95" };
            var needed = new[] { "feel-0", "feel-100", "feel-200" }.SelectMany(s => both.Select(b => $"{s}.host.{b}").Concat(both.Concat(guest).Select(g => $"{s}.guest.{g}")))
                .Concat(both.Select(b => "feel-100-fps144.host." + b)).Concat(both.Concat(guest).Select(g => "feel-100-fps60.guest." + g)).Append("input-latency.ageMs.p95");
            Same("", needed.Except(limits.Keys), "a limit that a feel test asks for");
            Same("", limits.Where(l => !Regex.IsMatch(l.Value, @"^\d+(\.\d+)?$")).Select(l => l.Key), "an empty limit");
            Same("", limits.Where(l => l.Key.EndsWith("snapDist.p95") && l.Value == "0").Select(l => l.Key), "no correction may have any length, though some may come");
        }

        // Waits that run out let the test go on, so all of them can. tap-edge had three of 150 s and 420 s in all: it was stopped before it could say
        // that the first one had been in vain (2026-12-28_15-51-46). Each wait written down counts once: one in a loop can still be too long.
        private const float StartSec = 60f; // from the start of the games to the first order

        [Test]
        private static void AScenarioWhoseWaitsAllRunOutStillEndsInItsTime()
        {
            string? root = Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var times = new Dictionary<string, int>(); // the shortest of its lines
            foreach (string line in Directory.GetFiles(Path.Combine(root, "scripts", "suites"), "*.txt").SelectMany(File.ReadLines).Select(l => l.Split('#')[0].Trim()).Where(l => l != ""))
            {
                string name = line.Split(' ', '\t')[0];
                int sec = Regex.Match(line, @"\btimeout=(\d+)") is { Success: true } m ? int.Parse(m.Groups[1].Value) : 240; // as run-suite.ps1
                times[name] = times.TryGetValue(name, out int other) ? Math.Min(other, sec) : sec;
            }
            int looked = 0;
            var tooLong = new List<string>();
            foreach (string file in Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs"))
            {
                string code = File.ReadAllText(file);
                var names = Tagged.Matches(code).Select(m => m.Groups[1].Value).Where(times.ContainsKey).ToList();
                float worst = WorstSec(code);
                if (names.Count == 0 || worst <= StartSec) continue;
                looked++;
                tooLong.AddRange(names.Where(n => worst > times[n]).Select(n => $"{n} ({worst:F0} of {times[n]} s)"));
            }
            T.Check(looked > 20, $"the waits of {looked} files are found");
            Same("", tooLong, "timeout= in scripts/suites too short, or a limit in the scenario too long");
        }

        // tap-edge ended casts on one screen without a word, and every run was red for that alone (2026-12-29_04-50-50 and _11-56-16).
        [Test]
        private static void ATestThatEndsACastSaysSoInTheRecording()
        {
            string? root = Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var ends = new Regex(@"\b(?:Own|me|wizard|Wizard\([^)]*\))!?\.fsm!?\.ChangeState\((?:""Idle""|.*defaultStateName)");
            int looked = 0;
            var silent = new List<string>();
            foreach (string file in Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs"))
            {
                string[] lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    if (!ends.IsMatch(lines[i])) continue;
                    looked++;
                    // shots-apart runs OnEnter and OnExit by hand: the wizard never left its state, and it does so on every screen.
                    if (Path.GetFileName(file) == "ShotsApartProof.cs" && i > 0 && lines[i - 1].Contains("arcana.OnExit();")) continue;
                    if (i == 0 || !lines[i - 1].Contains("SyncRecorder.CastEnded(")) silent.Add($"{Path.GetFileName(file)}:{i + 1}");
                }
            }
            T.Check(looked >= 2, $"{looked} such lines are found");
            Same("", silent, "SyncRecorder.CastEnded has to come right before");
        }

        // Within goes on when its time is up. Until ends the test, so only the longest one counts.
        private static float WorstSec(string code)
        {
            code = Regex.Replace(code, "//.*", "");
            var limits = new Dictionary<string, float>();
            foreach (Match m in Regex.Matches(code, @"\b(\w+) = (\d+(?:\.\d+)?)f?(?=[,;])")) limits[m.Groups[1].Value] = Number(m.Groups[2].Value);
            float Sec(Match m) => char.IsDigit(m.Groups[1].Value[0]) ? Number(m.Groups[1].Value.TrimEnd('f')) : limits.TryGetValue(m.Groups[1].Value, out float sec) ? sec : 0f;
            const string limit = @"([A-Za-z_]\w*|\d+(?:\.\d+)?f?)\b";
            return StartSec + Regex.Matches(code, @"\b(?:Within|Wait)\(" + limit).Sum(Sec)
                + Regex.Matches(code, @"\bUntil\(""[^""]*"", *" + limit).Select(Sec).DefaultIfEmpty(0f).Max();
        }

        private static float Number(string text) => float.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

        [Test]
        private static void TheWaitsOfAScenarioAreAddedUp()
        {
            const string code = "const float LimitSec = 150f, SettleSec = 1f;\nyield return Until(\"bell\", 60f, () => A());\nyield return Until(\"b\", 20f, () => A());\n"
                + "yield return Within(LimitSec, () => B());\nyield return Within(LimitSec, () => C()); // Within(LimitSec, x)\nyield return Wait(SettleSec);\nyield return Within(10f, () => D());";
            T.Equal(StartSec + 60f + 150f + 150f + 1f + 10f, WorstSec(code), "each Within and Wait, and the longest Until");
        }

        // An order is always number|what|words...|end, at least four parts. tap-edge asked for two, never began its second and third part, and waited.
        [Test]
        private static void NoScenarioCountsOnAnOrderShorterThanAnyIs()
        {
            string? root = Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var never = new Regex(@"\border\.Length\s*(==\s*[0-3]\b|!=\s*[0-3]\b|<\s*[0-4]\b|<=\s*[0-3]\b|>\s*[0-2]\b|>=\s*[0-3]\b)");
            T.Check(never.IsMatch("if (isNew && order.Length == 2)") && never.IsMatch("order.Length > 2 ? a : b") && !never.IsMatch("order.Length > 5"), "it is noticed");
            Same("", Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs").Where(f => File.ReadAllText(f).Contains(": SweepSession") && never.IsMatch(File.ReadAllText(f)))
                .Select(f => Path.GetFileName(f)), "asks for the length of an order, which is always the same there: ask for the word, order[2]");
        }

        // layout is for one player and its line said nothing, so it ran with two: the second game joined a test that did not know of it, and waited for a
        // signal that it had missed. What a scenario of the common kinds says of its players has to be what the line starts.
        [Test]
        private static void ALineStartsAsManyGamesAsItsScenarioIsFor()
        {
            string? root = Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var players = new Dictionary<string, int>();
            foreach (string file in Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs"))
                foreach (var one in PlayersIn(File.ReadAllText(file))) players[one.Key] = one.Value;
            T.Check(players.Count > 40 && players["layout"] == 1 && players["layout-versus-4"] == 4 && players["view-3p"] == 3, $"{players.Count} scenarios say how many they are for");
            var wrong = new List<string>();
            foreach (string line in Directory.GetFiles(Path.Combine(root, "scripts", "suites"), "*.txt").SelectMany(File.ReadLines).Select(l => l.Split('#')[0].Trim()).Where(l => l != ""))
            {
                var words = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                int games = words.Skip(1).Where(w => Regex.IsMatch(w, "^[1-4]$")).Select(int.Parse).DefaultIfEmpty(2).First(); // as run-suite.ps1
                if (players.TryGetValue(words[0], out int wanted) && wanted != games) wrong.Add($"{words[0]} is for {wanted}, its line starts {games}");
            }
            Same("", wrong, "the number after the name in scripts/suites");
        }

        // The scenarios whose class hands on its number of guests, base(host, guests), or of players, base(host, "name", players: 3).
        private static Dictionary<string, int> PlayersIn(string code)
        {
            code = Regex.Replace(code.Replace("\r\n", "\n"), @"(?m)^\s*//.*$", "");
            var found = new Dictionary<string, int>();
            var consts = new Dictionary<string, int>();
            foreach (Match m in Regex.Matches(code, @"\b(\w+) = (\d{1,9})(?=[,;])")) consts[m.Groups[1].Value] = int.Parse(m.Groups[2].Value);
            int? Value(string text) => int.TryParse(text, out int n) ? n : consts.TryGetValue(text, out n) ? n : (int?)null;
            foreach (Match type in Regex.Matches(code, @"((?:^ *\[Scenario\([^\n]*\)\]\n)+)^ *internal sealed class (\w+)", RegexOptions.Multiline))
            {
                var made = Regex.Match(code, @"public " + type.Groups[2].Value + @"\(IScenarioHost \w+(?:, int (\w+))?\)\s*: base\(\w+, (?:""[^""]*"", players: (\d)|([\w %-]+?))[,)]");
                if (!made.Success) continue;
                foreach (Match tag in Regex.Matches(type.Groups[1].Value, @"\[Scenario\(""([\w\-]+)""(?:, (-?\w+))?\)"))
                {
                    int? guests = made.Groups[2].Success ? int.Parse(made.Groups[2].Value) - 1 : null;
                    string[] said = made.Groups[3].Value.Split(' ');
                    if (guests == null)
                    {
                        int? first = said[0] == made.Groups[1].Value ? Value(tag.Groups[2].Value) : Value(said[0]);
                        guests = said.Length == 1 ? first : Value(said[2]) is int by ? said[1] == "%" ? first % by : first - by : null;
                    }
                    if (guests is int number) found[tag.Groups[1].Value] = number + 1;
                }
            }
            return found;
        }

        [Test]
        private static void WhatAScenarioSaysOfItsPlayersIsRead()
        {
            string Of(string tag, string made) => string.Join(" ", PlayersIn($"    [Scenario({tag})]\n    internal sealed class A : B\n    {{\n        const int Wizards = 2, Versus = 100;\n        public A(IScenarioHost host{made} {{ }}\n")
                .Select(one => one.Key + one.Value));
            T.Equal("a1", Of("\"a\", 0", ", int guests) : base(host, guests)"), "nobody else");
            T.Equal("a4", Of("\"a\", 1003", ", int arg) : base(host, arg % 1000) => _versus = arg >= 1000;"), "the rest is something else");
            T.Equal("a3", Of("\"a\", 102", ", int arg) : base(host, arg % Versus, versus: arg >= Versus)"), "by a name");
            T.Equal("a2", Of("\"a\", 2", ", int menuIndex) : base(host, 1, menuIndex == 2)"), "always one guest");
            T.Equal("a2", Of("\"a\", 1", ", int versus) : base(host, Wizards - 1, versus == 1)"), "less one");
            T.Equal("a3", Of("\"a\"", ") : base(host, \"journey\", players: 3, totalLimitSec: 600f)"), "players");
            T.Equal("", Of("\"a\"", ", int which) : base(host, \"after-win\", PlayersIn((Case)which), totalLimitSec: 540f)"), "not to be read here");
        }

        // What a run shows depends on the shape of its window, so a round has all three on purpose and not by luck.
        [Test]
        private static void TheLongLinesCoverEveryShapeOfWindow()
        {
            string? root = Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string[] shapes = { "16:9", "21:9", "4:3" };
            string[] Lines(string file) => File.ReadAllLines(Path.Combine(root, "scripts", "suites", file)).Select(l => l.Split('#')[0].Trim()).ToArray();
            string? Shape(string line) => Regex.Match(line, @"\bwindow=(\S+)") is { Success: true } m ? m.Groups[1].Value : null;

            foreach (string group in new[] { "playthrough", "versus-match", "rooms-", "menus-" })
            {
                var lines = Lines("sweep.txt").Where(l => l.StartsWith(group)).ToList();
                Same("", lines.Where(l => Shape(l) == null), group + ": no window named");
                Same("", shapes.Except(lines.Select(l => Shape(l)!)), group + ": a shape that no line has");
            }
            Same("", shapes.Except(Lines("default.txt").Select(l => Shape(l) ?? "")), "default.txt: a shape that no line has");
        }

        private static void Same(string expected, IEnumerable<string> names, string what) =>
            T.Equal(expected, string.Join(", ", names.OrderBy(n => n, StringComparer.Ordinal)), what);

        internal static string? Root()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "coverage", "not-synced.tsv"))) return dir.FullName;
            return null;
        }
    }
}

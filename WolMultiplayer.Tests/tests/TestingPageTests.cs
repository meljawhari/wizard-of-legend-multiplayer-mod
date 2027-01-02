// docs/TESTING.md and the page in the shop say how much is tested, to people who cannot look it up. Every "over N" there is counted here, from the tests, suites and lists themselves.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class TestingPageTests
    {
        private const string Page = "docs/TESTING.md", Shop = "thunderstore/README.md";

        /// <summary>A line of a suite: what it plays, with how many games, and the words after that.</summary>
        private sealed class Line
        {
            internal string Name = "";
            internal string[] Words = new string[0];
            internal int Games => Words.Where(w => Regex.IsMatch(w, "^[1-4]$")).Select(int.Parse).DefaultIfEmpty(2).First();
            internal bool Compared => Games > 1 && !Words.Any(w => w.StartsWith("nocompare="));
            internal bool BadLine => Words.Any(w => w.StartsWith("chaos=") || w.StartsWith("latency="));
            // Those that need the computer alone or have a rate of their own, and the long ones, are played at one rate.
            internal bool BothRates => !Words.Any(w => w == "exclusive" || w.StartsWith("fps=")) && !Regex.IsMatch(Name, "^(feel|playthrough|soak)");
        }

        // Not scaling and growth: they measure, and their result is a number for a person. Nor catalog-dump, which writes a list.
        private static List<Line> Lines(string root) => Directory.GetFiles(Path.Combine(root, "scripts/suites"), "*.txt")
            .Where(f => Path.GetFileName(f) != "scaling.txt" && Path.GetFileName(f) != "growth.txt")
            .SelectMany(f => File.ReadAllLines(f)).Select(l => l.Split('#')[0].Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            .Where(w => w.Length > 0 && w[0] != "include" && w[0] != "catalog-dump").Select(w => new Line { Name = w[0], Words = w.Skip(1).ToArray() }).ToList();

        private static int Rows(string root, string file) => File.ReadAllLines(Path.Combine(root, file)).Count(l => l.Trim() != "" && l[0] != '#');

        /// <summary>What follows "over N" on the pages, and how many there are.</summary>
        private static Dictionary<string, int> Counted(string root)
        {
            var lines = Lines(root);
            int names(Func<Line, bool> which) => lines.Where(which).Select(l => l.Name).Distinct().Count();
            return new Dictionary<string, int>
            {
                ["checks without the game"] = typeof(Program).Assembly.GetTypes().SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
                    .Count(m => m.GetCustomAttribute<TestAttribute>() != null),
                ["checks of the program that compares"] = Directory.GetFiles(Path.Combine(root, "tools/SyncCompare/tests"), "*.cs").Sum(f => Regex.Matches(File.ReadAllText(f), @"^\s*\[Test[\](]", RegexOptions.Multiline).Count),
                ["tests in which copies of the real game play"] = names(l => true),
                ["runs in a full round"] = names(l => true) + names(l => l.BothRates),
                ["of these tests a program compares"] = names(l => l.Compared),
                ["tests play with two copies"] = names(l => l.Games == 2),
                ["with three"] = names(l => l.Games == 3),
                ["with four"] = names(l => l.Games == 4),
                ["tests are about versus"] = names(l => l.Name.Contains("versus")),
                ["tests play over a slow or bad line"] = names(l => l.BadLine),
                ["moments in co-op"] = MomentTable.Build(false).Count,
                ["in versus"] = MomentTable.Build(true).Count,
                ["arcana"] = MomentTable.Arcana.Count(),
                ["relics"] = Rows(root, "coverage/relics.txt"),
                ["pairs of a relic and a kind of arcana"] = Rows(root, "coverage/relic-kinds.tsv"),
                ["lists"] = Directory.GetFiles(Path.Combine(root, "coverage")).Count(f => !f.EndsWith(".md")),
            };
        }

        /// <summary>Each "over N" of a page that is too high, or that nobody counts.</summary>
        private static IEnumerable<string> TooMuch(string page, Dictionary<string, int> counted)
        {
            page = Regex.Replace(page, @"\s+", " ");
            foreach (Match said in Regex.Matches(page, @"\b[Oo]ver (\d[\d,]*) (?=(.{0,60}))"))
            {
                int number = int.Parse(said.Groups[1].Value.Replace(",", ""), CultureInfo.InvariantCulture);
                string? what = counted.Keys.FirstOrDefault(k => said.Groups[2].Value.StartsWith(k, StringComparison.Ordinal));
                if (what == null) yield return "nobody counts: " + said.Value + said.Groups[2].Value;
                else if (counted[what] <= number) yield return $"over {number} {what}: there are {counted[what]}";
            }
        }

        [Test]
        private static void NoNumberIsHigherThanWhatThereIs()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var counted = Counted(root);
            string numbers = string.Join(", ", counted.Select(c => c.Value + " " + c.Key));
            foreach (string file in new[] { Page, Shop })
            {
                string page = File.ReadAllText(Path.Combine(root, file));
                T.Equal("", string.Join("; ", TooMuch(page, counted)), file + " (" + numbers + ")");
                T.Check(Regex.IsMatch(page, @"\bover \d"), file + " says how much");
                T.Equal("", string.Join(", ", Regex.Matches(page, @"100 ?%|fully tested|all (?:tests )?pass", RegexOptions.IgnoreCase).Select(m => m.Value)), "what nobody can promise in " + file);
            }
            string text = Regex.Replace(File.ReadAllText(Path.Combine(root, Page)), @"\s+", " ");
            T.Equal("", string.Join(", ", counted.Keys.Where(k => !Regex.IsMatch(text, @"\b[Oo]ver \d[\d,]* " + Regex.Escape(k)))), "counted, but not on the page");
        }

        // The small table of the page, row by row: does this come in between a cast of this kind?
        [Test]
        private static void TheExampleOfTheMomentsIsAsInTheTable()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var things = new[] { MomentThing.Blow, MomentThing.Freeze, MomentThing.Death, MomentThing.Fall, MomentThing.Grab };
            var cells = MomentTable.Build(false);
            string page = File.ReadAllText(Path.Combine(root, Page)).Replace("\r", "");
            T.Check(page.Contains("| The cast | a blow | ice | death | a fall into a pit | a grab |\n"), "its columns");
            foreach (string kind in new[] { "shot", "dash", "leap", "helper" })
            {
                string row = $"| a {kind} | " + string.Join(" | ", things.Select(t => cells.Any(c => c.Group == kind && c.Thing == t) ? "played" : "-")) + " |\n";
                T.Check(page.Contains(row), row);
            }
        }

        [Test]
        private static void ANumberThatIsTooHighIsFound()
        {
            var counted = new Dictionary<string, int> { ["tests"] = 1250, ["relics"] = 300 };
            T.Equal("", string.Join("; ", TooMuch("It has over 1,200 tests, over\n299 relics.", counted)), "right, also over the end of a line");
            T.Equal("over 1250 tests: there are 1250; over 400 relics: there are 300; nobody counts: over 5 friends", string.Join("; ", TooMuch("Over 1,250 tests, over 400 relics, over 5 friends", counted)), "wrong");
        }
    }
}

// A thing on the screen has many sides, and a comparison that asks for some of them passes a fault in the others. So coverage/aspects.tsv has an answer
// for every side of every kind of record, and a new kind without one fails here.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    internal static class AspectsTests
    {
        private const string List = "coverage/aspects.tsv", NothingShown = "nothing shown";

        private static List<string> Faults(IEnumerable<string> lines, ICollection<string> kinds, string comparison)
        {
            var faults = new List<string>();
            var rows = lines.Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')).ToList();
            var reasons = rows.Where(r => r[0][0] == '@').ToDictionary(r => r[0], r => r.Length > 1 ? r[1] : "");
            foreach (var reason in reasons.Where(r => r.Value.Length < 20)) faults.Add($"{reason.Key} says nothing");
            var table = rows.Where(r => r[0][0] != '@').ToList();
            var head = table[0];
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in table.Skip(1))
            {
                string kind = row[0].Split(' ')[0];
                if (!kinds.Contains(kind)) faults.Add($"{kind}: the recorder has no such kind");
                if (!seen.Add(row[0])) faults.Add($"{row[0]}: twice");
                if (row.Length > 1 && row[1] == NothingShown)
                {
                    if (row.Length != 3 || row[2].Length < 15) faults.Add($"{row[0]}: why does it show nothing?");
                    continue;
                }
                for (int i = 1; i < Math.Max(head.Length, row.Length); i++)
                {
                    string cell = i < row.Length ? row[i] : "", side = i < head.Length ? head[i] : "too many";
                    var words = cell.Split(new[] { ' ' }, 2);
                    bool good = words.Length == 2 && (words[0] == "rule" || words[0] == "told" ? Regex.IsMatch(comparison, @"[\w>\]] " + Regex.Escape(words[1]) + @"\(")
                        : words[0] == "no" ? reasons.ContainsKey(words[1]) : words[0] == "gap" && words[1].Length >= 10);
                    if (!good) faults.Add($"{row[0]}, {side}: '{cell}'");
                }
            }
            foreach (string kind in kinds.Where(k => !seen.Contains(k))) faults.Add($"{kind}: not in the table");
            return faults;
        }

        [Test]
        private static void EverySideOfEveryRecordHasItsAnswer()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var kinds = new HashSet<string>(StringComparer.Ordinal);
            // What the mod writes and what the comparison reads.
            foreach (string file in Directory.GetFiles(Path.Combine(root, "WolMultiplayer/Diagnostics"), "*.cs"))
                foreach (Match m in Regex.Matches(File.ReadAllText(file), "Emit\\(\"([a-z]+)\"")) kinds.Add(m.Groups[1].Value);
            T.Check(kinds.Count > 35, $"{kinds.Count} kinds in the recorder");
            foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(root, "tools/SyncCompare/Recording.cs")), "\\[\"([a-z]+)\"\\] = \\([0-9]")) kinds.Add(m.Groups[1].Value);
            string comparison = string.Join("\n", Directory.GetFiles(Path.Combine(root, "tools/SyncCompare"), "*.cs").Select(File.ReadAllText).ToArray());
            T.Equal("", string.Join("\n", Faults(File.ReadAllLines(Path.Combine(root, List)), kinds, comparison).ToArray()), $"{List}: answer every side of the thing, see its top");
        }

        // List.Sort may turn round what has one moment. The made-up sessions of the comparison's tests use ByTime (Session.cs), which does not.
        [Test]
        private static void NoTestOfTheComparisonSortsByChance()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var files = Directory.GetFiles(Path.Combine(root, "tools/SyncCompare/tests"), "*.cs");
            T.Check(files.Length > 10, $"{files.Length} files");
            T.Equal("", string.Join(", ", files.Where(f => Regex.IsMatch(File.ReadAllText(f), "\\.Sort\\(\\(")).Select(Path.GetFileName).ToArray()), "use ByTime() for records");
        }

        [Test]
        private static void AMissingAnswerIsFound()
        {
            const string Code = "private void Places(string kind)";
            string[] good = { "# note", "@same\tthe same on every screen, always", "kind\twhether\twhere", "cos\trule Places\tno @same", "clk\tnothing shown\tthe clock of the recording" };
            int With(int line, string text) => Faults(good.Select((l, i) => i == line ? text : l), new[] { "cos", "clk" }, Code).Count;
            T.Equal(0, With(0, "#"), "a whole table");
            T.Equal(1, With(3, "cos\trule Places\t"), "an empty cell");
            T.Equal(1, With(3, "cos\trule Places"), "a cell less");
            T.Equal(1, With(3, "cos\trule Placed\tno @same"), "a rule that is not there");
            T.Equal(1, With(3, "cos\trule Places\tno @other"), "a reason that is not there");
            T.Equal(1, With(3, "cos\trule Places\tgap ?"), "a gap that says nothing");
            T.Equal(1, With(4, "# none"), "a kind without a line");
            T.Equal(1, With(4, "clk\tnothing shown\t"), "no reason why it shows nothing");
            T.Equal(2, With(4, "new\tnothing shown\tthe clock of the recording"), "a kind that nobody records, and one without a line");
        }
    }
}

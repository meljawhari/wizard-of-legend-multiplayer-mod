using System.IO;
using System.Linq;

namespace WolMultiplayer.Tests
{
    // coverage/README.md says which lists there are and what each of them guards.
    internal static class CoverageReadmeTests
    {
        [Test]
        private static void EveryListIsOnThePageOfTheLists()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string folder = Path.Combine(root, "coverage"), page = File.ReadAllText(Path.Combine(folder, "README.md"));
            var missing = Directory.GetFiles(folder).Select(Path.GetFileName).Where(name => name != "README.md" && !page.Contains($"| `{name}`"));
            T.Equal("", string.Join(" ", missing), "in coverage/, but without a row in coverage/README.md");
        }

        // A row that names a step of a scenario that is gone would say "tested" for nothing.
        [Test]
        private static void EveryCrossingNamesAStepOrWhatIsOpen()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var code = Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs").Select(File.ReadAllText).ToList();
            var bad = File.ReadAllLines(Path.Combine(root, "coverage", "crossings.tsv")).Where(l => l != "" && l[0] != '#').Select(l => l.Split('\t'))
                .Where(p => p.Length != 2 || !IsAnswer(p[1], code, root));
            T.Equal("", string.Join("; ", bad.Select(p => p[0])), "rows without a step or test that is there, a reason, or what is open");
        }

        private static bool IsAnswer(string answer, System.Collections.Generic.List<string> scenarios, string root)
        {
            if (answer.StartsWith("open: ")) return true;
            // A reason may name the test that shows it: that one has to be there too.
            var named = System.Text.RegularExpressions.Regex.Matches(answer, @"(\w+Tests)(?:\.(\w+))?").Cast<System.Text.RegularExpressions.Match>().ToList();
            foreach (var test in named)
            {
                string file = Path.Combine(root, "WolMultiplayer.Tests", "tests", test.Groups[1].Value + ".cs");
                if (!File.Exists(file) || test.Groups[2].Success && !File.ReadAllText(file).Contains($" {test.Groups[2].Value}()")) return false;
            }
            if (answer.StartsWith("none: ")) return answer.Length >= 30;
            if (named.Count == 1 && named[0].Value == answer) return named[0].Groups[2].Success;
            int slash = answer.IndexOf('/');
            return slash > 0 && scenarios.Any(text => text.Contains($"[Scenario(\"{answer.Substring(0, slash)}\""));
        }

        // A pair that is left out without a reason would be a gap that looks like a decision.
        [Test]
        private static void EveryPairThatIsLeftOutSaysWhy()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var rows = File.ReadAllLines(Path.Combine(root, "coverage", "left-out.tsv")).Where(l => l != "" && l[0] != '#').ToList();
            var bad = rows.Select(l => l.Split('\t')).Where(p => p.Length != 3 || p[1].Length != 1 || "abcde".IndexOf(p[1][0]) < 0 || p[2].Length < 10);
            T.Equal("", string.Join("; ", bad.Select(p => p[0])), "rows without what, a letter a to e, and why");
            T.Check(rows.Count > 0, "there are rows");
        }
    }
}

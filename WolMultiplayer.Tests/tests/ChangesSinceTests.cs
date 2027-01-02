// docs/CHANGES-SINCE-1.1.0.md, which the page of the mod links as its full changelog. A script of the release makes it from private lists; here is what can be seen without them:
// it is not a release behind, its numbers fit what it lists, its links lead somewhere, and it says nothing private.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    internal static class ChangesSinceTests
    {
        private const string Page = "docs/CHANGES-SINCE-1.1.0.md";

        /// <summary>"" if the page was made for the newest version of the changelog. The one before it will do, as a release gets its number shortly before the page is made.</summary>
        private static string Age(string page, string changelog)
        {
            var versions = Regex.Matches(changelog, @"^## \[(\d+\.\d+\.\d+)\]", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToList();
            string made = Regex.Match(page, @"after version (\d+\.\d+\.\d+)\.").Groups[1].Value;
            return versions.Take(2).Contains(made) && made != "1.1.0" ? "" : $"made for \"{made}\", the changelog begins with {string.Join(", ", versions.Take(2))}";
        }

        private static int Number(string page, string pattern)
        {
            var m = Regex.Match(page, pattern);
            return m.Success ? int.Parse(m.Groups[1].Value.Replace(",", "")) : -1;
        }

        private static int Bullets(string text) => Regex.Matches(text, "^- ", RegexOptions.Multiline).Count;

        /// <summary>Numbers of the page that do not fit each other.</summary>
        private static IEnumerable<string> Miscounted(string page)
        {
            string repaired = Regex.Match(page, @"\n## Faults of 1\.1\.0 that are repaired\n(.*?)\n## ", RegexOptions.Singleline).Groups[1].Value;
            int sum = 0;
            foreach (Match m in Regex.Matches(repaired, @"^### ([^\n]+) \((\d+)\)\n(.*?)(?=^### |\z)", RegexOptions.Multiline | RegexOptions.Singleline))
            {
                int said = int.Parse(m.Groups[2].Value), listed = Bullets(m.Groups[3].Value);
                sum += said;
                if (m.Groups[1].Value == "Protection" ? listed != 0 : listed != said) yield return $"{m.Groups[1].Value}: says {said}, lists {listed}";
            }
            int found = Number(page, @"\*\*([\d,]+) faults\*\*"), done = Number(page, @"\*\*([\d,]+) are repaired\*\*"), left = Number(page, @"and ([\d,]+) are left on purpose");
            if (sum != done) yield return $"the areas add up to {sum}, not to {done}";
            if (found != done + left) yield return $"{found} found, {done} repaired, {left} left";
            string kept = Regex.Match(page, @"\n## Left on purpose\n(.*?)\n## ", RegexOptions.Singleline).Groups[1].Value;
            int more = Math.Max(0, Number(kept, @"(?m)^- (\d+) more (?:is|are) about protection"));
            if (Bullets(kept) - (more > 0 ? 1 : 0) + more != left) yield return $"{left} are left, but {Bullets(kept)} lines and {more} more";
        }

        /// <summary>Rows of the table of numbers that do not say how they were found, or what is better or worse.</summary>
        private static IEnumerable<string> Unfounded(string page)
        {
            var rows = Regex.Match(page, @"\n## Key numbers\n(.*?)\n## ", RegexOptions.Singleline).Groups[1].Value.Split('\n').Where(l => l.StartsWith("| ")).Skip(1).ToList();
            if (rows.Count == 0) yield return "no table";
            if (rows.Count > 0 && !rows.Any(r => r.Contains("**worse**"))) yield return "nothing is said to be worse";
            foreach (string row in rows)
            {
                string[] cells = row.Split('|').Select(c => c.Trim()).ToArray();
                if (cells.Length != 7 || cells.Skip(1).Take(5).Any(c => c == "") || !Regex.IsMatch(cells[5], "^(Measured|Read in the code|Calculated)")) yield return row;
            }
        }

        private static string Private(string page) => string.Join("; ", Regex.Matches(page,
            @"\b[A-Za-z]:[\\/]|WoL-work|handoff|autotest-runs|[\w.+-]+@[\w-]+\.\w+|\bcombined-\d+|\bO\d{2,}\b|\b20\d\d-\d\d-\d\d|\b\w+\.(?:cs|py|ps1|tsv)\b|(?i:unlocks? .{0,30}\bclaim|\bclaims?\b|attacker|cheat|exploit|forged|flood)").Select(m => m.Value));

        private static IEnumerable<string> Dead(string page, Func<string, bool> isThere)
        {
            foreach (string link in Regex.Matches(page, @"\]\(([^)\s]+)\)").Select(m => m.Groups[1].Value))
                if (!link.StartsWith("https://") && link != "../../../releases" && !(link.StartsWith("../") && isThere(link.Substring(3).Split('#')[0]))) yield return link;
        }

        [Test]
        private static void ThePageIsNewCountsRightAndSaysNothingPrivate()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string read(string file) => File.ReadAllText(Path.Combine(root, file)).Replace("\r", "");
            string page = read(Page);
            T.Equal("", Age(page, read("CHANGELOG.md")), "its version");
            T.Equal("", string.Join("; ", Miscounted(page)), "its numbers");
            T.Equal("", string.Join("; ", Unfounded(page)), "rows of its table without a source");
            T.Equal("", Private(page), "what does not belong on it");
            T.Equal("", string.Join("; ", Dead(page, f => File.Exists(Path.Combine(root, f)))), "links that lead nowhere");
            T.Check(read("README.md").Contains("\n## Known limitations\n"), "the heading that it links is in README.md");
        }

        [Test]
        private static void WhatIsWrongIsFound()
        {
            const string log = "## [Unreleased]\n## [1.9.2] - x\n## [1.9.0] - x\n## [1.1.0] - x\n";
            T.Equal("", Age("after version 1.9.2.", log), "the newest");
            T.Equal("", Age("after version 1.9.0.", log), "the one before");
            T.Check(Age("after version 1.9.0.", "## [1.9.3] - x\n" + log) != "", "two releases old");
            T.Check(Age("after version 1.1.0.", "## [1.9.0] - x\n## [1.1.0] - x\n") != "" && Age("", log) != "", "the original's, or none");

            const string good = "\n## Key numbers\n\n| What | 1.1.0 | Now | Result | How |\n|---|---|---|---|---|\n| A | 1 | 2 | **worse** | Measured |\n\n## Faults of 1.1.0 that are repaired\n\nWe found **6 faults**. **4 are repaired** and 2 are left on purpose.\n\n"
                + "### Hits (2)\n\n- a\n- b\n\n### Protection (2)\n\ntext\n\n## Left on purpose\n\n- c\n- 1 more is about protection.\n\n## What is still open\n";
            string miscounted(string from, string to) => string.Join("; ", Miscounted(good.Replace(from, to)));
            T.Equal("", miscounted("x", "x"), "right");
            T.Equal("Hits: says 2, lists 1", miscounted("- a\n", ""), "a line is gone");
            T.Equal("the areas add up to 4, not to 5; 6 found, 5 repaired, 2 left", miscounted("**4 are", "**5 are"), "another total");
            T.Equal("2 are left, but 1 lines and 1 more", miscounted("- c\n", ""), "one that is left is gone");
            T.Equal("Protection: says 2, lists 1", miscounted("text\n", "- how it is done\n"), "protection is never listed");
            T.Equal("", string.Join("; ", Unfounded(good)), "a row with its source");
            T.Equal("| A | 1 | 2 | **worse** |  |", string.Join("; ", Unfounded(good.Replace("Measured", ""))), "a row without one");
            T.Equal("nothing is said to be worse", string.Join("; ", Unfounded(good.Replace("**worse**", "better"))), "only what is better");
            T.Equal("no table", string.Join("; ", Unfounded("")), "none at all");
            T.Equal("D:\\; a@b.de; combined-12; O123; Pump.cs", Private("D:\\x, a@b.de, combined-12, O123, Pump.cs, 1.9.0, BepInEx"), "what is private");
            T.Equal("b.md; ../c.md; ../../releases", string.Join("; ", Dead("[x](../a.md#d) [x](b.md) [x](../c.md) [x](../../../releases) [x](../../releases) [x](https://x.y)", f => f == "a.md")), "dead links");
        }
    }
}

// What finds "the same thing" by nearness goes wrong where the place moves with something that stands elsewhere on the other screen (the
// tendril that follows its wizard). So every such line of the mod has an answer in coverage/by-place.tsv, and a new one fails here.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    internal static class ByPlaceTests
    {
        private const string List = "coverage/by-place.tsv";

        // Picking the nearest of several, or taking one because it is near enough.
        private static readonly Regex ByPlace = new Regex(@"Closest\.(IndexOf|LastOf|Between|Reach)\(|(<|<=|>|>=) *(least\w*|nearest\w*|bestDist|within)\b"
            + @"|(<|<=|>|>=|,) *([Ss]ame[Pp]lace\w*)\b|(<|<=|>|>=) *(Reach|Near|SameSpot)\b|OrderBy\([^;]*Distance");

        private static int Count(IEnumerable<string> lines) => ReleaseContentTests.InRelease(lines)
            .Count(l => !l.Value.Contains("FieldRef<") && ByPlace.IsMatch(Regex.Replace(l.Value, "//.*", "")));

        [Test]
        private static void EveryMatchByPlaceHasItsAnswer()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string mod = Path.Combine(root, "WolMultiplayer");
            var found = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (string file in Directory.GetFiles(mod, "*.cs", SearchOption.AllDirectories))
            {
                string name = file.Substring(mod.Length + 1).Replace('\\', '/');
                if (Regex.IsMatch(name, "^(AutoTest|Diagnostics|obj|bin|lib)/")) continue;
                int count = Count(File.ReadAllLines(file));
                if (count > 0) found[name] = count;
            }
            var listed = File.ReadAllLines(Path.Combine(root, List)).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')).ToList();
            foreach (var row in listed) T.Check(row.Length == 4 && row[3].Length > 20, $"{List}: {row[0]} has no answer");
            T.Equal(string.Join("\n", found.Select(f => f.Key + " " + f.Value).ToArray()),
                string.Join("\n", listed.Select(r => r[0] + " " + r[1]).OrderBy(r => r, StringComparer.Ordinal).ToArray()),
                $"files and lines that match by place (left) and {List} (right): answer the three questions at the top of the list");
        }

        [Test]
        private static void ANewMatchByPlaceIsFound()
        {
            T.Equal(4, Count(new[]
            {
                "if (distance >= nearest) continue;", "if (Vector2.Distance(a, b) < SamePlace) return;",
                "int found = Closest.IndexOf(list, x => true, x => Away(x), Reach);", "var one = all.OrderBy(w => Vector2.Distance(w.at, at)).First();",
            }), "each way of writing it");
            T.Equal(0, Count(new[] { "// the nearest: distance >= nearest", "#if DEBUG", "if (distance >= nearest) continue;", "#endif", "if (count < most) return;" }), "none");
        }
    }
}

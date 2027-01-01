// Whoever takes the place of a player who left for good finds the lists of the mod as that one left them. The wins of a versus match were the newcomer's that
// way (O382). So every list with a place for each player says in coverage/by-player.tsv who empties it, and a new one fails here.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    internal static class ByPlayerTests
    {
        private const string List = "coverage/by-player.tsv";
        private static readonly string[] Ways = { "number", "wizard", "moment", "news", "hook", "nobody's" };

        // A static list made with one place for each player: at once, by a method that makes it anew, or inside of a class that is told how many places there are
        // (RandomBuildSync._awaits became OwedBuilds and was not found any more). A List<T> is only told how many may come.
        private static readonly Regex Made = new Regex(@"\bstatic\b.*(MaxSlots\b.*\]|= (New|Build)\w+\(\)|\{ new (?<kind>\w+)\([^)]*\), new \k<kind>\(|= new (?!List<)\w+(<\w+>)?\((NetManager\.)?MaxSlots\))");
        private static readonly Regex Method = new Regex(@"\)\s*=>|^\s*(private|internal) static \w+[\[\]]* New");
        private static readonly Regex Name = new Regex(@"(\w+)\s*=\s*(new|New|Build|\{)");

        private static List<string> Lists(IEnumerable<string> lines) => ReleaseContentTests.InRelease(lines).Select(l => l.Value)
            .Where(l => Made.IsMatch(l) && !Method.IsMatch(l)).SelectMany(l => Name.Matches(l).Cast<Match>().Select(m => m.Groups[1].Value))
            .OrderBy(n => n, StringComparer.Ordinal).ToList();

        [Test]
        private static void EveryListOfPlayersSaysWhoEmptiesIt()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string mod = Path.Combine(root, "WolMultiplayer");
            var found = new List<string>();
            foreach (string file in Directory.GetFiles(mod, "*.cs", SearchOption.AllDirectories))
            {
                string name = file.Substring(mod.Length + 1).Replace('\\', '/');
                if (Regex.IsMatch(name, "^(AutoTest|obj|bin|lib)/")) continue;
                var lists = Lists(File.ReadAllLines(file));
                if (lists.Count > 0) found.AddRange(lists.Select(l => name + " " + l));
            }
            T.Check(found.Count > 100, "the lists are found");
            var rows = File.ReadAllLines(Path.Combine(root, List)).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')).ToList();
            foreach (var row in rows)
            {
                T.Check(row.Length == 4 && row[3].Length > 20, $"{List}: {row[0]} has no answer");
                T.Check(row.Length < 3 || Ways.Contains(row[2]), $"{List}: {row[0]} is emptied by '{row.ElementAtOrDefault(2)}'");
            }
            foreach (var row in rows.Where(r => r.Length == 4 && r[3].StartsWith("OnPlaceFreed", StringComparison.Ordinal)))
                T.Check(File.ReadAllText(Path.Combine(mod, row[0])).Contains("void OnPlaceFreed(int "), $"{List}: {row[0]} has no OnPlaceFreed any more");
            var listed = rows.SelectMany(r => r[1].Split(' ').Select(l => r[0] + " " + l)).ToList();
            T.Equal("", string.Join("; ", found.Except(listed.Select(l => l.TrimEnd('?')))), $"lists as the code has them, without a row in {List}: who empties the place when another player takes it?");
            T.Equal("", string.Join("; ", listed.Where(l => !l.EndsWith("?", StringComparison.Ordinal)).Except(found)), $"rows of {List} that the code no longer has");
        }

        [Test]
        private static void ANewListOfPlayersIsFound() => T.Equal("_a _b _c _e _f _g", string.Join(" ", Lists(new[]
        {
            "private static readonly bool[] _a = new bool[NetManager.MaxSlots];", "private static Watch[] _b = NewWatches(); // by slot",
            "#if DEBUG", "private static readonly bool[] _d = new bool[NetManager.MaxSlots];", "#endif",
            "private static Watch[] NewWatches() => new Watch[MaxSlots];", "private static readonly int[,] _c = new int[NetManager.MaxSlots, 4];",
            "private static readonly Meter[] _e = { new Meter(), new Meter(), new Meter(), new Meter() };", "var here = new int[NetManager.MaxSlots];",
            "private static readonly Turn _f = new Turn(NetManager.MaxSlots); // host", "private static readonly Kept<Hit> _g = new Kept<Hit>(NetManager.MaxSlots);",
            "private static readonly List<int> _h = new List<int>(NetManager.MaxSlots);",
        })), "each way of writing it");
    }
}

// A Wind Falcon that had met nobody here and had ended called no five at the host's word, and nobody had asked the same of the other spells. So every kind that the host
// names has a verdict in coverage/late-word.tsv, and a new one fails here.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LateEndsTests
    {
        private const string List = "coverage/late-word.tsv";
        private static readonly string[] Verdicts = { "late", "there", "itself", "nothing", "open" };

        // read: a file of the mod by its name, null if there is none.
        private static List<string> Faults(IEnumerable<string> kinds, IEnumerable<string[]> rows, Func<string, string?> read)
        {
            var all = kinds.ToList();
            var faults = all.Where(kind => rows.All(row => row[0] != kind)).Select(kind => $"{kind} has no verdict").ToList();
            foreach (var row in rows)
            {
                if (!all.Contains(row[0])) faults.Add($"{row[0]} is no kind");
                else if (row.Length != 3 || Array.IndexOf(Verdicts, row[1]) < 0 || row[2].Length < 20) faults.Add($"{row[0]} needs one of {string.Join(", ", Verdicts)}, and why");
                else if (row[1] == "open" && !Regex.IsMatch(row[2], @"^O\d+: ")) faults.Add($"{row[0]} is open and names no item");
                else if (row[1] == "late" && !(read(row[2].Split(':')[0]) is string code && Regex.IsMatch(code, $@"Catcher\.{row[0]}\b"))) faults.Add($"{row[0]}: the file that is said to show it does not name it");
            }
            faults.AddRange(rows.GroupBy(row => row[0]).Where(same => same.Count() > 1).Select(same => $"{same.Key} is there twice"));
            var remembered = Regex.Matches(read("LateBursts.cs") ?? "", @"(?:Remember|KeyOf)\(Catcher\.(\w+)").Cast<Match>().Select(found => found.Groups[1].Value).Distinct();
            faults.AddRange(remembered.Where(kind => !rows.Any(row => row[0] == kind && row.Length == 3 && row[1] == "late" && row[2].StartsWith("LateBursts.cs: ", StringComparison.Ordinal)))
                .Select(kind => $"{kind} is in LateBursts, and its row does not say so"));
            return faults;
        }

        [Test]
        private static void EveryKindThatTheHostNamesHasItsVerdict()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var rows = File.ReadAllLines(Path.Combine(root, List)).Where(l => l != "" && l[0] != '#').Select(l => l.Split('\t')).ToList();
            string? Read(string file) => File.Exists(Path.Combine(root, "WolMultiplayer", file)) ? File.ReadAllText(Path.Combine(root, "WolMultiplayer", file)) : null;
            T.Equal("", string.Join("; ", Faults(Enum.GetNames(typeof(Catcher)), rows, Read).ToArray()), List + ": what comes here if the copy has ended before the host's word?");
        }

        // The host ends a shot where its player's screen said that it ended. Whether that player's meeting holds then goes by what the end itself does, and the list says it of every kind. One that the
        // list names and MeetsWhom does not would be taken back and open twice (clear-view-4p 2027-01-02_02-32-46, 67.7 s).
        [Test]
        private static void ABallThatOpensAsItsFlightEndsIsNotTakenBackAfterThat()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string code = File.ReadAllText(Path.Combine(Path.Combine(root, "WolMultiplayer"), "ArcanaMeets.cs"));
            var goOn = Regex.Matches(code, @"Thing\(Catcher\.(\w+), [^;]*fliesOn: true").Cast<Match>().Select(found => found.Groups[1].Value).ToList();
            T.Check(goOn.Count >= 7, $"{goOn.Count} balls that fly on when a meeting is taken back");
            foreach (var row in File.ReadAllLines(Path.Combine(root, List)).Where(l => l != "" && l[0] != '#').Select(l => l.Split('\t')))
                T.Equal(row[1] == "itself" && goOn.Contains(row[0]), MeetsWhom.OpensAtItsEnd((Catcher)Enum.Parse(typeof(Catcher), row[0])), row[0]);
        }

        [Test]
        private static void AKindWithoutAVerdictIsFound()
        {
            string? Read(string file) => file == "LateBursts.cs" ? "Remember(Catcher.Falcon, caster)" : null;
            string[] Row(string kind, string verdict, string why) => new[] { kind, verdict, why };
            var good = new[] { Row("Falcon", "late", "LateBursts.cs: it is made anew"), Row("Wheel", "open", "O1: it grinds on unseen there") };
            var both = new[] { "Falcon", "Wheel" };
            T.Equal(0, Faults(both, good, Read).Count, "each has its row");
            T.Equal(1, Faults(new[] { "Falcon", "Wheel", "Trap" }, good, Read).Count, "a new kind");
            T.Equal(1, Faults(both, new[] { good[0], Row("Wheel", "open", "it grinds on unseen there") }, Read).Count, "open without an item");
            T.Equal(1, Faults(both, new[] { good[0], Row("Wheel", "late", "LateBursts.cs: it is made anew") }, Read).Count, "said to be shown by a file that does not know it");
            T.Equal(1, Faults(both, new[] { Row("Falcon", "nothing", "a touch makes nothing there"), good[1] }, Read).Count, "remembered, and its row says otherwise");
            T.Equal(1, Faults(both, good.Concat(new[] { good[1] }), Read).Count, "twice");
        }
    }
}

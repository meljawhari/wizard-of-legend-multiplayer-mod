// The host's word about the second rock of an Earth Rebound was here before that rock, and was spent on the first (soak-versus-4p 2026-12-30_08-25-10, 1801.8 s). So each thing of the table in
// ArcanaMeets.cs says in coverage/word-numbers.tsv how the right one of several is found.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class WordNumbersTests
    {
        private const string List = "coverage/word-numbers.tsv";
        private static readonly string[] Ways = { "number", "own", "together", "one", "rule" };

        [Test]
        private static void EachThingSaysHowTheRightOneIsFound()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string code = File.ReadAllText(Path.Combine(root, "WolMultiplayer/ArcanaMeets.cs"));
            var table = Regex.Matches(code, @"\bThing\(Catcher\.(\w+), typeof\((\w+)\)").Cast<Match>().ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
            T.Check(table.Count > 20, "the table is read");
            var rows = File.ReadAllLines(Path.Combine(root, List)).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')).ToList();
            foreach (var row in rows) T.Check(row.Length == 3 && Array.IndexOf(Ways, row[1]) >= 0 && row[2].Length >= 6, $"{List}: {row[0]} has no answer");
            T.Equal(string.Join("\n", table.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray()), string.Join("\n", rows.Select(r => r[0]).OrderBy(k => k, StringComparer.Ordinal).ToArray()),
                $"the things of ArcanaMeets.cs (left) and {List} (right)");
            string own = Regex.Match(code, @"int NumberOf\(object who\)[^;]*;").Value;
            foreach (var row in rows.Where(r => r[1] == "own")) T.Check(own.Contains("is " + table[row[0]]), $"{row[0]} has no number of its own: see NumberOf");
            // Lightning Sword and Earth Wheel were in the list with a number that nothing had given them (O519).
            string things = Regex.Match(File.ReadAllText(Path.Combine(root, "WolMultiplayer/AttackDice.cs")), @"Type\[\] Things =[^;]*;").Value;
            T.Check(things.Length > 0, "the things with a number are read");
            foreach (var row in rows.Where(r => r[1] == "number" && !r[2].StartsWith("a shot", StringComparison.Ordinal)))
                T.Check(things.Contains($"typeof({table[row[0]]})"), $"{row[0]} is no shot, and no cast gives it a number: AttackDice.Things does not name it");
            foreach (var row in rows)
            {
                bool has = MeetingBook.HasOwnNumber((Catcher)Enum.Parse(typeof(Catcher), row[0]));
                if (row[1] == "number" && !row[2].StartsWith("a shot", StringComparison.Ordinal)) T.Check(has, $"{row[0]} is no shot, and MeetingBook.HasOwnNumber does not name it");
                if (has) T.Check(row[1] == "number", $"{row[0]} is in MeetingBook.HasOwnNumber, and the list says {row[1]}");
            }
        }
    }
}

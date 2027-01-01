// A name in 13 bits was that of a cast 31 seconds older on another button, and a guest's wizard left its signature for a dash that nobody had made (O939). So whatever goes over the wire in one
// or two bytes and names or numbers something, and every sum of several things, says in coverage/short-names.tsv why no two are taken for one another; a new one fails here.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    internal static class ShortNamesTests
    {
        private const string List = "coverage/short-names.tsv", Sum = "hash";
        private static readonly string[] Ways = { "whole", "round", "sum", "open" };
        private static readonly Regex Read = new Regex(@"(?:\b([A-Z_a-z]\w*)\s*=\s*|\b(\w+)\.Add\()\(?(?:\w+\))?\s*r\.Read(?:S?Byte|U?Int16)\(\)");
        private static readonly Regex Names = new Regex("Number|Seq|Cast|Press|Blow|Id$|Nth|Index|Round|Stamp|Sent|Newest|Life|Flight|Step|Pick|Met|Applied|Attack$|Death|State$|Shown|Token|Row|Thing|Wave|Before|Last|^At$|Now|Tick|Ms$|Summon|Piece",
            RegexOptions.IgnoreCase);
        private static readonly Regex Sums = new Regex(@"16777619|0x9E37|0x85EB|0xC2B2|\* 31\b|\* 397|GetHashCode\(|Mix\(|& ?\(?\w*Names|unchecked\(\((?:byte|ushort)\)\(\w+(?:\.\w+)? \+ \w+(?:\.\w+)?\)\)|\* \d{3,} \+ \w+ \* \d+");

        private static IEnumerable<string> Found(IEnumerable<string> lines)
        {
            foreach (string line in lines)
            {
                string code = Regex.Replace(line, "//.*", "");
                foreach (Match m in Read.Matches(code))
                {
                    string name = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                    if (Names.IsMatch(name)) yield return name;
                }
                if (Sums.IsMatch(code)) yield return Sum;
            }
        }

        [Test]
        private static void EveryShortNameSaysWhyItIsEnough()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string mod = Path.Combine(root, "WolMultiplayer");
            var found = new HashSet<string>();
            foreach (string file in Directory.GetFiles(mod, "*.cs", SearchOption.AllDirectories))
            {
                string name = file.Substring(mod.Length + 1).Replace('\\', '/');
                if (Regex.IsMatch(name, "^(AutoTest|Diagnostics|obj|bin|lib)/")) continue;
                foreach (string one in Found(File.ReadAllLines(file))) found.Add(name + " " + one);
            }
            T.Check(found.Count > 90, "the names are found");
            var rows = File.ReadAllLines(Path.Combine(root, List)).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')).ToList();
            foreach (var row in rows)
            {
                T.Check(row.Length == 4 && row[3].Length > 20, $"{List}: {row[0]} has no answer");
                T.Check(row.Length < 3 || Ways.Contains(row[2]), $"{List}: {row[0]} is '{row.ElementAtOrDefault(2)}'");
            }
            var listed = rows.SelectMany(r => r[1].Split(' ').Select(n => r[0] + " " + n)).ToList();
            T.Equal("", string.Join("; ", found.Except(listed).OrderBy(n => n, StringComparer.Ordinal)), $"names in one or two bytes, or sums, without a row in {List}: how long does one live, and can another come to be the same meanwhile?");
            T.Equal("", string.Join("; ", listed.Except(found)), $"rows of {List} that the code no longer has");
        }

        [Test]
        private static void ANewShortNameIsFound() => T.Equal("Cast hash Number hash", string.Join(" ", Found(new[]
        {
            "Cast = r.ReadByte(),", "Mark | ((skill * 2545 + press * 2091 + blow * 967) & 0x1FFF);", "var it = new One { Number = r.ReadUInt16(), X = r.ReadSingle() };",
            "Damage = r.ReadUInt16(); // Number = r.ReadByte()", "unchecked((byte)(press + number));",
        })), "each way of writing it");
    }
}

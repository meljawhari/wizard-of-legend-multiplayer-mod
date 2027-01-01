// A phantom knight's glide was cut to 2.25 units on the wire and nobody was told (O529). Every number that is squeezed goes through WireFit.cs, which says it, or is in the list with its reason.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SqueezedTests
    {
        private const string List = "coverage/squeezed.tsv";
        private static readonly Regex Squeeze = new Regex(@"\((byte|ushort|short|sbyte)\)[^;]*\b(Clamp|Clamp01|Min)\(");
        // Without any check a number too large comes out as another one: the health of a minion did.
        private static readonly Regex Bare = new Regex(@"\bWrite\(\(short\)");

        [Test]
        private static void EachSaysThatItWasCutOrWhyItMayBe()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string mod = Path.Combine(root, "WolMultiplayer").Replace('\\', '/') + "/";
            var rows = File.ReadAllLines(Path.Combine(root, List)).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')).ToList();
            foreach (var row in rows) T.Check(row.Length == 3 && row[1].Length >= 6 && row[2].Length >= 6, $"{List}: {row[0]} has no reason");
            var met = new HashSet<string[]>();
            foreach (string path in Directory.GetFiles(mod, "*.cs", SearchOption.AllDirectories).Select(p => p.Replace('\\', '/')))
            {
                string name = path.Substring(mod.Length);
                if (name.StartsWith("AutoTest/") || name.StartsWith("obj/") || name.StartsWith("bin/") || name == "Network/WireFit.cs") continue;
                foreach (string line in File.ReadAllLines(path))
                {
                    if (line.TrimStart().StartsWith("//")) continue;
                    T.Check(!Bare.IsMatch(line), $"{name} writes a short without WireFit.cs: {line.Trim()}");
                    if (!Squeeze.IsMatch(line)) continue;
                    var known = rows.Where(r => r[0] == name && line.Contains(r[1])).ToList();
                    T.Check(known.Count > 0, $"{name} cuts a number and nobody is told. Use WireFit.cs, or say in {List} why nothing is lost: {line.Trim()}");
                    met.UnionWith(known);
                }
            }
            foreach (var row in rows) T.Check(met.Contains(row), $"{List}: {row[0]} has no such line any more: {row[1]}");
        }

        private static string[] Said() => Plugin.Log.Drain().Where(l => l.Contains("[Wire]")).ToArray();

        [Test]
        private static void SaysOnceOfEachKindThatItWasCut()
        {
            Said();
            T.Equal(255, (int)WireFit.Byte("test count", 255), "the largest that fits");
            T.Equal(0, (int)WireFit.Byte("test count", -1), "none");
            T.Equal(40000, (int)WireFit.UShort("test count", 40000), "in two bytes");
            T.Equal(15200, (int)WireFit.Ms("test count", 15.2f), "a time");
            T.Equal(-300f, WireFit.Within("test count", -300f, -300f, 300f), "at the edge");
            T.Equal(0, Said().Length, "nothing was cut");
            T.Equal(255, (int)WireFit.Byte("test count", 256), "one too many");
            T.Equal(255, (int)WireFit.Byte("test count", 900), "again");
            T.Equal(7, (int)WireFit.Byte("test few", 8, 7), "its own limit");
            T.Equal(-300f, WireFit.Within("test speed", -512f, -300f, 300f), "a speed");
            // Get-ModFaults in scripts/lane-common.ps1 reads these.
            T.Equal("error [Wire] 'test count' does not fit: 256 goes out as 255|error [Wire] 'test few' does not fit: 8 goes out as 7|error [Wire] 'test speed' does not fit: -512 goes out as -300",
                string.Join("|", Said()), "each kind once");
        }

        // moments-random-versus 2026-12-31_01-57-21 and at-rest-2-versus 2026-12-31_02-02-33: a dragon that had just begun was -0.0019 and -0.0029 ms old, and the whole run was red for it.
        [Test]
        private static void AnAgeAHairBelowZeroIsNone()
        {
            Said();
            foreach (float sec in new[] { -0.000001907349f, -0.000002861023f, -0.00099f, 0f }) T.Equal(0, (int)WireFit.Ms("test age", sec), $"{sec} s");
            T.Equal(1, (int)WireFit.Ms("test age", 0.0015f), "what has begun");
            T.Equal(0, Said().Length, "rounding is no error");
            T.Equal(0, (int)WireFit.Ms("test age", -0.002f), "two milliseconds before it began");
            T.Equal(1, Said().Length, "a real age below zero is one");
            T.Equal(ushort.MaxValue, WireFit.Ms("test long age", 70f), "too long");
            T.Equal(1, Said().Length, "and so is one that is too long");
        }
    }
}

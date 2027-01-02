// For how long a test lets a game stand still (LaneLink.Nap).
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    internal static class NapTests
    {
        // A wizard is written down each 116 ms, and the comparison draws no line over more than 500 ms (Comparer.LongestSampleGapMs). A nap in between is followed or not by where the last entry
        // happened to be (clone-late-versus 2027-01-02_04-21-55: 116 and 400 ms). Over 500 ms it never is, and the test knows that from its first run.
        private const int Sure = 360, Never = 500;

        private static List<int> Naps(string source) => Regex.Matches(source, @"(?m)const int [^;]*|int\[\] \w*Nap\w*Ms = \{[^}]*\}|Nap\(\d+\)").Cast<Match>()
            .SelectMany(m => m.Value.StartsWith("const") ? Regex.Matches(m.Value, @"\w*Nap\w*Ms = (\d+)").Cast<Match>().Select(one => one.Groups[1].Value)
                : Regex.Matches(m.Value, @"\d+").Cast<Match>().Select(one => one.Value)).Select(int.Parse).ToList();

        private static bool ByChance(int ms) => ms > Sure && ms <= Never;

        [Test]
        private static void ANapIsFollowedByTheComparisonAlwaysOrNever()
        {
            if (!(SuiteTests.Root() is string root)) { T.Skip("needs the repository"); return; }
            var all = Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs").SelectMany(path => Naps(File.ReadAllText(path)).Select(ms => new { Name = Path.GetFileName(path), Ms = ms })).ToList();
            T.Check(all.Count >= 10, $"{all.Count} naps found");
            T.Equal("", string.Join(", ", all.Where(nap => ByChance(nap.Ms)).Select(nap => $"{nap.Name}: {nap.Ms} ms")), $"naps of {Sure} to {Never} ms");
        }

        [Test]
        private static void ANapByChanceIsFound()
        {
            T.Equal("150 400", string.Join(" ", Naps("private static readonly int[] NapMs = { 150, 400 };")), "a table");
            T.Equal("180 250", string.Join(" ", Naps("private const int BlowNapMs = 180, ThrowNapMs = 250;")), "two in a line");
            T.Equal("250", string.Join(" ", Naps("LaneLink.Nap(250);")), "a number on the spot");
            T.Check(ByChance(400) && !ByChance(330) && !ByChance(600), "the one of clone-late, and those to each side");
        }
    }
}

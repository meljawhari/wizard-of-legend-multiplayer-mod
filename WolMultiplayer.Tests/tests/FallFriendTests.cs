// What moments-random-fight 2026-12-30_20-34-44 showed: the host's place at the end of a fall (185.6 s) and a maximum of 121.25 health (190.7 s).
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class FallFriendTests
    {
        [Test]
        private static void WhereAFallEndsIsToldApartFromWhereItBegan()
        {
            var began = RoomPull.Read(new RoomPull { Slot = 1, X = 5f, Y = 47f }.Write(), 4);
            var ended = RoomPull.Read(new RoomPull { Slot = 1, X = -5f, Y = 39f, Number = 1 }.Write(), 4);
            T.Check(began.Number == 0 && ended.Number == 1 && ended.X == -5f && ended.Y == 39f, "the number says which of the two");
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string mod = File.ReadAllText(Path.Combine(root, "WolMultiplayer", "PitReturn.cs"));
            T.Check(mod.Contains("const byte ComesBack = 1;") && mod.Contains("const byte IsDown = 2;"), "the same numbers in the mod");
        }

        // The stream says whole numbers, the game's maximum can have a fraction: compared as they are, the guest cuts it off each time.
        private static string[] ComparedWithItsFraction(string source) =>
            Regex.Matches(source, @"^[^\n]*Stat\.ModifiedValue != max[^\n]*", RegexOptions.Multiline).Cast<Match>().Select(m => m.Value.Trim())
                .Where(l => !Regex.IsMatch(l, @"\(int\)[\w.!]*Stat\.ModifiedValue != max")).ToArray();

        [Test]
        private static void AMaximumWithAFractionKeepsIt()
        {
            T.Equal(1, ComparedWithItsFraction("  if (health.healthStat.ModifiedValue != max) x();\n").Length, "the fault is found");
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string source = File.ReadAllText(Path.Combine(root, "WolMultiplayer", "Network", "EnemyStateSync.cs")).Replace("\r\n", "\n");
            T.Check(Regex.IsMatch(source, @"\(int\)[\w.!]*Stat\.ModifiedValue != max"), "it is still compared there");
            T.Equal("", string.Join(" | ", ComparedWithItsFraction(source)), "no fraction is cut off");
        }
    }
}

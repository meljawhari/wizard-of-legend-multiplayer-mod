using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    // A guest's copy of a friend's arcana hears from the host whom it met. A blow can end the cast before that word is heard. Then LateMeets.Show makes what follows, or there is
    // nothing to see of it. moments-4 2027-01-01_05-41-49: nobody had said which it was for a Flame Wolf, and its burst was missing.
    internal static class MeetsInTheCastTests
    {
        // Nothing of the touch itself is seen.
        private static readonly Dictionary<string, string> NothingToSee = new Dictionary<string, string>
        {
            ["ShieldCharge"] = "its touch only stops the wizard; the shield bursts by LateStrikes",
            ["FlamePunch"] = "it only stops the wizard at an enemy that cannot be carried along; the punches are made by StepShots",
            ["BlazingCombo"] = "it only stops the wizard",
            ["FreezingLunge"] = "it only stops the wizard; the daggers set out by the cast",
            ["HeroicLeap"] = "its touch only takes somebody along, and the blow lets go of him; the landing is made by LateStrikes",
        };

        [Test]
        private static void EveryCastThatMeetsSomebodySaysWhatABlowLeavesOfIt()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string Code(string file) => File.ReadAllText(Path.Combine(root, "WolMultiplayer", file));
            string meets = Code("ArcanaMeets.cs"), late = Code("LateMeets.cs");
            var made = new HashSet<string>(Regex.Matches(late, @"case Catcher\.(\w+):").Cast<Match>().Select(m => m.Groups[1].Value));
            var rows = Regex.Matches(meets, @"^ +Cast\(Catcher\.(\w+), (.*)$", RegexOptions.Multiline).Cast<Match>().ToArray();
            T.Check(rows.Length > 8, "the rows of ArcanaMeets were found");
            foreach (var row in rows)
            {
                string by = row.Groups[1].Value;
                bool still = row.Groups[2].Value.Contains("Late.StillDo") || row.Groups[2].Value.Contains("Late.Resume") || row.Groups[2].Value.Contains("Late.GoOn");
                T.Check(still || made.Contains(by) || NothingToSee.ContainsKey(by),
                    by + ": a blow can end this cast before the host's word of whom it met is heard. Make what it shows in LateMeets.Show, or say in NothingToSee why there is nothing to see");
            }
            foreach (string name in NothingToSee.Keys) T.Check(rows.Any(row => row.Groups[1].Value == name), name + " is no row any more");
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    // A test puts a wizard down where there is floor (AutoTest/Ground.cs). Until 30 December forty tests chose their places by eye: some stood on the edge of a pit, and whether a wizard fell in was chance.
    internal static class GroundTests
    {
        // Whoever writes a body's place itself instead of asking HostPlaces: how often, and why. A wizard put somewhere is no reason; what is moved here is no wizard, or is moved a little on purpose.
        private static readonly Dictionary<string, KeyValuePair<int, string>> Direct = new Dictionary<string, KeyValuePair<int, string>>
        {
            ["StunEdgeBeside.cs"] = Of(1, "on one guest's screen alone, onto the slam of the friend beside it, for five frames; the host's stream puts it back"),
            ["ArcanaMeetsProof.cs"] = Of(1, "a falcon"),
            ["AttackMeetsBarrier.cs"] = Of(2, "the guest's own beside the last boss's barrier, on its screen only: the arena has no pit"),
            ["AttackMeetsProof.cs"] = Of(1, "a small chaos ball, a shot"),
            ["ChestProof.cs"] = Of(1, "a barrel"),
            ["CoopLootPickup.cs"] = Of(1, "loot"),
            ["CrateShotProof.cs"] = Of(3, "a shot, and a barrel that is to hang over the pit which the step lays"),
            ["CrossingProof.cs"] = Of(1, "an enemy"),
            ["F4HarnessSupport.cs"] = Of(1, "EnemyPlaces: an enemy"),
            ["LandingPressProof.cs"] = Of(3, "a push over the edge of the pit that the step lays, and the end of a flight, where the game itself would set it down"),
            ["LastMomentsPuts.cs"] = Of(1, "an orb"),
            ["LayoutProof.cs"] = Of(2, "holds each wizard in every frame where it stood, or at a step beside"),
            ["MomentsProof.cs"] = Of(1, "an enemy"),
            ["MovedAsideProof.cs"] = Of(8, "on one screen only, a unit or two beside the place that the other has: that is the step"),
            ["AxeAtWall.cs"] = Of(1, "a thrown axe, further on by less than half a unit"),
            ["ParryProof.cs"] = Of(2, "back to where it was drawn aside from"),
            ["ReboundProof.cs"] = Of(1, "an enemy"),
            ["RelicKindsProof.cs"] = Of(1, "an enemy"),
            ["RelicSweepProof.cs"] = Of(2, "back to where the game set it down in the arena"),
            ["RoomNpcsProof.cs"] = Of(2, "a hundred units away while one message is on its way, and back"),
            ["ShopSoundsProof.cs"] = Of(2, "away for one line of code, and back"),
            ["ShotsApartProof.cs"] = Of(6, "shots"),
            ["SlamLandsProof.cs"] = Of(4, "half a unit aside in a leap, one step to over the edge of its own pit"),
            ["SoakBot.cs"] = Of(2, "SetBody, below"),
            ["SpectateProof.cs"] = Of(1, "a soul"),
            ["SpellSweepProof.cs"] = Of(1, "an enemy"),
            ["TestWall.cs"] = Of(1, "the wall"),
        };

        private static KeyValuePair<int, string> Of(int times, string why) => new KeyValuePair<int, string>(times, why);

        private static readonly Regex Write = new Regex(@"(rigidbody2D|\bbody|\brb|[wW]izard(\(\w+\))?!?\.transform|playerScripts\[\w+\]!?\.transform|\b(me|p|player|own|Own|_own)!?\.transform)\.position [-+]?= ");

        [Test]
        private static void AWizardIsPutWhereThereIsFloor()
        {
            if (!(SuiteTests.Root() is string root)) { T.Skip("needs the repository"); return; }
            var by = new List<string>();
            var wrong = new List<string>();
            var seen = new HashSet<string>();
            foreach (string file in Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs", SearchOption.AllDirectories))
            {
                string name = Path.GetFileName(file);
                string code = Regex.Replace(File.ReadAllText(file), @"//[^\n]*", "");
                if (name != "F4HarnessSupport.cs" && code.Contains("PlayerStateSync.Place(")) by.Add(name);
                int writes = Write.Matches(code).Count;
                if (writes == 0) continue;
                seen.Add(name);
                int allowed = Direct.TryGetValue(name, out var one) ? one.Key : 0;
                if (writes != allowed) wrong.Add($"{name} {writes} instead of {allowed}");
            }
            T.Equal("", string.Join(", ", by.ToArray()), "use HostPlaces.Put or PutQuietly: they look for floor");
            T.Equal("", string.Join(", ", wrong.ToArray()), "writes the place of a body itself: put a wizard down with HostPlaces.Put (Under.Pit if the step wants a pit), or say in GroundTests why not");
            T.Equal("", string.Join(", ", Direct.Keys.Where(one => !seen.Contains(one)).ToArray()), "no longer there");
        }

        [Test]
        private static void OnlyThePlacersPutAWizardWithoutLooking()
        {
            if (!(SuiteTests.Root() is string root)) { T.Skip("needs the repository"); return; }
            string folder = Path.Combine(root, "WolMultiplayer", "AutoTest");
            string places = File.ReadAllText(Path.Combine(folder, "F4HarnessSupport.cs")), bot = File.ReadAllText(Path.Combine(folder, "SoakBot.cs"));
            T.Equal(3, Regex.Matches(places, @"PlayerStateSync\.Place\(").Count, "Put, PutQuietly and Push");
            T.Equal(1, Regex.Matches(places, @"at = Ground\.For\(wizard, at, under\);").Count, "Put looks for floor first, unless the step wants a pit or a wall: it tells the guest");
            T.Equal(1, Regex.Matches(places, @"at = Ground\.For\(wizard, at\);").Count, "PutQuietly always does: a guest's wizard that is led into a wall quietly stands before it (moved-aside 2027-01-02_10-48-25)");
            string pushes = string.Join(", ", Directory.GetFiles(folder, "*.cs").Select(file => Path.GetFileName(file) + " " + Regex.Matches(File.ReadAllText(file), @"HostPlaces\.Push\(").Count)
                .Where(one => !one.EndsWith(" 0")).ToArray());
            T.Equal("MovedAsideProof.cs 2", pushes, "a push does not look for floor: only a short step in every frame, by which a wizard is held or carried along");
            T.Equal(2, Regex.Matches(bot, @"Ground\.For\(p, to\)").Count, "PlaceEverywhere and Place of the sweeps");
            T.Equal(4, Regex.Matches(bot, @"\bSetBody\(").Count, "those two, the guest that follows the host's word, and the method itself");
        }
    }
}

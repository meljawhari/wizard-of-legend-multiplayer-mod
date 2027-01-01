using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    // On a guest a friend's wizard that stands is back within a frame if anything but the mod puts it elsewhere (WizardCopies.StaysInPlace). Two steps of crate-shot put it aside
    // by its body, waited for it to be aside, and never began (2026-12-29_22-23-18). So a step puts such a copy aside with WizardCopies.GoesTo, and every place in the scenarios
    // that writes where a wizard is has a line here that says why it may.
    // Not found: a body in a variable with another name than those below.
    internal static class CopiesAsideTests
    {
        private static readonly Regex Writes = new Regex(
            @"(?<![\w.])((?:[Ww]izards?(?:\(\w+\)|\[\w+\])?!?|copy|friend|[Oo]wn!?|p|body|rb|one\.Key)(?:\.(?:transform|rigidbody2D))?|GameController\.playerScripts\[\w+\](?:\.\w+)?)\.position\s*\+?=(?!=)");
        private static readonly Regex Method = new Regex(@"^\s{8}(?:\[.*\]\s*)?(?:(?:private|protected|internal|public|static|override|virtual|async)\s+)+[\w<>\[\]?,.() ]+?\s(\w+)\(");

        private const string Own = "the own wizard", Host = "only on the host", Other = "no wizard", InACall = "back before the frame is over";

        private static readonly Dictionary<string, string> Known = new Dictionary<string, string>
        {
            ["AttackMeetsBarrier.ObeyBarrier"] = Own, ["StunEdgeBeside.DashTogether"] = Own, ["MovedAsideProof.PushedBefore"] = Own, ["MovedAsideProof.LookIntoRing"] = Own, ["MovedAsideProof.PutBeside"] = Own,
            ["MovedAsideProof.PutAside"] = Own + "; a friend's goes with GoesTo", ["SlamLandsProof.Enters"] = Host, ["SlamLandsProof.PutAside"] = Host,
            ["LayoutProof.Act"] = Host,
            ["AttackMeetsProof.ShowFrom"] = InACall, ["AttackMeetsProof.ShownAgain"] = InACall, ["ParryProof.PutAside"] = InACall, ["ParryProof.PutBack"] = InACall, ["ShopSoundsProof.Volume"] = InACall,
            ["RoomNpcsProof.BeforeLoot"] = InACall, ["RoomNpcsProof.AfterLoot"] = InACall,
            ["AxeAtWall.Thrown"] = Other,
            ["CoopLootPickup.TickDropLoot"] = Other, ["F4HarnessSupport.Put"] = Other, ["MomentsProof.Put"] = Other, ["ReboundProof.Blocks"] = Other, ["RelicKindsProof.PutAt"] = Other,
            ["ShotsApartProof.DragonFlies"] = Other, ["SpellSweepProof.PutAt"] = Other, ["SpectateProof.MoveTo"] = "the soul of a wizard that is dead",
            ["LandingPressProof.Push"] = Own + ", in every frame, for the host's place takes it back",
            ["LandingPressProof.Obey"] = "in its flight back from a pit, where nothing takes it back; the step counts how far off it is",
            ["RelicSweepProof.Carry"] = "to the same place on every screen", ["SoakBot.SetBody"] = "the host any, a guest its own, or a friend's to where the host puts that one too (arcana-meets, by-hand, journey, playthrough)",
        };

        [Test]
        private static void NoStepPutsAFriendsCopyAsideByItsBody()
        {
            string? root = System.AppContext.BaseDirectory;
            while (root != null && !Directory.Exists(Path.Combine(root, "WolMultiplayer", "AutoTest"))) root = Path.GetDirectoryName(root);
            var found = new HashSet<string>();
            foreach (string file in Directory.GetFiles(Path.Combine(root!, "WolMultiplayer", "AutoTest"), "*.cs"))
                found.UnionWith(Places(Path.GetFileNameWithoutExtension(file), File.ReadLines(file)));
            foreach (string place in found.Where(p => !Known.ContainsKey(p)))
                T.Check(false, place + " writes where a wizard is. If it can be a friend's on a guest, take WizardCopies.GoesTo; if not, add it to this list with the reason");
            foreach (string place in Known.Keys.Where(p => !found.Contains(p))) T.Check(false, place + " is not there any more");
            T.Check(found.Count > 20, found.Count + " found");
        }

        [Test]
        private static void TheOldStepOfCrateShotWouldBeFound()
        {
            var old = new[] { "        private void MakeAside(string[] order, bool isNew)", "                wizard.rigidbody2D.position = stands + Aside * Vector2.up;" };
            T.Equal("CrateShotProof.MakeAside", string.Join(" ", Places("CrateShotProof", old)), "by its body");
            var good = new[] { old[0], "            WizardCopies.GoesTo(wizard, stands + Aside * Vector2.up);", "            if (wizard.transform.position == stands) return;", "            // wizard.position = there" };
            T.Equal("", string.Join(" ", Places("CrateShotProof", good)), "with GoesTo, and only read");
        }

        private static IEnumerable<string> Places(string file, IEnumerable<string> lines)
        {
            string method = "?";
            foreach (string line in lines)
            {
                if (Method.Match(line) is { Success: true } begins) method = begins.Groups[1].Value;
                if (!line.TrimStart().StartsWith("//") && Writes.IsMatch(line)) yield return file + "." + method;
            }
        }
    }
}

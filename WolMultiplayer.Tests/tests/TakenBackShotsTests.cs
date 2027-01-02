// A shot whose end waits for the host's word on a guest: the host has none for one of a cast that it refused. Such a sentry stood for 0.75 s more and then threw its
// arrows (refused-sweep-air 2026-12-29_17-08-41), a chaos sword before it stood still for 0.3 s. So whoever holds an end back asks ShotTakeBack.IsEnding, or is here.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    internal static class TakenBackShotsTests
    {
        private static readonly Dictionary<string, string> Otherwise = new Dictionary<string, string>
        {
            ["ArrowEnds.MayEnd"] = "an enemy's arrow",
            ["DrillSync.MayEnd"] = "ShotTakeBack sets forcedReturn, and then it does not wait",
            ["ReboundSync.MayEnd"] = "ShotTakeBack calls ReboundSync.LetGo first",
            ["ShotPlaceSync.SwordMayEnd"] = "only one that is stuck waits; one that flies is SwordTouchSync's, which asks",
            ["ShotPlaceSync.OrbMayBurst"] = "a boss's",
            ["ShotPlaceSync.LanceMayBurst"] = "an enemy's",
        };

        [Test]
        private static void NoEndOfARefusedShotWaitsForTheHost()
        {
            string root = InteractionTests.Root();
            var found = new List<string>();
            foreach (string file in Directory.GetFiles(Path.Combine(root, "WolMultiplayer"), "*.cs"))
            {
                string text = File.ReadAllText(file).Replace("\r", "");
                foreach (Match hook in Regex.Matches(text, NameInSource.Said("ResetProjectile") + @"\),\s*prefix: [^;]*?nameof\((\w+)\)"))
                {
                    var method = Regex.Match(text, $@"\n        private static bool {hook.Groups[1].Value}\((?s:.*?)(\n        }}|;\n\n)");
                    if (!method.Success) continue; // it returns nothing and holds nothing back
                    string name = Path.GetFileNameWithoutExtension(file) + "." + hook.Groups[1].Value;
                    found.Add(name);
                    bool asks = method.Value.Contains("ShotTakeBack.IsEnding(");
                    T.Check(asks != Otherwise.ContainsKey(name), $"{name} can hold back the end of a shot: it asks ShotTakeBack.IsEnding, or is listed here with the reason, and not both");
                }
            }
            T.Check(found.Contains("SentryShots.Ends") && found.Contains("TargetCaughtSync.MayEnd"), "the search finds them");
            foreach (string name in Otherwise.Keys.Except(found)) T.Check(false, name + " is listed but holds nothing back");
        }
    }
}

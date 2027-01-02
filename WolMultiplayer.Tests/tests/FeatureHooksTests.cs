// A hook of a [ModFeature] class with the wrong parameters compiles, and is then never called (ModFeature.cs).
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    internal static class FeatureHooksTests
    {
        private static readonly Dictionary<string, string> Wanted = new Dictionary<string, string>
        {
            { "Init", "void ConfigFile" }, { "Patch", "void Harmony" }, { "PatchParts", "IEnumerable<Action> Harmony" },
            { "OnSessionEnd", "void " }, { "OnSceneLoaded", "void string" }, { "OnLayoutAgain", "void " },
            { "OnPeerJoined", "void int" }, { "OnPeerLeft", "void int" }, { "OnWelcome", "void int" },
        };

        private static List<string> Wrong(string source)
        {
            var wrong = new List<string>();
            if (!Regex.IsMatch(source, @"^\s*\[ModFeature\]", RegexOptions.Multiline)) return wrong;
            foreach (Match m in Regex.Matches(source, @"static\s+([\w.<>]+)\s+(\w+)\(([^)]*)\)\s*(?:=>|\{)"))
            {
                if (!Wanted.TryGetValue(m.Groups[2].Value, out string? wanted)) continue;
                string types = string.Join(",", m.Groups[3].Value.Split(',').Select(p => p.Trim().Split(' ')[0].Split('.').Last()));
                if (m.Groups[1].Value.Split('.').Last() + " " + types != wanted) wrong.Add(m.Groups[2].Value);
            }
            return wrong;
        }

        [Test]
        private static void EveryHookHasTheParametersItIsCalledWith()
        {
            string? root = SuiteTests.Root();
            if (root == null) return;
            var files = Directory.GetFiles(Path.Combine(root, "WolMultiplayer"), "*.cs", SearchOption.AllDirectories);
            T.Check(files.Count(f => File.ReadAllText(f).Contains("[ModFeature]")) > 100, "the features are there");
            foreach (string file in files)
                T.Equal("", string.Join(", ", Wrong(File.ReadAllText(file))), Path.GetFileName(file));
        }

        [Test]
        private static void AHookWithoutItsParameterIsFound()
        {
            const string head = "    [ModFeature]\n    internal static class A\n    {\n";
            T.Equal("Init", string.Join(",", Wrong(head + "private static void Init() => Pump.Add(96);")), "as in ShotTakeBack");
            T.Equal("", string.Join(",", Wrong(head + "private static void Init(ConfigFile cfg) => Pump.Add(96);")), "right");
            T.Equal("OnPeerLeft", string.Join(",", Wrong(head + "static void OnPeerLeft(byte slot)\n{")), "another type");
            T.Equal("", string.Join(",", Wrong("static void Init() { }")), "no feature");
        }

        // A test's own stage of the pump runs in every frame from the start of the game, when there are no wizards yet. One that asked for a wizard before it asked whether its step
        // was on threw in each of them, and the whole test was red without a row (ground-aims since 864, 2026-12-30_06-26-33).
        private static readonly Regex AsksForAWizard = new Regex(@"\bWizard\(|\bplayerScripts\[");

        /// <summary>The stages, and what they call in the same file, that ask for a wizard before their first "return".</summary>
        private static List<string> TooEarly(string source)
        {
            string? Body(string name)
            {
                var m = Regex.Match(source, @"\bvoid " + name + @"\(\)\s*(?:=>(?<b>[^;]*;)|\{(?<b>.*?)^        \})", RegexOptions.Singleline | RegexOptions.Multiline);
                return m.Success ? Regex.Replace(m.Groups["b"].Value, "//.*", "") : null;
            }
            string UntilItsReturn(string body) => Regex.Split(body, @"\breturn;")[0];
            var wrong = new List<string>();
            foreach (Match stage in Regex.Matches(source, @"Pump\.Add\([^;]*?,\s*(?:\(\) => )?(\w+)(?:\(\))?\);"))
            {
                if (!(Body(stage.Groups[1].Value) is string body)) continue;
                string early = UntilItsReturn(body);
                if (AsksForAWizard.IsMatch(early)) wrong.Add(stage.Groups[1].Value);
                foreach (Match called in Regex.Matches(early, @"(?<![\w.])([A-Z]\w+)\(\);"))
                    if (Body(called.Groups[1].Value) is string its && AsksForAWizard.IsMatch(UntilItsReturn(its))) wrong.Add(called.Groups[1].Value);
            }
            return wrong;
        }

        [Test]
        private static void AStageOfATestAsksForItsStepBeforeItAsksForAWizard()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var files = Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs");
            T.Check(files.Count(f => File.ReadAllText(f).Contains("Pump.Add(")) >= 5, "the stages are there");
            foreach (string file in files) T.Equal("", string.Join(", ", TooEarly(File.ReadAllText(file).Replace("\r\n", "\n"))), Path.GetFileName(file));
        }

        // A test that brings a wizard back to life with a portal of its own has to count a teleport, or no guest shows it (MomentHooks.Rise).
        private static bool OpensAnUncountedPortal(string source)
        {
            var portals = Regex.Matches(source, @"^\s*Player\.SpawnAllyPortal\([^\n]*\n(?<next>[^\n]*)", RegexOptions.Multiline);
            return portals.Cast<Match>().Any(m => !m.Groups["next"].Value.TrimStart().StartsWith("WizardMoves.Count(", System.StringComparison.Ordinal));
        }

        [Test]
        private static void ATestThatOpensAPortalCountsTheTeleport()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            T.Check(OpensAnUncountedPortal("  Player.SpawnAllyPortal(at, 1f, true);\n  yield return null;\n"), "a portal alone is found");
            T.Check(!OpensAnUncountedPortal("  Player.SpawnAllyPortal(at, 1f, true);\n  WizardMoves.Count(0);\n"), "with its count it is right");
            foreach (string file in Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs"))
                T.Check(!OpensAnUncountedPortal(File.ReadAllText(file).Replace("\r\n", "\n")), Path.GetFileName(file) + " opens a portal and counts no teleport");
        }

        // The game's TeleportToArea and TeleportToPartner give a wizard a new place and its flight a new end. Who puts back the one has to put back the other
        // (ground-aims 2026-12-30_08-17-13, 27.8 s: a friend's wizard came down 4.1 units beside the host's).
        private static bool ForgetsTheFlight(string source) =>
            Regex.IsMatch(source, @"^\s*PlayerStateSync\.Place\(\w+, _\w+\[\w+\]\);", RegexOptions.Multiline) && !Regex.IsMatch(source, @"^\s*\w+\.reqTeleLocation = _\w+\[\w+\];", RegexOptions.Multiline);

        [Test]
        private static void WhoPutsAWizardBackGivesItsFlightTheOldEndToo()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string mod = Path.Combine(root, "WolMultiplayer");
            var files = Directory.GetFiles(mod, "*.cs").Concat(Directory.GetFiles(Path.Combine(mod, "Network"), "*.cs")).ToArray();
            T.Check(files.Any(f => File.ReadAllText(f).Contains("PlayerStateSync.Place(wizard, _stood[slot]);")), "one is there");
            foreach (string file in files) T.Check(!ForgetsTheFlight(File.ReadAllText(file).Replace("\r\n", "\n")), Path.GetFileName(file));
            T.Check(ForgetsTheFlight("            PlayerStateSync.Place(wizard, _stood[slot]);\n"), "as it was");
            T.Check(!ForgetsTheFlight("            wizard.reqTeleLocation = _flewTo[slot];\n            PlayerStateSync.Place(wizard, _stood[slot]);\n"), "with its flight");
        }

        [Test]
        private static void AStageThatAsksForAWizardTooEarlyIsFound()
        {
            string Stage(string first, string then) => "            Pump.Add(996, \"one\", Look);\n        private void Look()\n        {\n            " + first + "\n            " + then + "\n        }\n"
                + "        private void Deeper()\n        {\n            var copy = Wizard(0);\n            if (!_on) return;\n        }\n";
            T.Equal("Look", string.Join(", ", TooEarly(Stage("var copy = Wizard(0);", "if (!_on) return;"))), "the wizard first");
            T.Equal("Look", string.Join(", ", TooEarly(Stage("var copy = GameController.playerScripts[0];", "if (!_on) return;"))), "in the game's words");
            T.Equal("Deeper", string.Join(", ", TooEarly(Stage("Deeper();", "if (!_on) return;"))), "in what it calls, as it was");
            T.Equal("", string.Join(", ", TooEarly(Stage("if (!_on) return;", "var copy = Wizard(0);"))), "the step first");
            T.Equal("", string.Join(", ", TooEarly(Stage("if (!_on) return;", "Deeper();"))), "called only in its step");
        }
    }
}

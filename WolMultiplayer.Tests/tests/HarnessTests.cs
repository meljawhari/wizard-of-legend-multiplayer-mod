using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    // What the scenarios themselves stand on.
    internal static class HarnessTests
    {
        // The word of a critical blow can come after the thing broke, which has no body then, or after the boss jumped on: the sound came from the foot, or from where he
        // was by then. So whoever plays it late says where the blow was. Those three play it on somebody who stands there still; a prop does not move.
        [Test]
        private static void TheHeavySoundComesFromWhereTheBlowWas()
        {
            string folder = Path.Combine(Repository(), "WolMultiplayer");
            var byBody = Directory.GetFiles(folder, "*.cs").Where(f => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"[ .]PlayCritical\((\w+\.)?health\)"))
                .Select(Path.GetFileName).OrderBy(f => f, StringComparer.Ordinal);
            T.Equal("PropSync.cs ThingHits.cs WizardHitSync.cs", string.Join(" ", byBody), "files that play the heavy sound where the body is by now");
        }

        // The outline tests in versus set a wizard down 5.3 units further on, and nobody told the guests that it was put there: its copy glided round the wall in between, up to 2.8 units from
        // where the host ever had it (clear-view-versus 2027-01-01_23-11-33, 36.8 s). HostPlaces.Put counts the move. The older tests keep their way, and no other file begins with it.
        private const string PutUncounted = "ArcanaMeetsProof.cs BlowOwnerProof.cs CaughtProof.cs ClearViewCostProof.cs CrateShotProof.cs CutPlaceProof.cs CutStrikesProof.cs DeadBodiesProof.cs " +
            "FarEndsProof.cs HelpersProof.cs LandingCutProof.cs MenuMomentsProof.cs MenuSweepProof.cs NoAimProof.cs OwnKicksProof.cs OwnKicksTornado.cs " +
            "RailBurstsProof.cs ReboundProof.cs RelicKindsProof.cs RoomNpcsProof.cs RoomNpcsTogether.cs ShotsMeetProof.cs ShurikensProof.cs SlamLandsProof.cs " +
            "SoakBot.cs SpikeTurnedProof.cs StunEdgeDash.cs StunEdgeProof.cs StunEdgeShort.cs SwingTurnProof.cs ThrowsLandProof.cs VersusWatchProof.cs " +
            "WardBlowsProof.cs WaveGapsProof.cs WavesMeetProof.cs WhipLashesProof.cs WindShieldProof.cs";

        private static bool PutsUncounted(string code) => Regex.IsMatch(code, @"^(?!\s*//).*\bPlaceEverywhere\(", RegexOptions.Multiline);

        [Test]
        private static void NoNewTestPutsAWizardSomewhereWithoutCountingTheMove()
        {
            var files = Directory.GetFiles(Path.Combine(Repository(), "WolMultiplayer", "AutoTest"), "*.cs").Where(file => PutsUncounted(File.ReadAllText(file))).Select(Path.GetFileName).ToList();
            T.Check(files.Contains("SoakBot.cs"), "the method is there");
            T.Equal("", string.Join(" ", files.Except(PutUncounted.Split(' '))), "use HostPlaces.Put");
            T.Equal("", string.Join(" ", PutUncounted.Split(' ').Except(files)), "no longer does, take it out of the list");
            T.Check(PutsUncounted("foreach (int slot in Party()) PlaceEverywhere(wizard, at);") && !PutsUncounted("    // PlaceEverywhere(wizard, at)") && !PutsUncounted("HostPlaces.Put(wizard, at);"), "what counts as a use");
        }

        [Test]
        private static void AFileThatCannotBeWrittenHoldsNobody()
        {
            string path = Path.GetTempFileName(), other = Path.GetTempFileName();
            try
            {
                long job;
                using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    WriteBehind.Put(path, "first");
                    job = WriteBehind.Put(path, "last");
                    WriteBehind.Put(other, null);
                    T.Check(!WriteBehind.Flush(1), "it is held, and the caller goes on");
                    T.Check(!WriteBehind.IsOver(job) && File.Exists(other), "the later ones wait for their turn");
                }
                T.Check(Wait.Until(() => WriteBehind.Flush(20), 10000), "all are written once it is free");
                T.Check(WriteBehind.IsOver(job), "over");
                T.Equal("last", File.ReadAllText(path), "in the order in which they were asked for");
                T.Check(!File.Exists(other), "deleted");
            }
            finally { File.Delete(path); File.Delete(other); }
        }

        // Each screen chooses the relic by itself, by what the shelves hold then. The one that buys must wait until all have.
        [Test]
        private static void WhatEachScreenChoosesIsBoughtOnlyOnceAllChose()
        {
            string folder = Path.Combine(Repository(), "WolMultiplayer", "AutoTest");
            var without = Directory.GetFiles(folder, "*.cs").Where(f => File.ReadAllText(f) is var text && text.Contains("RelicForSale(") && text.Contains("BuyFrom(") && !text.Contains("AllChose("))
                .Select(Path.GetFileName).OrderBy(f => f, StringComparer.Ordinal);
            // JourneyProof: only the buyer and the host choose, and nobody waits for a relic by its name. ShopSoundsProof: the first try is refused, so the shelf still stands when the last has chosen.
            T.Equal("JourneyProof.cs ShopSoundsProof.cs", string.Join(" ", without), "tests that buy a relic without waiting for the others' choice");
        }

        [Test]
        private static void AGameThatEndedWithAnErrorEndsTheOthers()
        {
            string path = Path.GetTempFileName();
            string Said() => File.Exists(path) ? File.ReadAllText(path) : "";
            var began = new DateTime(2026, 12, 28, 11, 0, 0, DateTimeKind.Utc);
            try
            {
                var host = new RunOver(Said, began);
                T.Equal("", host.Look(0f), "nobody has ended");
                File.WriteAllText(path, RunOver.Word(began.AddMinutes(12), "client", "exception ArgumentException: a\r\nb"));
                T.Equal("", host.Look(0.1f), "it does not look in every frame");
                T.Equal("client: exception ArgumentException: a  b", host.Look(1f), "who ended and why");

                string word = RunOver.Word(began.AddMinutes(12), "client", "x");
                File.WriteAllText(path, word.Substring(0, word.Length - 1));
                T.Equal("", new RunOver(Said, began).Look(0f), "a file that is still being written");
                File.WriteAllText(path, RunOver.Word(began.AddMinutes(-1), "client", "x"));
                T.Equal("", new RunOver(Said, began).Look(0f), "the file of the run before");
            }
            finally { File.Delete(path); }
            T.Equal("", new RunOver(Said, began).Look(0f), "no file");
        }

        // SweepSession.Answer throws at a '|', in the middle of a run (crate-shot 2026-12-27_20-02-44, attack-meets 2026-12-28_11-13-44).
        // So no scenario that answers has one in its texts, but for these.
        [Test]
        private static void NoAnswerOfASweepHoldsWhatPartsTheAnswers()
        {
            string[] allowed =
            {
                "string what = $\"{kind}|{id}|{slot}\";", // HelpersProof: a name of its own, never an answer
                ".Replace('|', '/')",
            };
            string folder = Path.Combine(Repository(), "WolMultiplayer", "AutoTest");
            int files = 0;
            var found = new List<string>();
            foreach (string file in Directory.GetFiles(folder, "*.cs"))
            {
                string text = File.ReadAllText(file);
                if (!Regex.IsMatch(text, @"class \w+ : SweepSession\b")) continue;
                files++;
                // It puts them together and takes them apart itself.
                text = Regex.Replace(text.Replace("\r", ""), @"abstract partial class SweepSession .*?\n    }\n", "", RegexOptions.Singleline);
                found.AddRange(text.Split('\n').Where(line => !allowed.Any(line.Contains) && HasBarInText(line)).Select(line => Path.GetFileName(file) + ": " + line.Trim()));
            }
            T.Check(files > 30, $"the sweeps were found: {files}");
            T.Equal("", string.Join("\n", found), "texts with a '|'");

            T.Check(HasBarInText("? _sentAgain + \"/\" + Ways(_sentWays) + \"|\" + Ways(_laterWays)"), "the line that ended the run is seen");
            T.Check(HasBarInText("Answer(order, $\"{a}|{b}\");"), "one between two holes too");
            T.Check(!HasBarInText("Check(\"a\", a == \"\" || b, \"c\"); // '|' parts them"), "neither an or nor a remark");
            T.Check(!HasBarInText("const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public;"), "nor flags");
        }

        // 29 December 2026: every start of a game took the keyboard from whoever typed, and what was typed opened desktop icons.
        [Test]
        private static void TestGamesRunOnADesktopOfTheirOwn()
        {
            string Script(string name) => File.ReadAllText(Path.Combine(Repository(), "scripts", name));
            T.Check(Script("launch-instance.ps1").Contains("-Desktop ([WolDesktop]::Name)"), "a test game starts on the desktop of the test games");
            T.Check(!Script("launch-instance.ps1").Contains("MainWindowHandle"), "its window is looked for there: a program sees only the windows of its own desktop");
            T.Check(Script("start-in-background.ps1").Contains("si.lpDesktop = desktop"), "the start script passes the desktop on");
            T.Check(Script("capture-window.ps1").Contains("[WolDesktop]::Print("), "pictures are taken there");
        }

        // 30 December 2026: all games of a run start together. What must be certain before a game starts stands before the first start.
        [Test]
        private static void TestEveryGameIsCheckedBeforeTheFirstStarts()
        {
            string run = File.ReadAllText(Path.Combine(Repository(), "scripts", "run-autotest.ps1"));
            int check = run.IndexOf("foreach ($inst in $plan.Instances) { Assert-Sandboxed $inst.Dir $inst.Tag }"), files = run.IndexOf("Clear-StageFiles $Lane"),
                desktop = run.IndexOf("$desktop = [WolDesktop]::Open()"), start = run.IndexOf("\"launch-instance.ps1\") -Exe"), wait = run.IndexOf("Wait-GamesUp $launched");
            T.Check(check > 0 && check < files && files < desktop && desktop < start && start < wait, $"check {check}, files {files}, desktop {desktop}, start {start}, wait {wait}");
            string launch = File.ReadAllText(Path.Combine(Repository(), "scripts", "launch-instance.ps1"));
            T.Check(launch.IndexOf("Assert-Sandboxed $gameDir") is int own && own > 0 && own < launch.IndexOf("start-in-background.ps1"), "and each once more right before its own start");
        }

        // StartTogether.OwnPace: a name that no test has any more would let its test run at the wrong pace.
        [Test]
        private static void TestsWithTheHostsOwnPaceExist()
        {
            string tests = Path.Combine(Repository(), "WolMultiplayer", "AutoTest");
            string list = Regex.Match(File.ReadAllText(Path.Combine(tests, "StartTogether.cs")), @"OwnPace =\s*\{(.*?)\};", RegexOptions.Singleline).Groups[1].Value;
            var names = Regex.Matches(Regex.Replace(list, "//.*", ""), "\"([^\"]+)\"").Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
            string all = string.Join("\n", Directory.GetFiles(tests, "*.cs").Select(File.ReadAllText).ToArray());
            string suites = string.Join("\n", Directory.GetFiles(Path.Combine(Repository(), "scripts", "suites"), "*.txt").Select(File.ReadAllText).ToArray());
            T.Check(names.Length > 5, $"{names.Length} names");
            foreach (string name in names)
                T.Check(all.Contains($"[Scenario(\"{name}\"") && Regex.IsMatch(suites, $@"(?m)^{Regex.Escape(name)}\s"), name + " is a test and in a suite");
        }

        // steam-no-overlay hurried, 60 ms of each picture, and was asked for small steps of 40 all the same: red at its first play after that check had come.
        [Test]
        private static void EachWayToJoinIsLookedAtAtThePaceOfPlayers()
        {
            string tests = Path.Combine(Repository(), "WolMultiplayer", "AutoTest");
            string Read(string file) => File.ReadAllText(Path.Combine(tests, file));
            string own = Regex.Replace(Regex.Match(Read("StartTogether.cs"), @"OwnPace =\s*\{(.*?)\};", RegexOptions.Singleline).Groups[1].Value, "//.*", "");
            foreach (string way in new[] { "menus-title TitleMenusProof.cs", "steam-invite SteamJoinProof.cs", "steam-no-overlay SteamJoinProof.cs" })
            {
                string name = way.Split(' ')[0], source = Read(way.Split(' ')[1]);
                T.Check(own.Contains($"\"{name}\"") && source.Contains($"[Scenario(\"{name}\"") && source.Contains("PatchStopCheck."), name + " joins at the pace of players and is asked");
            }
            string check = Read("PatchStopCheck.cs");
            T.Check(check.IndexOf("if (StartTogether.HostHurries) host.Note(") is int at && at > 0 && at < check.IndexOf("host.Pass(\"patches-in-small-steps\""), "a test in a hurry is not asked");
        }

        // A test that wants the host unprepared must not wait for it to be prepared, and must call its guest at a count, not at a time.
        [Test]
        private static void ATestOfAnEarlyGuestDoesNotWaitForTheHostsPatches()
        {
            string tests = Path.Combine(Repository(), "WolMultiplayer", "AutoTest");
            string Names(string what) => Regex.Match(File.ReadAllText(Path.Combine(tests, "StartTogether.cs")), what + @" =\s*\{(.*?)\};", RegexOptions.Singleline).Groups[1].Value;
            string early = Names("ComesBefore"), own = Names("OwnPace");
            var wanting = Directory.GetFiles(tests, "*.cs").Where(f => Regex.IsMatch(File.ReadAllText(f), @"\bLeastLeft = \d+")).ToArray();
            T.Check(wanting.Length >= 2, $"{wanting.Length} tests want parts left");
            foreach (string file in wanting)
            {
                string text = File.ReadAllText(file);
                T.Check(text.Contains("StartTogether.MayCall"), Path.GetFileName(file) + " calls its guest at a count");
                int least = int.Parse(Regex.Match(text, @"\bLeastLeft = (\d+)").Groups[1].Value);
                int calls = int.Parse(Regex.Match(File.ReadAllText(Path.Combine(tests, "StartTogether.cs")), @"CallsAt = (\d+)").Groups[1].Value);
                T.Check(calls >= 2 * least, $"{calls} at the call, {least} wanted");
                foreach (Match m in Regex.Matches(text, "\\[Scenario\\(\"(lobby-early[^\"]*)\""))
                    T.Check(early.Contains($"\"{m.Groups[1].Value}\"") && own.Contains($"\"{m.Groups[1].Value}\""), m.Groups[1].Value + " does not wait, and its host keeps its own pace");
            }
        }

        // The game must not know, or the comparison of sounds would hear another game: never by a volume inside it.
        [Test]
        private static void TestGamesAreSilentInTheMixerOfWindowsOnly()
        {
            string scripts = Path.Combine(Repository(), "scripts");
            T.Check(File.ReadAllText(Path.Combine(scripts, "lane-common.ps1")).Contains("\"mute-games.ps1\") -ProcessId $id"), "every started game is muted");
            T.Check(File.ReadAllText(Path.Combine(scripts, "launch-instance.ps1")).Contains("if (-not $StartOnly) { Wait-GamesUp ") &&
                    File.ReadAllText(Path.Combine(scripts, "run-autotest.ps1")).Contains("Wait-GamesUp $launched"), "both ways of starting wait for that");
            T.Check(File.ReadAllText(Path.Combine(scripts, "mute-games.ps1")).Contains(@"\\L\d+\\i[1-4]\\WizardOfLegend\.exe$"), "only the copies of the lanes, never the game of whoever plays");
            foreach (string file in Directory.GetFiles(Path.Combine(Repository(), "WolMultiplayer", "AutoTest"), "*.cs"))
                T.Check(!File.ReadAllText(file).Contains("AudioListener."), Path.GetFileName(file) + " leaves the volume of the game alone");
        }

        // A wizard that falls is in "Fall", then flies back for 0.2 s in "TeleToLoc". versus-result took the end of "Fall" for the landing and
        // found three wizards over the pit, 5 to 15 units from where they landed a moment later (2026-12-29_16-10-14_L1).
        [Test]
        private static void NoStepTakesTheEndOfAFallForTheLanding()
        {
            string folder = Path.Combine(Repository(), "WolMultiplayer", "AutoTest");
            var found = new List<string>();
            int files = 0;
            foreach (string file in Directory.GetFiles(folder, "*.cs"))
            {
                files++;
                found.AddRange(File.ReadAllText(file).Replace("\r", "").Split('\n').Where(TakesFallForAll).Select(line => Path.GetFileName(file) + ": " + line.Trim()));
            }
            T.Check(files > 100, $"the scenarios were found: {files}");
            T.Equal("", string.Join("\n", found), "ask OwnLanding.IsOnItsWay, which knows the flight too");

            T.Check(TakesFallForAll("if (Wizard(_slot)!.fsm.currentStateName != \"Fall\") _landed = here;"), "the line that was wrong is seen");
            T.Check(TakesFallForAll("if (!(wizard.fsm.currentStateName == \"Fall\")) return;"), "turned round too");
            T.Check(!TakesFallForAll("return state != \"Dead\" && state != \"Fall\" && state != \"TeleToLoc\";"), "one that names the flight is right");
            T.Check(!TakesFallForAll("bool falls = me.fsm.currentStateName == \"Fall\";"), "nor one that waits for the fall to begin");
        }

        // An enemy has no flight back: its fall is its end.
        private static bool TakesFallForAll(string line)
        {
            string code = Regex.Replace(line, @"(^|\s)//.*$", "");
            return Regex.IsMatch(code, @"!= ""Fall""|!\([^()]*== ""Fall""\)|is not ""Fall""") && !code.Contains("\"TeleToLoc\"") && !code.Contains("enemy.fsm");
        }

        // A single bar that does not stand between two names, as one between flags does.
        private static bool HasBarInText(string line) =>
            Regex.IsMatch(Regex.Replace(line, @"(^|\s)//.*$", ""), @"(?<!\|)\|(?![|=])") && !Regex.IsMatch(line, @"^[^""']*\w \| \w[^""']*$");

        // Shown.State is empty if the state before was there for a frame only, and a rule that asks it for a name then says no, though it knows the picture: a mage's volley and an
        // earth spirit (rooms-earth-2 2026-12-29_16-53-24), then an earth lancer's tremor (enemies-earth 19-51-50 and 19-55-09). StateThen always knows.
        [Test]
        private static void ARuleForPicturesAsksForTheStateThatWasThenByName()
        {
            string[] lines = File.ReadAllLines(Path.Combine(Repository(), "tools/SyncCompare/Clips.cs"));
            var named = lines.Where(line => Regex.IsMatch(line, @"\.State (==|!=|is|is not) \(?""[A-Z]")).ToArray();
            T.Check(lines.Length > 100 && named.Length == 0, "ask StateThen(game, shown): " + string.Join(" | ", named));
        }

        internal static string Repository()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent!)
                if (File.Exists(Path.Combine(dir.FullName, "AGENTS.md"))) return dir.FullName;
            throw new SkipException("the source is not beside the tests");
        }
    }
}

// A check of the game's tests that something never happened has to count how often it could have: AutoTest/NoneOf.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class ExposureTests
    {
        // Checks that only say "none", "not more than" or "all of them", and are right all the same: what else shows that there was something to judge.
        // By file and first argument of the check; the number is how many of that name there are. A new one is not in here and fails.
        private static readonly Dictionary<string, (int Count, string Why)> Fine = new Dictionary<string, (int, string)>
        {
            ["LobbyProof.cs: \"patches-go-on\""] = (1, "fails with \"nothing was tested\" before it unless 300 parts and more were left as the guest was there, and a part takes time"),
            ["HurtRelicsProof.cs: name"] = (1, "WeakerSlow fails with \"nothing was tested\" before it, unless the strong slow ran where it should, the blow was struck and the guest answered"),
            ["DashBallProof.cs: row.Name"] = (1, "the try is missed before it unless the host cut a dash whose ball flew 9 units and more and the guest was ahead as the word came; fails if the guest's ball did not burst"),
            ["FarEndsProof.cs: row.Name"] = (1, "CarriedStep misses the attempt before it unless the guest's fist carried the knight and the host's fist ended, and fails if the guest's did not end"),
            ["ArcanaMeetsProof.cs: who"] = (1, "the step notes \"no twister came\" and a guest that did not see the cast as problems"),
            ["ArcanaMeetsProof.cs: name"] = (1, "each step notes \"so nothing is tested\" as a problem if nobody was met"),
            ["ArcanaMeetsProof.cs: \"few-replays\""] = (1, "no replay is the best result; all-met counts the steps"),
            ["ArriveProof.cs: $\"together-{_level + 1}-{slot}\""] = (1, "judged only once the guest has sent the time of its arrival in this level"),
            ["SwingCutProof.cs: \"copy-was-behind\""] = (1, "swung-and-cut before it asks that the wizard swung and was hurt on this screen, and swing-before-the-cut-strikes that the swing was made after all"),
            ["CastCutProof.cs: \"no-burst\""] = (1, "thrown-here and taken-back of the same step say that the hammer or the sword was there and went"),
            ["BlowOwnerProof.cs: check"] = (1, "the enemy has to come and go on every screen first, and what is expected has grown by the defeats"),
            ["RoomNpcsTogether.cs: check"] = (1, "nobody at the deal fails before it, and WhatBothMiss asks for what both deals are for"),
            ["BossSyncProof.cs: \"called-in\""] = (1, "judged only after the host moved the wizard 1.5 units at once; the guest fails it if that never came"),
            ["BossSyncProof.cs: \"orbs-charge\""] = (1, "no orb that fired on both screens is a fault of its own"),
            ["BossDuelProof.cs: \"duel-bell\""] = (1, "before it the check fails with \"nothing was tested\", unless the game stood still in the title and a guest heard of the host's bell"),
            ["BossDuelProof.cs: \"duel-bell-hosts\""] = (1, "before it the check fails if the guest had not heard of the host's bell"),
            ["JoinStateProof.cs: \"helpers-in-their-form\""] = (1, "one place for each of the three helpers, and each is false until that helper was seen in its form"),
            ["BossSyncProof.cs: \"orbs\""] = (1, "CompareShots says \"none on the host\""),
            ["BossSyncProof.cs: \"same-states\""] = (1, "the check states asks for three states of the same list"),
            ["BossSyncProof.cs: \"armor-gone-quietly\""] = (1, "his armor has to be off by then, which only the first news of the host does; else the step fails"),
            ["BossSyncProof.cs: \"bar-gone\""] = (1, "the check boss-bar fails if his bar was never right"),
            ["RunRestoreProof.cs: \"dragon-left-plain-\" + slot"] = (1, "the same check fails if this screen never saw the arcana made stronger by the relic, and the step waits for both wizards"),
            ["CaughtProof.cs: name"] = (1, "a step in which nothing came out or nothing was touched notes that as a problem"),
            ["CoopHubProof.cs: \"camera-sound\""] = (1, "goes over every slot of the party; a missing wizard is a fault"),
            ["CoopHubProof.cs: \"distinct-ids\""] = (1, "goes over every slot of the party; a missing wizard is a fault"),
            ["CoopHubProof.cs: \"stream-consist\""] = (1, "goes over every slot of the party; a slot without news is a fault"),
            ["CoopLootPickup.cs: \"floor-coins\""] = (1, "the coins have to add up to the gold and platinum that was dropped"),
            ["CrowdCostProof.cs: \"traffic\""] = (1, "Judge fails with \"nothing was tested\" before it unless pictures and bytes were counted in both kinds of fight"),
            ["FloorBuildProof.cs: \"built-\" + rooms"] = (1, "fails with \"nothing was tested, too few\" before it under thirty floors"),
            ["FloorBuildProof.cs: \"anew-by-group\""] = (1, "judged only if there were such floors; built-* has failed if they were under thirty"),
            ["GroupBalanceProof.cs: \"all-steps\""] = (1, "the number expected is one in versus and five for each preset, never 0"),
            ["SettingsSmokeProof.cs: \"window-fits\""] = (1, "every-line-comes-on-screen before it counts the lines of the open window"),
            ["CrowdCostProof.cs: \"frame-rate\""] = (1, "Judge fails with \"nothing was tested\" before it unless pictures and bytes were counted in both kinds of fight"),
            ["CrowdCostProof.cs: \"long-pictures\""] = (1, "Judge fails with \"nothing was tested\" before it unless pictures and bytes were counted in both kinds of fight"),
            ["CrateShotProof.cs: name"] = (5, "\"nothing flew\" on either screen is a problem of its own; the silent steps ask first that the host stood still, and that its shot or sentry ended, a ball only after it has caught the knight; the falcon's asks first for a turn made on both screens"),
            ["LateTouchesProof.cs: name"] = (1, "both have to say \"at\" with a place first, the guest's has to have stood at the knight and the host's not, else the try is a miss"),
            ["EnemyKindsProof.cs: \"unused\""] = (1, "a fixed list of six names, looked up in the game's table"),
            ["EnemyParityProof.cs: \"families\""] = (1, "a fixed list of families; one that did not fight is what it finds"),
            ["FeelProof.cs: name"] = (1, "frame-rate, recording and the .samples checks ask that enough was measured; without a value it is -1"),
            ["GrabProof.cs: \"hung-corner-stands\""] = (1, "the host holds that wizard itself; hung-corner-short shows that the guest ran"),
            ["GrabProof.cs: \"hung-corner-agrees\""] = (1, "hung-corner-short shows that the guest had run away from there"),
            ["GrabProof.cs: \"hung-in-cast-stands\""] = (1, "the host holds that wizard itself; hung-in-cast-short shows that the guest moved, -casts that it was in the arcana"),
            ["GrabProof.cs: \"hung-in-cast-agrees\""] = (1, "hung-in-cast-short shows that the guest had gone away from there"),
            ["GrabProof.cs: name + \"-agrees\""] = (1, "the -moves check of the same round shows that it was dragged, -stands that something tried to"),
            ["GrabProof.cs: name + \"-catches-up\""] = (1, "judged only if the wizard was held; the -held check asks for that"),
            ["GrabProof.cs: name + \"-once\""] = (1, "the -moves check of the same round shows that it was pushed"),
            ["GrabProof.cs: name + \"-smooth\""] = (1, "the -moves check of the same round shows that it was dragged, -stands that something tried to"),
            ["HelpersProof.cs: name"] = (10, "too few shots, too few attacks that were over before a message told of them (UnheardStep.Wrong), too few landings or ways home (HelperEndsStep.Wrong), too few bursts that a death away from the body tested (BurstStep.Wrong), no helper, no strike, too few strikes of a pushed one (PushedStep.Wrong), no seeker (also HuntStep.Judge, which asks too that it rolled and that one saw somebody), too few arrows (SentryAimStep.Judge) and nothing that was set down are problems of their own"),
            ["HostileGuestProof.cs: \"host-only-types-refused\""] = (1, "a fixed list of messages; one that was never refused is a fault"),
            ["JoinStateProof.cs: \"running-statuses\""] = (1, "a status that is not there is a fault of its own"),
            ["JoinStateProof.cs: \"room-won\""] = (1, "a floor without a wave is not used, see the check floor"),
            ["LateReleaseProof.cs: \"charges-back\""] = (1, "began-too-many shows that casts were taken back, and each had cost a charge"),
            ["LeapStrikeProof.cs: StrikesThere"] = (1, "the check leaps asks for every strike on both screens"),
            ["MenuDevicesProof.cs: $\"turn{slot}.own-stands\""] = (1, "copy-follows of the same turn shows that the other one walked"),
            ["OwnHudProof.cs: \"own-\" + name"] = (1, "the test gives each wizard its own health and charge, from 0.2 up, and compares with those"),
            ["PlatStoreProof.cs: \"platinum-relic-\" + slot"] = (1, "the expected armor is above zero with this much platinum"),
            ["RelicKindsProof.cs: NameOfStep(row, caster)"] = (1, "the step notes \"proves nothing\" as a problem if the number that the row watches did not move on the host (RelicKindsPlan.Unmoved)"),
            ["ReboundProof.cs: name"] = (1, "\"nothing flew\", \"never turned\" and \"touched nobody\" are problems of their own"),
            ["RefusedAfterStand.cs: name"] = (1, "every stage has to be answered by all, and the host has to have cast once"),
            ["RelicSweepProof.cs: check"] = (1, "a wizard that was not looked at on both screens fails just before"),
            ["RoomNpcsProof.cs: check"] = (1, "WhatIsMissing notes a deal that did not do on the host what it is for"),
            ["RoomSweepProof.cs: \"room-\" + room.name"] = (1, "the guest has to describe the same room; an empty one shows only that it is empty on both"),
            ["SaveIsolationProof.cs: \"no-foreign-unlocks\""] = (1, "a fixed list; the other game proves with the same names that its save has them"),
            ["SaveIsolationProof.cs: check"] = (1, "a missing wizard is a fault, and so is any other loadout than the one expected"),
            ["SessionEndProof.cs: \"over-tcp\""] = (1, "one setting of the session that runs"),
            ["SessionEndProof.cs: \"told-at-once\""] = (1, "needs the time that the host wrote down as it quit"),
            ["SettingsSmokeProof.cs: name + \"-restored\""] = (1, "all-options-registered shows that there are options"),
            ["SettingsSmokeProof.cs: \"all-options-registered\""] = (1, "a fixed list of 15 numbers"),
            ["SettingsSmokeProof.cs: \"reset\""] = (1, "the test had switched InputDelayEqualization just before"),
            ["SisterBallsProof.cs: \"the-other-ball-flies-on\""] = (1, "a-ball-alone-ends proves that a ball at that place does end at the wizard, the-word-ends-the-first that the word was carried out"),
            ["WavesMeetProof.cs: name"] = (1, "a wave that is not on both screens, or met nothing, is a problem of its own"),
            ["WaveGapsProof.cs: name"] = (1, "no wave, not ready, or a host whose wave had no part in it is a problem of its own"),
            ["CutStrikesProof.cs: name"] = (1, "a cast that met nobody, or whose strikes had all come, is a problem of its own"),
            ["ShurikensProof.cs: name"] = (1, "a try in which no blade took it, or it did not stand still for the word, is a miss and gives no verdict"),
            ["ShurikensProof.cs: \"all-tried\""] = (1, "the steps are counted from the table; a filter that names no step fails steps-named"),
            ["ShotsMeetProof.cs: name"] = (1, "a shield or ball that is not on both screens is a problem of its own"),
            ["SmoothProof.cs: \"evenly-\" + who"] = (1, "played and shown of the same wizard ask for the way it went on both screens"),
            ["SmoothProof.cs: \"evenly-enemies\""] = (1, "enemies-ran asks for the way they went on both screens"),
            ["SmoothProof.cs: \"enemies-ran\""] = (1, "a fixed list of two kinds, each with a least way"),
            ["SpectateProof.cs: \"camera-follows\""] = (1, "judged only once the one it follows has walked away"),
            ["SpellSweepProof.cs: name"] = (1, "a cast that did not come out on both screens is a problem of its own"),
            ["StunEdgeProof.cs: \"refused-cast-waits-not\""] = (1, "refused-cast-own and -friend show that there was a press that the host refused"),
            // Two numbers alike, or a switch that is off
            ["ArcanaMeetsProof.cs: \"all-met\""] = (1, "the steps are counted from the table; a filter that names no step fails steps-named"),
            ["HeldCastsProof.cs: AtOnce"] = (1, "the step fails with \"nothing was tested\" before it, unless the word was there first in three casts or more"),
            ["BossSyncProof.cs: \"boss-died\""] = (1, "at least one death is expected"),
            ["CaughtProof.cs: \"hit-looks-\" + hit.Name"] = (1, "the sounds wanted stand in the table Hits, none of them empty"),
            ["CoopLootPickup.cs: \"platinum-kept\""] = (1, "gold-state shows the purchase, and the host's wallet is filled just before it"),
            ["CoopLootPickup.cs: \"wallets-agree\""] = (1, "gold-state asks that coins were collected"),
            ["FallenPressProof.cs: Name"] = (1, "the try is missed unless the host fired two arcs, 60 degrees apart, and the guest made the second one up"),
            ["FallenPressProof.cs: freezes ? \"freeze-lands\" : \"stun-lands\""] = (1, "the name of the state that is wanted"),
            ["FreezeProof.cs: \"followed\""] = (1, "only the guest says it; the host judges what it answered"),
            ["RelicSweepProof.cs: \"followed\""] = (1, "only the guest says it; the host judges what it answered"),
            ["GrabProof.cs: \"shove-hit-really\""] = (1, "set just before, and only the blow during the shove takes it back"),
            ["GrabProof.cs: name + \"-held\""] = (1, "where a hold is expected it has to have been there; -moves and -stands show the rest"),
            ["GrabProof.cs: name + \"-over\""] = (1, "-held of the same round shows whether it was held"),
            ["GrabProof.cs: name + \"-really\""] = (1, "set just before, and only the end of the lance during the drag takes it back"),
            ["GrowthProof.cs: \"recorder-off\""] = (1, "a setting of this run, not something that happens"),
            ["LayoutProof.cs: $\"window-{width}x{height}\""] = (1, "the size that was asked for"),
            ["LobbyEdgeProof.cs: Name(check)"] = (1, "the text that is wanted, never empty"),
            ["MenuDevicesProof.cs: \"mouse.right-click\""] = (1, "mouse.hover shows that the pointer lay on that line"),
            ["MenuDevicesProof.cs: \"mouse.panel-back\""] = (1, "mouse.settings-back shows the panel open just before"),
            ["MenuDevicesProof.cs: \"lobby.left\""] = (1, "only reached once the connection has ended, from an open lobby"),
            ["MenuDevicesProof.cs: \"hub.own-device\""] = (1, "the number of a wizard, 0 is one too"),
            ["MenuWindowsProof.cs: \"talk.world-runs\""] = (1, "four presses on the line with the focus, which OpenPause and To had to reach"),
            ["MenuWindowsProof.cs: \"language.panel\""] = (1, "compares with the game's own font"),
            ["PauseProof.cs: \"not-paused-yet\""] = (1, "acts just before: the other one is in its menu, and world-runs-one-paused has watched the world"),
            ["PauseProof.cs: \"sound-goes-on\""] = (1, "the same moment as not-paused-yet"),
            ["PauseProof.cs: \"no-pause-after-drop\""] = (1, "world-runs-after-drop has watched the world for the same time"),
            ["PingEmoteProof.cs: \"off-sends-nothing\""] = (1, "the same call sends in the steps before it, with the option on"),
            ["RefusedAfterStand.cs: \"all-after-stand\""] = (1, "counts the rows of a fixed table"),
            ["RunRestoreProof.cs: \"shelves-open\""] = (1, "waits for the shelves first; the check sold shows the other state"),
            ["RunRestoreProof.cs: \"shop-stays-hidden\""] = (1, "the wizard touches the shop on the line before"),
            ["RunRestoreProof.cs: \"count-is-the-hosts\""] = (1, "the test had raised the number by one just before"),
            ["ScenarioGates.cs: \"rendezvous\""] = (1, "the number of guests of this run"),
            ["SessionEndProof.cs: \"resume-is-not-confirm\""] = (1, "reached only after the pause menu had been open over the summary"),
            ["SessionEndProof.cs: \"message-closed\""] = (1, "its Back was found and chosen, else the step ends"),
            ["ShotsMeetProof.cs: \"all-tried\""] = (1, "the steps are counted from the table; a filter that names no step fails steps-named"),
            ["SignatureGlowProof.cs: name"] = (1, "the text that is wanted, never empty"),
            ["TutorialPathProof.cs: check"] = (1, "the whole save as text, never empty"),
            ["TutorialPathProof.cs: \"guests-free\""] = (1, "said once, after the first guest has walked while the host was reading"),
            ["Versus3PProof.cs: \"match-proven\""] = (1, "reached only after the rounds; the host confirms them"),
            ["WallRisesProof.cs: \"stands-still\""] = (1, "the other checks of the run show the wall that rose beside it"),
            ["WavesMeetProof.cs: \"all-tried\""] = (1, "the steps are counted from the table; a filter that names no step fails steps-named"),
            ["WaveGapsProof.cs: \"all-tried\""] = (1, "the steps are counted from the table; a filter that names no step fails steps-named"),
            ["CutStrikesProof.cs: \"all-tried\""] = (1, "the steps are counted from the table; a filter that names no step fails steps-named"),
        };

        private const string Name = @"[\w.\[\]!]+(?:\([\w.]*\)[\w.]*)*";
        // Two numbers that are alike: also if both are 0. A constant or a text on one side is what was wanted.
        private const string Counter = @"(?!(?:true|false|null)\b)(?:[a-z_]\w*|[\w.]+\.(?:Cuts|Count|Length)|[\w.]+\.[a-z_]\w*)";
        private static readonly Regex None = new Regex(@"^(?:" + Name + @" (?:== 0|<= 0|< 1)|0 (?:==|>=) " + Name + @"|1 > " + Name + @"|NetManager\.HandlerFaults == \w+|![\w.\[\]]+\.Any\(.*\)|![\w.\[\]]+|" + Counter + @" == " + Counter + @")$", RegexOptions.Singleline);
        private static readonly Regex Some = new Regex(@"^(?:" + Name + @" (?:!= 0|> 0|>= 1)|0 (?:!=|<) " + Name + @"|[\w.\[\]]+\.Any\(.*\))$", RegexOptions.Singleline);
        private static readonly Regex All = new Regex(@"\b(?:All|TrueForAll)\(");
        private static readonly Regex AtMost = new Regex(@"(?<![=<])<=? "), AtLeast = new Regex(@"(?<![=>])>=? ");

        // Up to the bracket that closes the one before "from", without what stands in quotes. Its parts at the outermost level are split at "at".
        private static List<string> Parts(string code, int from, string at, out int end)
        {
            var parts = new List<string>();
            var part = new System.Text.StringBuilder();
            int depth = 0;
            for (end = from; end < code.Length; end++)
            {
                char c = code[end];
                if (c == ')' && depth == 0) break;
                if ("([{".IndexOf(c) >= 0) depth++;
                else if (")]}".IndexOf(c) >= 0) depth--;
                if (depth == 0 && string.CompareOrdinal(code, end, at, 0, at.Length) == 0)
                {
                    parts.Add(part.ToString().Trim());
                    part.Length = 0;
                    end += at.Length - 1;
                }
                else part.Append(c);
            }
            parts.Add(part.ToString().Trim());
            return parts;
        }

        private static List<string> Terms(string condition, string at) => Parts(condition + ")", 0, at, out _);

        // A term that does not hold if there was nothing at all.
        private static bool Proves(string term) => !None.IsMatch(term) && !All.IsMatch(term) && !(AtMost.IsMatch(term) && !AtLeast.IsMatch(term));

        private static bool IsEmpty(string condition) => Terms(condition, "&&").TrueForAll(term => !Proves(term));

        // "if (condition) Fail(...); else Pass(...)": it passes if none of these is so.
        private static bool IsEmptyElse(string condition) =>
            Terms(condition, "||").TrueForAll(term => Some.IsMatch(term) || AtLeast.IsMatch(term) && !AtMost.IsMatch(term) && !term.Contains("&&"));

        private static readonly Regex Checks = new Regex(@"\b(?:Check|Say|Decide)\("), Ifs = new Regex(@"\bif \(");
        private static readonly Regex Passes = new Regex(@"\G\)\s*\{?\s*(?:\w+\.)?Pass\("), Fails = new Regex(@"\G\)\s*\{?\s*(?:\w+\.)?Fail\([^;]*;\s*\}?\s*else\s*\{?\s*(?:\w+\.)?Pass\(");

        // The checks in this code that also pass when there was nothing to judge: name and condition of each.
        private static IEnumerable<KeyValuePair<string, string>> Uncounted(string code)
        {
            code = Regex.Replace(code.Replace("\r\n", "\n"), @"(?m)^\s*//.*$", "");
            // What stands in quotes can hold brackets, commas and signs. The name of a check is read from the code as it was.
            string bare = Regex.Replace(code, "\"(?:[^\"\\\\\n]|\\\\.)*\"", m => "\"" + new string('_', m.Length - 2) + "\"");
            foreach (Match check in Checks.Matches(bare))
            {
                int from = check.Index + check.Length;
                var parts = Parts(bare, from, ",", out _);
                if (parts.Count < 3 || Regex.IsMatch(parts[0], @"^(?:string|IScenarioHost) \w+$") || !IsEmpty(parts[1])) continue;
                yield return new KeyValuePair<string, string>(FirstArgument(code, bare, from), parts[1]);
            }
            foreach (Match one in Ifs.Matches(bare))
            {
                int from = one.Index + one.Length;
                string condition = Parts(bare, from, "\0", out int end)[0];
                Match then = Passes.Match(bare, end);
                bool empty = then.Success && IsEmpty(condition);
                if (!then.Success)
                {
                    then = Fails.Match(bare, end);
                    empty = then.Success && IsEmptyElse(condition);
                }
                if (empty) yield return new KeyValuePair<string, string>(FirstArgument(code, bare, then.Index + then.Length), condition);
            }
        }

        private static string FirstArgument(string code, string bare, int from)
        {
            int length = Parts(bare, from, ",", out _)[0].Length;
            while (char.IsWhiteSpace(code[from])) from++;
            return code.Substring(from, length);
        }

        [Test]
        private static void ACheckForNoneSaysOfHowMany()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var found = new Dictionary<string, List<string>>();
            foreach (string file in Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs"))
                foreach (var one in Uncounted(File.ReadAllText(file)))
                {
                    string key = Path.GetFileName(file) + ": " + one.Key;
                    if (!found.TryGetValue(key, out var conditions)) found[key] = conditions = new List<string>();
                    conditions.Add(one.Value);
                }
            var open = found.Where(one => one.Value.Count != (Fine.TryGetValue(one.Key, out var fine) ? fine.Count : 0));
            T.Equal("", string.Join("\n", open.Select(one => $"{one.Key}, {one.Value.Count} times: {string.Join("; ", one.Value)}")),
                "these pass too if there was nothing to judge. Use NoneOf.None, ask for a count above zero, or say in Fine what proves it");
            T.Equal("", string.Join("; ", Fine.Keys.Where(key => !found.ContainsKey(key))), "in Fine, but no longer in the tests");
            T.Equal("", string.Join("; ", Fine.Where(fine => fine.Value.Why.Length < 20).Select(fine => fine.Key)), "in Fine without a reason");
        }

        [Test]
        private static void TheWaysToWriteSuchACheckAreFound()
        {
            foreach (string code in new[]
            {
                "Check(\"a\", _own == 0, $\"{_own}\");",
                "Test.Check(Name(\"a\"), _own == 0 && Things.Lost.Count == 0,\n    \"\");",
                "Check(\"a\", MenuUse.OpenNow().Count == 0, \"\");",
                "Check(\"a\", NetManager.HandlerFaults == _before, \"\");",
                "if (_own == 0) _host.Pass(\"a\", \"\");",
                "if (_own == 0)\n{\n    Pass(\"a\", \"\");",
                "if (_own > 0) Test.Fail(\"a\", \"\");\nelse Test.Pass(\"a\", \"\");",
                // Lists of what was wrong
                "Check(\"a\", problems.Count == 0, \"\");",
                "if (wrong.Length == 0) _host.Pass(\"a\", \"\");",
                "if (found.Length > 0) Test.Fail(\"a\", \"\");\nelse Test.Pass(\"a\", \"\");",
                // Limits
                "Check(\"a\", _flew < Allowed, \"\");",
                "Check(\"a\", Math.Abs(late[slot]) <= allowed, \"\");",
                "Check(\"a\", _back <= Most && Vector2.Distance(a, b) < Near, \"\");",
                "if (off <= Slack) _host.Pass(\"a\", \"\");",
                "if (off > Slack) _host.Fail(\"a\", \"\"); else _host.Pass(\"a\", \"\");",
                // Two numbers alike, or only a switch that is off
                "Check(\"a\", Joins.Cuts == _cuts && !_late, \"\");",
                "Check(\"a\", !_late, \"\");",
                // All of nothing
                "Check(\"a\", _went.All(went => went > Least), \"\");",
                "if (Array.TrueForAll(_waves, wave => wave.cleared)) { _host.Pass(\"a\", \"\");",
                // Other ways to say none
                "Check(\"a\", !_seen.Any(one => one.Lost), \"\");",
                "Check(\"a\", _own < 1, \"\");",
                "Check(\"a\", 0 == _own, \"\");",
                "Check(\"a\", _own <= 0, \"\");",
                "Check(Name(\"a\", 2), _own == 0, \"\");",
                "Check($\"a, {b}\", _own == 0, \"\");",
                "if (_seen.Any(one => one.Lost)) Test.Fail(\"a\", \"\"); else Test.Pass(\"a\", \"\");",
            })
                T.Equal(1, Uncounted(code).Count(), code);
            foreach (string code in new[]
            {
                "Check(\"a\", _own == 0 && _seen > 0, \"\");",
                "if (watch.Wrong == 0 && looks > 1) Test.Pass(\"a\", \"\");",
                "if (_own == 0) return;",
                "// Check(\"a\", _own == 0, \"\");",
                "Check(\"a\", _heard && _jump < Longest, \"\");",
                "Check(\"a\", _moved > Least && _jump < Longest, \"\");",
                "Check(\"a\", _dash == Dashes && _went.All(went => went > Least), \"\");",
                "Check(\"a\", _seen.Any(one => one.Here), \"none == 0\");",
                "private void Check(string name, bool good, string detail)",
            })
                T.Equal(0, Uncounted(code).Count(), code);
            T.Equal("$\"a, {b}\"", Uncounted("Check($\"a, {b}\", _own == 0, \"\");").Single().Key, "the name as it stands in the code");
        }

        [Test]
        private static void NoneOfNothingIsNoPass()
        {
            var said = new Said();
            said.None("a", 0, 7, "names were cut off");
            said.None("b", 2, 7, "names were cut off");
            said.None("c", 0, 0, "names were cut off");
            said.None("d", 0, 0, "names were cut off", "only one name here");
            said.None("e", 1, 0, "names were cut off", "only one name here");
            said.None("f", 0, 3, "names were cut off", "only one name here");
            T.Equal("pass a 0 of 7 names were cut off|fail b 2 of 7 names were cut off|fail c proves nothing: 0 of 0 names were cut off|"
                + "note d not judged: only one name here|fail e 1 of 0 names were cut off|pass f 0 of 3 names were cut off", string.Join("|", said.Lines), "what is said");
        }

        [Test]
        private static void AStepSaysWhatNeverCame()
        {
            var seen = new Moments();
            T.Equal("nothing", seen.Tried, "at first");
            T.Equal("proves nothing: no kill came about (tried: nothing)", seen.NeverCame(new[] { "kill" }), "nothing at all");
            seen.Saw("kill");
            seen.Saw("kill");
            seen.Saw("cast");
            T.Equal("cast 1, kill 2", seen.Tried, "what was seen");
            T.Equal(null, seen.NeverCame(new[] { "kill", "cast" }), "both came");
            T.Equal(null, seen.NeverCame(new string[0]), "needs nothing");
            T.Equal("proves nothing: no heal and no hurt came about (tried: cast 1, kill 2)", seen.NeverCame(new[] { "heal", "kill", "hurt" }), "one was there");
        }

        // Waits that can end by something else than what they wait for (the enemy is dead, the time is up), and loops that end by the clock. Moments does not
        // hear of those, so the step has to ask itself which of the two it was. By file: how many, and how it does.
        private static readonly Dictionary<string, (int Count, string Why)> OtherEnds = new Dictionary<string, (int, string)>
        {
            ["AttackMeetsProof.cs"] = (7, "struck, killed, free and byWalls are asked for in the verdict, and a fault that was caught fails the step"),
            ["BlowOwnerProof.cs"] = (1, "the checks ask for damage and charge of every wizard"),
            ["CaughtProof.cs"] = (1, "moves the knight for a fixed time; no cluster of swords on the host is a fault of its own"),
            ["GameplayClips.cs"] = (3, "it makes pictures and proves nothing of the mod: a scene ends with the fight or by its time, and who looks at the pictures chooses"),
            ["FloorBuildProof.cs"] = (1, "built-* fails with \"nothing was tested, too few\" if the time was up before thirty floors of each number of rooms were built"),
            ["CoffinBlocksProof.cs"] = (1, "without the blow in the jump there are not the blocks that Compare asks for"),
            ["AttackMeetsFalls.cs"] = (2, "killed is asked for right after, and a try without it does not count; a boss that never got up again fails the verdict by its time"),
            ["AttackMeetsGlow.cs"] = (2, "second, ready and killed are asked for right after, and so is what each screen saw: a try without them does not count, and without a good try the step fails"),
            ["AttackMeetsLeap.cs"] = (1, "that it began and leapt is asked for right after: a try without them does not count, and without a good try the step fails"),
            ["AttackMeetsDistance.cs"] = (2, "whether the stab met anybody is asked for right after, and the stabs on both screens are counted: a try without them does not count, and without a good try the step fails"),
            ["AttackMeetsRests.cs"] = (1, "a rest that is over by itself: which attack came next is asked right after, a try with another one does not count, and without a good try the case fails"),
            ["CooldownEdgeProof.cs"] = (1, "a row that a long picture broke off is begun anew; the last row is judged in any case, and has to have every cast"),
            ["TitleLinesProof.cs"] = (1, "a line that opens nothing fails the check right after it, which names what it should have opened"),
            ["CrossingProof.cs"] = (1, "an attack of which nothing was seen, or that never came as far as the wizard, fails"),
            ["GroundAimsProof.cs"] = (3, "a held shot is watched until it ends or its time is over, and the verdict asks how far it came; a pause between two shots waits for nothing else; the enemy looks for a way by itself or may be sent off, the next line asks which; the verdict asks both screens for what they found"),
            ["GrowthProof.cs"] = (7, "lets time pass on a floor while it measures, or waits with Until, which throws Failed too; whoever leaves or loses the others throws Failed; nobody joining again in the own room is noted, and the runs before are counted"),
            ["LastCastProof.cs"] = (1, "the check asks for what both sides made, taken back and left"),
            ["LastShotsEnds.cs"] = (1, "a try whose moment did not come says \"no try\" and fails its case"),
            ["LastShotsLong.cs"] = (1, "a try whose moment did not come says \"no try\" and fails its case"),
            ["LastShotsNobody.cs"] = (2, "a try whose moment did not come says \"no try\" and fails its case"),
            ["LastShotsDying.cs"] = (1, "whether the attack was over before its moment is asked right after, a try whose moment did not come says \"no try\" and why, and fails its case"),
            ["LastShotsProof.cs"] = (19, "a try whose moment did not come says \"no try\" and fails its case"),
            ["MenuDevicesProof.cs"] = (1, "holds the button for a second and counts the changes, of which there has to be one"),
            ["MenuMomentsProof.cs"] = (6, "each asks for the same thing again after it, and notes a problem of that event"),
            ["MenuSweepProof.cs"] = (6, "each asks for the same thing again after it, and notes a problem of that menu"),
            ["MissileCloudProof.cs"] = (1, "watches for a fixed time; the check asks for missiles on the host"),
            ["MomentsProof.cs"] = (1, "a shielded wizard is noted in _why, and the cell counts as not reached"),
            ["RelicSweepProof.cs"] = (8, "what still moves is found by the comparison; a drop that nobody was told of is a problem; the moment of a relic is counted, and NeverCame asks for it"),
            ["RoomNpcsProof.cs"] = (6, "no deal in time fails, nor a cut before anything was paid, and WhatIsMissing asks for what the deal is for"),
            ["RoomNpcsTogether.cs"] = (2, "\"not both came as far as the deal\" fails, and so does whoever still stands in the talk"),
            ["SceneSkipProof.cs"] = (1, "_arrived is asked for right after it"),
            ["ShotsApartProof.cs"] = (2, "both let the host's pictures take long for a fixed time, and then ask for every sword; one also for pictures in which the first storm stood back, the other how long the storm took"),
            ["SoakBot.cs"] = (5, "bots fight for a time and the script ends the fight; a wait for what the fight is for stands in the scenario. Not every screen dressed: the check builds counts them"),
            ["SpellSweepProof.cs"] = (1, "Within itself, which tells Moments"),
            ["TargetGoneProof.cs"] = (1, "lets the attack be seen for a moment, and nothing hangs on its end: what each side went for as it began is asked of the guest right after, and no answer or no goal fails"),
            ["StunEdgeBurst.cs"] = (1, "a press before all were ready to watch: the verdict asks every screen for its casts"),
        };

        private static readonly Regex Waits = new Regex(@"(?<![\w.])(?:Within|Until)\("), ByClock = new Regex(@"\b(?:while|for) \([^\n]*\bTime\.\w+ <[^\n]*");
        private static readonly Regex Gone = new Regex(@"^[\w.]+ == null$"); // it is dead or over: the same end
        private static readonly Regex Returns = new Regex(@"\breturn (?!false;)([^;]*);");

        // The conditions of such waits in this code.
        private static IEnumerable<string> WaitsWithAnotherEnd(string code)
        {
            code = Regex.Replace(code.Replace("\r\n", "\n"), @"(?m)^\s*//.*$|(?<=[;{}] )//.*$", "");
            string bare = Regex.Replace(code, "\"(?:[^\"\\\\\n]|\\\\.)*\"", m => "\"" + new string('_', m.Length - 2) + "\"");
            foreach (Match wait in Waits.Matches(bare))
            {
                string done = Parts(bare, wait.Index + wait.Length, ",", out _).Find(part => part.StartsWith("() =>", StringComparison.Ordinal)) ?? "";
                string body = done.Length > 5 ? done.Substring(5).Trim() : "";
                var ends = body.StartsWith("{", StringComparison.Ordinal) ? Returns.Matches(body).Cast<Match>().Select(m => m.Groups[1].Value).ToList() : new List<string> { body };
                if (ends.Count > 1 || ends.Count == 1 && Terms(ends[0], "||").Count(end => !Gone.IsMatch(end)) > 1) yield return Regex.Replace(body, @"\s+", " ");
            }
            foreach (Match loop in ByClock.Matches(bare)) yield return loop.Value;
        }

        [Test]
        private static void AWaitSaysWhetherItsMomentCame()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var found = new Dictionary<string, List<string>>();
            var bad = new List<string>();
            foreach (string file in Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs"))
            {
                string name = Path.GetFileName(file), code = File.ReadAllText(file);
                var waits = WaitsWithAnotherEnd(code).ToList();
                if (waits.Count > 0) found[name] = waits;
                foreach (Match reason in Regex.Matches(code, @"(?:orNot: |string OwnTries => )""((?:[^""\\]|\\.)*)"""))
                    if (reason.Groups[1].Length < 20 && !code.Contains("virtual string OwnTries")) bad.Add(name + ": " + reason.Value);
                // The tries are counted by the scenario itself, so it has to have a word for one that met nothing.
                if (code.Contains("override string OwnTries") && !Regex.Matches(code, "\"(?:[^\"\\\\\n]|\\\\.)*\"").Cast<Match>().Any(text => Moments.SaysNothing(text.Value) || text.Value.Contains("never")))
                    bad.Add(name + ": OwnTries, but it never says that a try met nothing");
            }
            var open = found.Where(one => one.Value.Count != (OtherEnds.TryGetValue(one.Key, out var known) ? known.Count : 0));
            T.Equal("", string.Join("\n", open.Select(one => $"{one.Key}, {one.Value.Count} times:\n  {string.Join("\n  ", one.Value)}")),
                "these waits can end without what they wait for, and nobody hears of it. Wait for the one thing with Within, or say in OtherEnds how the step tells");
            T.Equal("", string.Join("; ", OtherEnds.Keys.Where(key => !found.ContainsKey(key))), "in OtherEnds, but no longer in the tests");
            T.Equal("", string.Join("; ", OtherEnds.Where(one => one.Value.Why.Length < 20).Select(one => one.Key).Concat(bad)), "without a reason");
        }

        [Test]
        private static void TheWaysToWaitForSomethingElseAreFound()
        {
            foreach (string code in new[]
            {
                "yield return Within(LimitSec, () => !Lives(enemy) || _shot != null);",
                "yield return Until(\"a\", 5f, () => Done() || Time.unscaledTime > limit);",
                "yield return Within(LimitSec, () =>\n{\n    if (!Lives(enemy)) return true; // hit before\n    if (!IsHidden(enemy)) return false;\n    return told = true;\n});",
                "yield return Within(LimitSec, () =>\n{\n    Look();\n    return _gone || _seen;\n});",
                "while (Time.unscaledTime < until) yield return null;",
                "for (float end = Time.time + 1f; Time.time < end;)",
            })
                T.Equal(1, WaitsWithAnotherEnd(code).Count(), code);
            foreach (string code in new[]
            {
                "yield return Within(LimitSec, () => _shot != null && (_a || _b));",
                "yield return Within(LimitSec, AllFree);",
                "yield return Within(LimitSec, () => enemy == null || enemy.IsDead);",
                "yield return Until(\"a || b\", 5f, () => _shot != null);",
                "yield return Within(LimitSec, () =>\n{\n    if (!Told()) return false;\n    Blow(enemy);\n    return true;\n});",
                "// yield return Within(LimitSec, () => _a || _b);",
            })
                T.Equal(0, WaitsWithAnotherEnd(code).Count(), code);
        }

        [Test]
        private static void AMomentThatNeverCameIsNoPass()
        {
            string Told(Action<Said, Moments> run)
            {
                var said = new Said();
                run(said, said.Moments);
                said.Moments.Tell(said);
                return string.Join("|", said.Lines);
            }
            T.Equal("", Told((_, moments) => T.Equal(null, moments.Judge("a", true, ""), "a pass")), "nothing was waited for");
            T.Equal("note moment-came each of the 2 that were waited for", Told((_, moments) => { moments.Came(); moments.Came(); }), "all came");
            T.Equal("fail moment-came not in 1 checks: brooms", Told((_, moments) =>
            {
                moments.InVain("_broom != null");
                T.Equal("proves nothing, waited in vain for _broom != null. Else it had passed: 0 / 0", moments.Judge("brooms", true, "0 / 0"), "a pass");
                T.Equal(null, moments.Judge("next", true, "3 / 3"), "it is told once");
            }), "a pass without its moment");
            T.Equal("", Told((_, moments) => { moments.InVain("x"); moments.Judge("a", false, "3 on the host, 2 on the guest"); }), "a fault of the mod stays one");
            foreach (string detail in new[] { "nothing was tested: no shot", "0 / 0 (no try: begun True)", "not tested: it never flew", "proves nothing: 0 of 0", "moment not reached: too late" })
                T.Equal("fail moment-came not in 1 checks: a", Told((_, moments) => moments.Judge("a", false, detail)), detail);
            T.Equal("", Told((_, moments) => { moments.InVain("x"); moments.Forget(); moments.Judge("a", true, ""); }), "it was tried again");
            T.Equal("fail moment-came not in 1 checks: after the last check, for x", Told((_, moments) => moments.InVain("x")), "nothing was judged after it");
        }

        // Enemy.Start fills the health up in the first frame. The steps last-blow and after-death of caught set it to 1 right after Enemy.Spawn: every knight had 190 again and outlived
        // the touch that was to kill it, and last-blow passed all the same (found 2026-12-30). arcana-meets had had the same before.
        [Test]
        private static void AnEnemyIsMadeWeakOnlyOnceItHasBegun()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            T.Equal("", string.Join("; ", Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs")
                .SelectMany(file => WeakTooSoon(File.ReadAllLines(file)).Select(line => $"{Path.GetFileName(file)} {line}"))), "its first frame fills it up again: wait before");
            T.Equal("3", string.Join(" ", WeakTooSoon(new[] { "    yield return Wait(1f);", "    var knight = Enemy.Spawn(\"Knight\", at);", "    knight.health.CurrentHealthValue = 1;" })), "at once");
            T.Equal("", string.Join(" ", WeakTooSoon(new[] { "    var knight = Enemy.Spawn(\"Knight\", at);", "    yield return Wait(1f);", "    knight.health.CurrentHealthValue = 1;" })), "after a wait");
        }

        // FreeCooldownsAtLowHealth waits after a blow until the health changes, also after one that took none. A test that then fells its wizard by the health alone sets it off on the host only, and
        // the guest rightly shows nothing (playthrough-earth 2026-12-30_17-08-13, by-hand 2027-01-02_14-16-06). So HurtRelics.ForgetBlow stands before it wherever a wizard may carry a relic by chance.
        private static readonly Dictionary<string, string> NoRelicByChance = new Dictionary<string, string>
        {
            { "ArrowsProof.cs", "gives two relics by name" },
            { "AttackMeetsProof.cs", "gives the ring by name" },
            { "BossDuelProof.cs", "no relics" },
            { "FallenPressProof.cs", "arcana only" },
            { "HealthReturnsProof.cs", "gives the ring by name" },
            { "HostCountsProof.cs", "gives its relics by name" },
            { "LastCastProof.cs", "no relics" },
            { "LayoutProof.cs", "gives two relics by name" },
            { "MomentsProof.cs", "gives the relic of its cell by name" },
            { "RoundBellProof.cs", "no relics" },
            { "RunRestoreProof.cs", "gives its relics by name" },
            { "SessionEndProof.cs", "no relics" },
            { "SpectateProof.cs", "gives its relics by name" },
        };

        [Test]
        private static void WhoFellsAWizardEndsItsWaitForABlowFirst()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var open = Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs").Where(file => FelledWithoutABlow(File.ReadAllLines(file)).Any()).Select(file => Path.GetFileName(file)).ToList();
            T.Equal("", string.Join("; ", open.Where(file => !NoRelicByChance.ContainsKey(file))), "HurtRelics.ForgetBlow before it, or a line in NoRelicByChance");
            T.Equal("", string.Join("; ", NoRelicByChance.Keys.Where(file => !open.Contains(file))), "a line of NoRelicByChance that nothing needs");
            const string health = "    p.health.CurrentHealthValue = 0; // why", dead = "    p.fsm.ChangeState(\"Dead\", false);";
            T.Equal("1", string.Join(" ", FelledWithoutABlow(new[] { health, dead })), "without it");
            T.Equal("", string.Join(" ", FelledWithoutABlow(new[] { "    HurtRelics.ForgetBlow(p);", health, dead })), "with it");
            T.Equal("", string.Join(" ", FelledWithoutABlow(new[] { health, "    Count();" })), "an enemy's health");
        }

        private static IEnumerable<int> FelledWithoutABlow(string[] lines)
        {
            for (int i = 0; i + 1 < lines.Length; i++)
                if (System.Text.RegularExpressions.Regex.IsMatch(lines[i], @"\.CurrentHealthValue = 0;") && System.Text.RegularExpressions.Regex.IsMatch(lines[i + 1], @"\.ChangeState\((""Dead""|DeadState)")
                    && (i == 0 || !lines[i - 1].Contains("HurtRelics.ForgetBlow("))) yield return i + 1;
        }

        private static IEnumerable<int> WeakTooSoon(string[] lines)
        {
            bool fresh = false;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
                if (lines[i].Contains("yield return") || lines[i].StartsWith("        private ", StringComparison.Ordinal)) fresh = false;
                if (System.Text.RegularExpressions.Regex.IsMatch(lines[i], @"\bEnemy\.Spawn\(|\bFoe\(")) fresh = true;
                if (fresh && System.Text.RegularExpressions.Regex.IsMatch(lines[i], @"\.CurrentHealthValue = \d+;")) yield return i + 1;
            }
        }

        private sealed class Said : IScenarioHost
        {
            internal readonly List<string> Lines = new List<string>();
            public bool IsHostRole => true;
            public string ScenarioName => "";
            public void Pass(string check, string detail) => Lines.Add($"pass {check} {detail}");
            public void Fail(string check, string detail) => Lines.Add($"fail {check} {detail}");
            public void FailForAll(string check, string detail) => Fail(check, detail);
            public void Note(string name, string detail) => Lines.Add($"note {name} {detail}");
            public void Finish() { }
            public bool Wants(string step) => true;
            public bool OnlySome => false;
            public int Times => 1;
            public bool StepsAreThere(IEnumerable<string> steps) => true;
            public Moments Moments { get; } = new Moments();
        }
    }
}

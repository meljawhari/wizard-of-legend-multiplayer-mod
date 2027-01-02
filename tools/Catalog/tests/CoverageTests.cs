using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Emit;

namespace SyncCompare.Tests
{
    internal static class CoverageTests
    {
        private const string Run1 = "2026-01-01_10-00-00_L0_one", Run2 = "2026-01-02_10-00-00_L0_two";

        // A repository root with a catalog and no runs yet.
        private sealed class Root : IDisposable
        {
            internal readonly string Dir = Path.Combine(Path.GetTempPath(), "catalog-tests-" + Guid.NewGuid().ToString("N"));

            internal Root(string more = "")
            {
                Write("autotest-runs/catalog/catalog.tsv", string.Join("\n", "kind\tid\tsource",
                    "enemy\tKnight\tgame", "enemy\tArcher\tgame", "enemy\tGhost\tgame", "enemy\tUnused\tgame",
                    "boss\tIceBoss\tcode", "item-class\tOldBoots\tnever created",
                    "skill\tFireball\tgame", "item\tAnchor\tgame", "item\tBoots\tgame",
                    "scene\tFloor1\tcode", "room\tRoom2\tgame", "room\tRoom9\tgame", "ui-class\tPauseMenu\tcode") + "\n" + more);
                Write("coverage/not-synced.tsv", "# comment\nenemy\tUnused\tthe game never creates it\n");
            }

            internal void Write(string path, string text)
            {
                string file = Path.Combine(Dir, path);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, text);
            }

            internal void AddRun(string run, Session session)
            {
                Write($"autotest-runs/{run}/recordings_host/a.wolrec", session.HostText());
                Write($"autotest-runs/{run}/recordings_client2/a.wolrec", session.GuestText());
            }

            internal string Cache => Path.Combine(Dir, "autotest-runs", "coverage", "runs-cache.tsv");

            internal int Run(string? since, bool look)
            {
                var console = Console.Out;
                Console.SetOut(TextWriter.Null);
                try { return Coverage.Run(Dir, since, look); }
                finally { Console.SetOut(console); }
            }

            internal int CodeOnly()
            {
                var console = Console.Out;
                Console.SetOut(TextWriter.Null);
                try { return Coverage.Run(Dir, null, look: false, onlyCode: true); }
                finally { Console.SetOut(console); }
            }

            internal string[] Checklist(string? since = null)
            {
                T.Check(Run(since, true) == 0, "a look has exit code 0");
                return File.ReadAllLines(Path.Combine(Dir, "autotest-runs", "coverage", "checklist.md"));
            }

            public void Dispose() => Directory.Delete(Dir, true);
        }

        private static void Has(string[] lines, string start) =>
            T.Check(lines.Any(l => l.StartsWith(start)), $"no line \"{start}\" in:\n" + string.Join("\n", lines));

        [Test]
        private static void CountsWhatBothRecordingsName()
        {
            using var root = new Root();
            var session = new Session();
            foreach (var e in session.Host.Concat(session.Guest).Where(e => e.Kind == "esp"))
                if (e.Key == "1") e.F[0] = "IceBoss";
                else if (e.Key == "2") e.F[0] += " (1)";
            root.AddRun(Run1, session);
            root.Write($"autotest-runs/{Run1}/verdict.txt", "VERDICT: PASS");
            root.Write($"autotest-runs/{Run1}/coverage_host.txt", "menu.PauseMenu\n");
            var lines = root.Checklist();
            foreach (string id in new[] { "Knight", "Archer", "IceBoss", "Fireball", "Anchor", "Boots", "Floor1" })
                Has(lines, $"- [x] {id} - {Run1}");
            Has(lines, "- [ ] PauseMenu"); // the host's tag alone
            Has(lines, "- [~] Room2 - built on both, its own check has not passed");
            Has(lines, "- [-] OldBoots - left out: not in the game's lists");
            Has(lines, "- [ ] Ghost");
            Has(lines, "- [ ] Room9");
            Has(lines, "- [-] Unused - left out: the game never creates it");
            Has(lines, "- Bosses: 1 tested, 0 not (0 of them seen), 0 left out on purpose, of 1");
            T.Check(!lines.Any(l => l.Contains("Archer (1)")), "the number of a copy is not part of the name");
        }

        private static string Line(string text) =>
            $"[{(text.StartsWith("PASS") ? "Info " : "Error")} : Mod] [AUTOTEST] {text}\n";

        [Test]
        private static void AThingsOwnCheckCountsInARunThatPassed()
        {
            using var root = new Root();
            string transcript = $"autotest-runs/{Run1}/transcript_host.txt", verdict = $"autotest-runs/{Run1}/verdict.txt";
            root.Write(transcript, Line("PASS menu.PauseMenu host and guest") + Line("PASS menu-load.Other x") + Line("PASS room-Room9 props stand"));
            root.Write(verdict, "VERDICT: FAIL");
            var lines = root.Checklist();
            Has(lines, "- [~] PauseMenu");
            Has(lines, "- [~] Room9");
            root.Write(verdict, "VERDICT: PASS");
            lines = root.Checklist();
            Has(lines, $"- [x] PauseMenu - {Run1} (co-op; slot 0, 1)");
            Has(lines, $"- [x] Room9 - {Run1}");
        }

        // run-autotest.ps1 -Cells: a repair was tried on its own step.
        [Test]
        private static void ARunOfSomeStepsShowsNothing()
        {
            using var root = new Root();
            string whole = $"autotest-runs/{Run1}", some = whole + "+steps";
            foreach (string run in new[] { whole, some })
                root.Write($"{run}/transcript_host.txt", Line("PASS menu.PauseMenu host and guest") + Line("PASS room-Room9 props stand"));
            root.Write($"{whole}/verdict.txt", "VERDICT: PARTIAL (only the steps 'a-*', never the result of the test. They gave PASS: checks)");
            root.Write($"{some}/verdict.txt", "VERDICT: PASS"); // its folder alone says it as well
            var lines = root.Checklist();
            T.Check(!lines.Any(l => l.StartsWith("- [x] PauseMenu") || l.StartsWith("- [x] Room9") || l.StartsWith("- [~] PauseMenu")), "nothing was shown");
            root.Write($"{whole}/verdict.txt", "VERDICT: PASS");
            Has(root.Checklist(), $"- [x] PauseMenu - {Run1}");
        }

        [Test]
        private static void AFailedCheckOfItsOwnOutweighsTheRecordings()
        {
            using var root = new Root();
            root.AddRun(Run1, new Session());
            root.Write($"autotest-runs/{Run1}/transcript_host.txt", Line("PASS spell-Fireball-host") + Line("FAIL spell-Fireball-guest no damage") + Line("FAIL attacks Knight it never appeared"));
            var lines = root.Checklist();
            Has(lines, $"- [!] Fireball - its own check failed: {Run1} (co-op)");
            Has(lines, "- [!] Knight");
            // Another run in which only the recordings are fine does not settle it; its own check does, in the same mode.
            root.AddRun(Run2, new Session());
            Has(root.Checklist(), "- [!] Fireball");
            string versus = "2026-01-03_10-00-00_L0_spells-versus", coop = "2026-01-04_10-00-00_L0_spells";
            root.Write($"autotest-runs/{versus}/verdict.txt", "VERDICT: PASS");
            root.Write($"autotest-runs/{versus}/transcript_host.txt", Line("PASS spell-Fireball-guest normal 5"));
            Has(root.Checklist(), "- [!] Fireball");
            root.Write($"autotest-runs/{coop}/verdict.txt", "VERDICT: PASS");
            root.Write($"autotest-runs/{coop}/transcript_host.txt", Line("PASS spell-Fireball-guest normal 5"));
            lines = root.Checklist();
            T.Check(lines.Any(l => l.StartsWith("- [x] Fireball") && l.Contains("co-op, versus")), "tested in both modes");
        }

        [Test]
        private static void ANumberCountsWhenItChangesAndAnEffectWhenItIsThere()
        {
            var records = new System.Collections.Generic.List<Rec>();
            void Num(long t, string key, string name, string value) =>
                records.Add(new Rec { T = t, Kind = "num", Key = key, F = new[] { name, value } });
            Num(0, "w1", "Health.armorStat", "0");
            Num(0, "w1", "Health.evadeStat", "0");
            Num(5, "w1", "Health.armorStat", "0.2");
            Num(5, "e7", "sts.BurnDoTEffect.Burn", "2");
            Num(6, "w0", "sts.SlowDotEffect.Slow", "0");
            Num(6, "w1", "shield", "5");
            Num(7, "w1", "shield", "0");
            Num(20, "w1", "Health.evadeStat", "1"); // after the compared time
            var uses = RunReader.Uses(records, 1, 10);
            T.Check(uses.SetEquals(new[] { new Use("stat", "Health.armorStat", "1", "co-op"), new Use("status", "BurnDoTEffect", "", "co-op") }),
                "found: " + string.Join(", ", uses));
        }

        [Test]
        private static void ACueCountsWhenItIsThere()
        {
            var records = new System.Collections.Generic.List<Rec>();
            void Add(long t, string kind, string key, params string[] f) => records.Add(new Rec { T = t, Kind = kind, Key = key, F = f });
            Add(3, "sign", "w1", "Charged", "1");
            Add(3, "sign", "w0", "Trail", "0"); // gone, and never seen to be there
            Add(4, "sign", "e7", "Outline", "1");
            Add(5, "warn", "1", "-", "CastingCircle", "1.00", "2.00");
            Add(5, "warn", "2", "e7", "AimLine", "1.00", "2.00");
            Add(5, "warn", "3", "w2", "LaserLine", "1.00", "2.00");
            Add(6, "cos", "1", "StunEffect", "1.00", "2.00");
            Add(6, "cos", "3", "PhantomKnight.3", "1.00", "2.00");
            Add(6, "sign", "w1", "Layer.Air", "1");
            Add(20, "cos", "2", "Late", "1.00", "2.00"); // after the compared time
            var uses = RunReader.Uses(records, 1, 10);
            T.Check(uses.SetEquals(new[] { ("Charged", "1"), ("Outline", ""), ("CastingCircle", ""), ("AimLine", ""), ("LaserLine", "2"), ("StunEffect", ""), ("PhantomKnight", ""), ("Layer", "1") }
                .Select(u => new Use("cue", u.Item1, u.Item2, "co-op"))), "found: " + string.Join(", ", uses));
        }

        [Test]
        private static void ACueThatNoTestHasShownIsNamed()
        {
            using var root = new Root("cue\tBurst\tcode\ncue\tNeverSeen\tcode\n");
            var session = new Session();
            foreach (var side in new[] { session.Host, session.Guest })
                side.Insert(side.Count - 1, new Ev { T = side[side.Count - 1].T - 3000, Kind = "cos", Key = "900", F = new[] { "Burst", "1.00", "2.00" } });
            root.AddRun(Run1, session);
            var lines = root.Checklist();
            Has(lines, "- [x] Burst");
            Has(lines, "- [ ] NeverSeen");
        }

        [Test]
        private static void AFieldOfTheRunCountsWhenItsRecordChanges()
        {
            using var root = new Root("run-state\tShop::sold\tcode\nrun-state\tLevel::pits\tcode\nrun-state\tLevel::lost\tcode\nrun-state\tTimeScaleController::delayInProgress\tcode\n");
            root.Write("WolMultiplayer/Diagnostics/RunRecorder.cs", "  Add(\"sales\", () => Shop.sold);\n  Flag(\"noPits\", () => Level.pits);\n  // Level.lost\n");
            var session = new Session();
            foreach (var side in new[] { session.Host, session.Guest })
            {
                void Add(string kind, string key, string value)
                {
                    var last = side[side.Count - 1];
                    side.Insert(side.Count - 1, new Ev { T = last.T - 3000, Kind = kind, Key = key, F = new[] { value } });
                }
                foreach (string value in new[] { "70", "71" }) Add("run", "sales", value);
                foreach (string value in new[] { "0", "0" }) Add("run", "noPits", value);
                Add("slow", "-", "1");
                Add("slow", "-", "0");
            }
            root.AddRun(Run1, session);
            root.Write($"autotest-runs/{Run1}/verdict.txt", "VERDICT: PASS");
            var lines = root.Checklist();
            Has(lines, $"- [x] Shop::sold - {Run1}");
            Has(lines, $"- [x] TimeScaleController::delayInProgress - {Run1}");
            Has(lines, "- [ ] Level::pits"); // written twice, never another value
            Has(lines, "- [ ] Level::lost");
        }

        [Test]
        private static void SaysWhatWasTestedOnOneSideOnly()
        {
            using var root = new Root();
            root.Write($"autotest-runs/{Run1}/verdict.txt", "VERDICT: PASS");
            root.Write($"autotest-runs/{Run1}/transcript_host.txt", Line("PASS spell-Fireball-host normal 5") + Line("PASS relic.Boots same"));
            var lines = root.Checklist();
            Has(lines, "- Arcana, only in co-op (1): Fireball");
            Has(lines, "- Arcana, only by the host (1): Fireball");
            Has(lines, "- Relics, only in co-op (1): Boots");
            T.Check(!lines.Any(l => l.StartsWith("- Relics, only by")), "both wizards had the relic");
        }

        [Test]
        private static void ATagCountsIfHostAndGuestReportIt()
        {
            using var root = new Root("mode\tHardRunMod\tcode\n");
            root.Write($"autotest-runs/{Run1}/verdict.txt", "VERDICT: PASS");
            root.Write($"autotest-runs/{Run1}/coverage_host.txt", "mode.HardRunMod\n");
            Has(root.Checklist(), "- [ ] HardRunMod");
            root.Write($"autotest-runs/{Run1}/coverage_client2.txt", "mode.HardRunMod\n");
            Has(root.Checklist(), $"- [x] HardRunMod - {Run1}");
        }

        [Test]
        private static void ThePartsOfTheModNeedATestThatNamesThem()
        {
            using var root = new Root("message\tPing\tmod\nmessage\tPong\tmod\nfeature\tGoldBalance\tmod\nsetting\tPassword\tmod\n");
            root.Write("WolMultiplayer/AutoTest/GoldProof.cs", "// GoldBalance: Pong");
            root.Write("WolMultiplayer.Tests/tests/PingTests.cs", "Send(MsgType.Ping); MsgType.PongOther");
            var lines = root.Checklist();
            Has(lines, "- [x] Ping - PingTests.cs");
            Has(lines, "- [ ] Pong");
            Has(lines, "- [x] GoldBalance - GoldProof.cs");
            Has(lines, "- [ ] Password");
        }

        // The catalog and the list of what shows the feature, whose name also stands in a test.
        private static Root WithProof(params string[] rows)
        {
            var root = new Root("feature\tGoldBalance\tmod\n");
            root.Write("WolMultiplayer/AutoTest/GoldProof.cs", "// GoldBalance");
            root.Write("coverage/shown-by.tsv", "# comment\n" + string.Join("\n", rows.Select(r => $"feature\tGoldBalance\t{r}\tthe purse differs")) + "\n");
            return root;
        }

        [Test]
        private static void WhatIsInTheListNeedsItsCheckAndNotItsName()
        {
            using var root = WithProof("one,on*r\tcheck\tdebt-*");
            Has(root.Checklist(), "- [ ] GoldBalance");
            string guest = $"autotest-runs/{Run1}/transcript_client2.txt", verdict = $"autotest-runs/{Run1}/verdict.txt";
            root.Write(verdict, "VERDICT: PASS");
            root.Write(guest, Line("PASS debts fine") + Line("PASS other debt-guest"));
            Has(root.Checklist(), "- [ ] GoldBalance");
            root.Write(guest, Line("PASS debt-guest 12 gold"));
            Has(root.Checklist(), $"- [x] GoldBalance - {Run1}");
            root.Write(verdict, "VERDICT: FAIL");
            Has(root.Checklist(), "- [~] GoldBalance");
            root.Write(guest, Line("PASS debt-guest 12 gold") + Line("FAIL debt-host 11 gold"));
            Has(root.Checklist(), "- [!] GoldBalance");
        }

        [Test]
        private static void ACheckOfAnotherScenarioDoesNotShowIt()
        {
            using var root = WithProof("two\tcheck\tdebt");
            root.Write($"autotest-runs/{Run1}/verdict.txt", "VERDICT: PASS");
            root.Write($"autotest-runs/{Run1}/transcript_host.txt", Line("PASS debt fine"));
            Has(root.Checklist(), "- [ ] GoldBalance");
        }

        [Test]
        private static void ARecordInTheListMustBeOnBothScreens()
        {
            using var root = WithProof("one\trecord\tprj ^(Knight|Archer) Arrow ");
            var session = new Session();
            root.AddRun(Run1, session);
            Has(root.Checklist(), $"- [x] GoldBalance - {Run1}");

            using var oneSide = WithProof("one\trecord\tprj ^(Knight|Archer) Arrow ");
            session.Guest.RemoveAll(g => g.Kind == "prj" && g.F[1] == "Arrow");
            oneSide.AddRun(Run1, session);
            Has(oneSide.Checklist(), "- [ ] GoldBalance");
        }

        [Test]
        private static void ASoundInTheListIsFoundByItsName()
        {
            using var root = WithProof("one\trecord\tsnd ^WaterArcBasic");
            root.AddRun(Run1, new Session());
            Has(root.Checklist(), $"- [x] GoldBalance - {Run1}"); // its key is a number of its own and does not stand before it
        }

        // A warning's key is a number of its own as well: a row with its owner first could never be found.
        [Test]
        private static void AWarningInTheListIsFoundByItsOwner()
        {
            using var root = WithProof("one\trecord\twarn ^Archer CastingCircle ");
            var session = new Session();
            foreach (var side in new[] { session.Host, session.Guest })
            {
                var archer = side.First(e => e.Kind == "esp" && e.F[0].StartsWith("Archer"));
                side.Add(new Ev { T = archer.T + 1000, Kind = "warn", Key = "900", F = new[] { "e" + archer.Key.TrimStart('e'), "CastingCircle", "1.00", "2.00" } });
                side.ByTime();
            }
            root.AddRun(Run1, session);
            Has(root.Checklist(), $"- [x] GoldBalance - {Run1}");
        }

        [Test]
        private static void AUnitTestInTheListMustExist()
        {
            using var root = WithProof("-\ttest\tPurseTests.Settles");
            root.Write("WolMultiplayer.Tests/tests/PurseTests.cs", "[Test]\n private static void SettlesLater() { }\n // Settles(");
            Has(root.Checklist(), "- [ ] GoldBalance");
            root.Write("WolMultiplayer.Tests/tests/PurseTests.cs", "[Test]\n private static void Settles() { }");
            Has(root.Checklist(), "- [x] GoldBalance - unit test PurseTests.Settles");
        }

        [Test]
        private static void ATagInTheListCountsForItsScenario()
        {
            using var root = WithProof("one\ttag\tfeature.Purse");
            root.Write($"autotest-runs/{Run1}/verdict.txt", "VERDICT: PASS");
            root.Write($"autotest-runs/{Run1}/coverage_host.txt", "feature.Purse\n");
            Has(root.Checklist(), "- [ ] GoldBalance");
            root.Write($"autotest-runs/{Run1}/coverage_client2.txt", "feature.Purse\n");
            Has(root.Checklist(), $"- [x] GoldBalance - {Run1}");
        }

        [Test]
        private static void AChangedListIsReadAgainAndABrokenOneIsRefused()
        {
            using var root = WithProof("one\tcheck\tdebt");
            root.Write($"autotest-runs/{Run1}/verdict.txt", "VERDICT: PASS");
            root.Write($"autotest-runs/{Run1}/transcript_host.txt", Line("PASS debt fine"));
            Has(root.Checklist(), "- [x] GoldBalance");
            root.Write("coverage/shown-by.tsv", "feature\tGoldBalance\tone\tcheck\tpurse\twhy\nfeature\tGone\tone\tcheck\tpurse\twhy\n");
            Has(root.Checklist(), "- [ ] GoldBalance");
            Has(root.Checklist(), "## In coverage/shown-by.tsv, but not in the catalog");
            foreach (string bad in new[] { "one\tcheck\tdebt", "one\tguess\tdebt\twhy", "one\trecord\tprj\twhy", "one\trecord\tprj (\twhy", "one\tcheck\tdebt\t" })
            {
                root.Write("coverage/shown-by.tsv", $"feature\tGoldBalance\t{bad}\n");
                T.Check(root.Run(null, true) != 0, $"refused: {bad}");
            }
        }

        // Two lines with a proof that there is not stopped the gate itself, for forty versions: only the made-up lists were ever read here.
        [Test]
        private static void TheListsOfThisRepositoryCanBeRead()
        {
            string? root = AppContext.BaseDirectory;
            while (root != null && !File.Exists(Path.Combine(root, "coverage", "shown-by.tsv"))) root = Path.GetDirectoryName(root);
            T.Check(root != null, "the repository's own lists are there");
            T.Check(new ShownBy(root!).Rows.Count > 0, "shown-by.tsv");
            _ = new Dice.Answers(root!);
            foreach (string kind in CodeAnswers.Kinds) T.Check(new CodeAnswers(root!, kind).Count > 0, kind + ".tsv");
            foreach (string line in File.ReadLines(Path.Combine(root!, "coverage", "not-synced.tsv")).Where(l => l != "" && l[0] != '#'))
                T.Check(line.Split('\t') is { Length: 3 } p && !p.Any(string.IsNullOrWhiteSpace), "not-synced.tsv: " + line);
        }

        [Test]
        private static void FindsThePartsOfTheMod()
        {
            using var root = new Root();
            root.Write("WolMultiplayer/A.cs", "[ModFeature] // gold\n    internal static class GoldBalance { }\n"
                + "  Add(new SettingDef\n {\n Id = 1, Section = \"Network\", Key = \"MaxPlayers\", Label = \"x\" });");
            root.Write("WolMultiplayer/MsgType.cs", "namespace X\n{\n    enum MsgType : byte\n    {\n        Ping = 0x0F,\n        // Old = 0x20\n    }\n    enum Other\n    {\n        No = 0x01\n    }\n}\n");
            root.Write("WolMultiplayer/AutoTest/T.cs", "[ModFeature] class OnlyATest { }");
            var rows = new System.Collections.Generic.HashSet<(string Kind, string Id, string Source)>();
            ModParts.Add(root.Dir, rows);
            T.Check(string.Join(" ", rows.Select(r => r.Kind + ":" + r.Id).OrderBy(r => r, StringComparer.Ordinal)) == "feature:GoldBalance message:Ping setting:MaxPlayers",
                "found: " + string.Join(" ", rows));
        }

        // A boulder of a shield gave its dust somewhere else on every screen, and the line of its type said "looks".
        [Test]
        private static void ARolledClockNeedsALineOfItsOwn()
        {
            using var root = new Root("dice\tBoulder::Start\tclock\ndice\tMist::Awake\tclock\ndice\tMist::Update\tcode\ndice\tMage::Update\tclock\n");
            root.Write("coverage/dice.tsv", "Boulder\tlooks\tsparks\nMist\tlooks\tsparks\nMist::Awake\tlooks\tit does not move\nMage\tunused\tnobody meets it\n");
            var lines = root.Checklist();
            Has(lines, "- [ ] Boulder::Start");
            T.Check(!lines.Contains("- [ ] Mist::Awake") && !lines.Contains("- [ ] Mist::Update") && !lines.Contains("- [ ] Mage::Update"), "answered: " + string.Join(" ", lines.Where(l => l.StartsWith("- [ ]"))));
        }

        [Test]
        private static void EveryMethodThatRollsNeedsAnAnswer()
        {
            const string methods = "dice\tBlob+AttackState::Update\tgame\ndice\tBlob+DeadState::OnEnter\tgame\ndice\tBlob+DashState::OnEnter\tgame\ndice\tBlob::Split\tgame\ndice\tTree::Awake\tgame\n"
                + "dice\tTree::Shake\tgame\ndice\tCoin::Drop\tgame\n";
            using var root = new Root(methods);
            root.Write("WolMultiplayer/AttackDice.cs", "        {\n            \"Blob/AttackState: OnEnter ~Update\",\n        };");
            root.Write("WolMultiplayer/SharedDice.cs", "Share(typeof(Tree), \"Awake\");");
            root.Write("coverage/dice.tsv", "# comment\nBlob\thost\tAttackDice.cs: the host's enemies\nBlob+DeadState::OnEnter\tlooks\tits groan\nBush\tlooks\tleaves\n");
            var lines = root.Checklist();
            Has(lines, "- [x] Blob+AttackState::Update - same: AttackDice.cs");
            Has(lines, "- [x] Blob::Split - host: AttackDice.cs: the host's enemies");
            T.Check(!lines.Contains("- [ ] Blob+DeadState::OnEnter"), "a line of its own answers");
            Has(lines, "- [ ] Blob+DashState::OnEnter"); // the copy rolls there too: the line of the type is no answer
            Has(lines, "- [x] Tree::Awake - same: SharedDice.cs");
            Has(lines, "- [ ] Tree::Shake");
            Has(lines, "- [ ] Coin::Drop");
            T.Check(lines.SkipWhile(l => !l.Contains("dice.tsv")).Any(l => l.Contains("Bush")), "a line that fits no method is named");
        }

        [Test]
        private static void EveryMakerOfAThingThatRollsNeedsItsOwnAnswer()
        {
            using var root = new Root("maker\tArcher+BombState::Throw makes Bomb\twithin Archer+BombState::OnEnter\n"
                + "maker\tMage::Drop makes Bomb\tcode\nmaker\tMage::Drop makes Axe\tcode\nmaker\tRogue::Toss makes Bomb\tcode\n");
            root.Write("WolMultiplayer/AttackDice.cs", "        {\n            \"Archer/BombState: OnEnter\",\n            \"Rogue: Toss\",\n        };");
            root.Write("coverage/dice.tsv", "Mage\tlooks\tleaves\nMage::Drop makes Axe\tunused\tit has no scatter\nMage::Drop makes Rock\tlooks\tdust\n");
            var lines = root.Checklist();
            Has(lines, "- [x] Archer+BombState::Throw makes Bomb - same: AttackDice.cs, within Archer+BombState::OnEnter");
            Has(lines, "- [-] Mage::Drop makes Axe - left out: unused: it has no scatter");
            Has(lines, "- [ ] Mage::Drop makes Bomb"); // the answer for all of Mage is about its own rolls
            Has(lines, "- [ ] Rogue::Toss makes Bomb"); // only the catalog says what is within the table
            T.Check(lines.SkipWhile(l => !l.Contains("dice.tsv")).Any(l => l.Contains("Mage::Drop makes Rock")), "a line that fits no maker is named");
        }

        [Test]
        private static void WhatOnlyAListAnswersForNeedsNoRun()
        {
            var kinds = CodeAnswers.Kinds.Concat(new[] { "dice", "maker", "feature", "message", "setting" }).ToList();
            using var root = new Root(string.Concat(kinds.Select(k => k + "\tMage::Drop\tcode\n")));
            void AnswerAllBut(string left) => root.Write("coverage/not-synced.tsv", string.Concat(kinds.Where(k => k != left).Select(k => k + "\tMage::Drop\tnobody meets it\n")));
            AnswerAllBut("");
            T.Check(root.CodeOnly() == 0, "the enemies and rooms, which only runs show, are not asked for");
            AnswerAllBut("maker");
            T.Check(root.CodeOnly() == 1, "a maker without an answer");
            AnswerAllBut("feature");
            T.Check(root.CodeOnly() == 1, "a feature that no test names and no line shows");
            root.Write("coverage/shown-by.tsv", "feature\tMage::Drop\tone\tcheck\tdrop\tnothing falls\n");
            T.Check(root.CodeOnly() == 0, "with a line it waits for its run");
            T.Check(!File.Exists(Path.Combine(root.Dir, "autotest-runs", "coverage", "checklist.md")), "the list of the real gate is left as it is");
        }

        private static readonly Dictionary<string, List<string>> Classes = new[]
        {
            "Thrown MonoBehaviour", "Bomb Thrown MonoBehaviour", "Trap MonoBehaviour", "Relic MonoBehaviour", "Sentry MonoBehaviour", "Blob Enemy MonoBehaviour", "Enemy MonoBehaviour",
            "Player MonoBehaviour", "Archer Enemy MonoBehaviour", "Archer+BombState State", "Mage Enemy MonoBehaviour", "Stone MonoBehaviour", "Charm Item",
        }.Select(c => c.Split(' ')).ToDictionary(c => c[0], c => c.Skip(1).Select(b => b == "MonoBehaviour" ? "UnityEngine.MonoBehaviour" : b).ToList());

        private static readonly Makers.Table Rolls = new Makers.Table("            \"Thrown: InitThrow\",\n            \"Sentry: Shoot\",\n            \"Blob: Split\",\n"
            + "            \"Enemy/LeapState: OnEnter\",\n            \"Archer/BombState: OnEnter ~Rain\", // two\n            else if (thing is Sentry) roll");

        private static Makers.Step Make(string method, string thing, bool coroutine = false) =>
            new Makers.Step(method, coroutine, OpCodes.Call, "Globals::ChaosInst", new[] { thing }, null);
        private static Makers.Step Call(string method, string called, OpCode? how = null) => new Makers.Step(method, false, how ?? OpCodes.Call, called, null, null);

        private static string Found(params Makers.Step[] steps) => FoundWith(new Makers.Field[0], steps);
        private static string FoundWith(Makers.Field[] fields, params Makers.Step[] steps) => string.Join("; ",
            Makers.Find(steps, fields, Classes, Rolls, m => m == "Mage::Virtual").Select(m => m.Key + (m.Value == null ? "" : " < " + m.Value)));

        private static void Finds(string wanted, string found, string what) => T.Check(found == wanted, $"{what}: \"{found}\" and not \"{wanted}\"");

        [Test]
        private static void FindsWhatMakesAThingThatRolls()
        {
            Finds("Mage::Drop makes Bomb", Found(Make("Mage::Drop", "Bomb")), "a class derived from the one in the table");
            Finds("Mage::Drop makes Bomb", Found(Call("Mage::Drop", "Bomb::get_Prefab")), "its prefab");
            Finds("", Found(Call("Bomb::get_Prefab", "Bomb::prefab", OpCodes.Ldsfld)), "the class's own prefab");
            Finds("Mage::Drop makes Bomb", Found(new Makers.Step("Mage::Drop", false, OpCodes.Ldstr, null, null, "Assets/Prefabs/Bomb.prefab")), "the file of its prefab");
            Finds("Mage::Awake makes Thrown", Found(new Makers.Step("Mage::Awake", false, OpCodes.Call, "UnityEngine.Component::GetComponent", new[] { "Thrown" }, null)), "the one on a body");
            Finds("", Found(Make("Mage::Drop", "Stone")), "what does not roll");
            Finds("", Found(Make("Mage::Drop", "Sentry"), Make("Mage::Drop", "Blob")), "dice of their own: what stands in the level, and enemies");
            Finds("", Found(new Makers.Step("Charm::SetModStatus", false, OpCodes.Call, "UnityEngine.GameObject::GetComponent", new[] { "Enemy" }, null)), "an enemy that is there, although a state of Enemy is in the table");
        }

        [Test]
        private static void AThingWithSuchAPartOnItsPrefabRollsToo()
        {
            var field = new[] { new Makers.Field("Trap", "throwScript", "Thrown") };
            Finds("Mage::Drop makes Trap", FoundWith(field, Make("Mage::Drop", "Trap")), "a field that only the prefab fills");
            Finds("", FoundWith(field, Make("Mage::Drop", "Trap"), Call("Trap::Aim", "Trap::throwScript", OpCodes.Stfld)), "a field that code fills");
            var takes = new Makers.Step("Trap::Awake", false, OpCodes.Call, "UnityEngine.Component::GetComponent", new[] { "Thrown" }, null);
            Finds("Mage::Drop makes Trap", Found(Make("Mage::Drop", "Trap"), takes), "it takes it from itself, and is no maker for that");
        }

        [Test]
        private static void AMakerWithinTheTableHasItsDice()
        {
            const string enter = "Archer+BombState::OnEnter", shoot = "Archer+BombState::Shoot";
            Finds($"{enter} makes Bomb < {enter}", Found(Make(enter, "Bomb")), "a part");
            Finds($"{shoot} makes Bomb < {enter}", Found(Make(shoot, "Bomb"), Call(enter, shoot)), "only a part calls it");
            Finds($"{shoot} makes Bomb", Found(Make(shoot, "Bomb"), Call(enter, shoot), Call("Mage::Drop", shoot)), "somebody else calls it, too");
            Finds($"{shoot} makes Bomb", Found(Make(shoot, "Bomb"), Call(enter, shoot, OpCodes.Ldftn)), "it is called later");
            Finds($"{shoot} makes Bomb", Found(Make(shoot, "Bomb")), "nobody is seen to call it");
            Finds("Mage::Virtual makes Bomb", Found(Make("Mage::Virtual", "Bomb"), Call(enter, "Mage::Virtual")), "it can be called by another name");
            Finds("Archer+BombState::Rain makes Bomb < Archer+BombState::~Rain", Found(Make("Archer+BombState::Rain", "Bomb", true)), "a coroutine in the table");
            Finds($"{enter} makes Bomb", Found(Make(enter, "Bomb", true)), "a coroutine that is not, of a method that is");
        }

        [Test]
        private static void AnAnswerWithoutItsFileOrReasonIsRefused()
        {
            using var root = new Root();
            root.Write("WolMultiplayer/Loot.cs", "");
            void Refused(string line, bool refused)
            {
                root.Write("coverage/dice.tsv", line + "\n");
                bool threw = false;
                try { new Dice.Answers(root.Dir); }
                catch (InvalidDataException) { threw = true; }
                T.Check(threw == refused, (refused ? "accepted: " : "refused: ") + line);
            }
            Refused("Coin\thost\tLoot.cs: only the host drops any", false);
            Refused("Coin\thost\tGone.cs: only the host drops any", true);
            Refused("Coin\tlooks\t ", true);
            Refused("Coin\tmaybe\tLoot.cs", true);
            Refused("Coin looks it only spins", true);
        }

        [Test]
        private static void ACoroutineCountsForTheMethodItIsIn()
        {
            T.Check(Dice.NameOf("Boss+Rain+<Fall>c__Iterator0", "MoveNext") == "Boss+Rain::Fall", "coroutine");
            T.Check(Dice.NameOf("Boss", "<Fall>m__1") == "Boss::Fall", "function inside a method");
            T.Check(Dice.NameOf("Boss", "Fall") == "Boss::Fall", "method");
        }

        private static bool KnowsTwo(params (OpCode Code, string? Member)[] code) =>
            TwoPlayers.Find(code.Select(c => new TwoPlayers.Step("Thing::Do", c.Code, c.Member))).Contains("Thing::Do");

        [Test]
        private static void CodeForTwoPlayersIsFound()
        {
            (OpCode, string?) number = (OpCodes.Ldfld, "Player::playerID"), all = (OpCodes.Ldsfld, "GameController::activePlayers");
            (OpCode, string?) Do(OpCode code) => (code, null);
            T.Check(KnowsTwo(number, Do(OpCodes.Brtrue)), "the number as yes or no");
            T.Check(KnowsTwo(number, Do(OpCodes.Switch)), "a switch by the number");
            T.Check(KnowsTwo(number, Do(OpCodes.Ldc_I4_1), Do(OpCodes.Bne_Un)), "is it the second");
            T.Check(!KnowsTwo(number, Do(OpCodes.Ldloc_0), Do(OpCodes.Beq)), "the same player as another");
            T.Check(!KnowsTwo(all, number, Do(OpCodes.Ldelem_Ref)), "the player of that number");
            T.Check(KnowsTwo(all, Do(OpCodes.Ldc_I4_1), Do(OpCodes.Ldelem_Ref)), "the second of the list");
            T.Check(!KnowsTwo(all, Do(OpCodes.Ldc_I4_0), Do(OpCodes.Ldelem_Ref)), "the first of the list");
            T.Check(KnowsTwo(all, Do(OpCodes.Ldlen), Do(OpCodes.Conv_I4), Do(OpCodes.Ldc_I4_2), Do(OpCodes.Blt)), "are there two");
            T.Check(!KnowsTwo(all, Do(OpCodes.Ldlen), Do(OpCodes.Conv_I4), Do(OpCodes.Blt)), "a loop over all");
            T.Check(KnowsTwo((OpCodes.Ldfld, "Room::alivePlayerCount"), Do(OpCodes.Ldc_I4_1), Do(OpCodes.Ble)), "how many live");
            T.Check(KnowsTwo((OpCodes.Ldsfld, "GameUI::P2Hud")), "a member of the second player");
            T.Check(KnowsTwo((OpCodes.Call, "Inventory::BothPlayersHaveItem")), "both players");
            T.Check(KnowsTwo(Do(OpCodes.Ldarg_1), Do(OpCodes.Ldc_I4_0), Do(OpCodes.Ldc_I4_1), (OpCodes.Call, "Mathf::Clamp")), "forced into the first two");
            T.Check(!KnowsTwo(Do(OpCodes.Ldarg_1), Do(OpCodes.Ldc_I4_0), Do(OpCodes.Ldc_I4_3), (OpCodes.Call, "Mathf::Clamp")), "forced into four");
        }

        [Test]
        private static void AnArrayOfTwoTakenByAPlayersNumberIsFound()
        {
            TwoPlayers.Step[] Maker(OpCode size) => new[]
            {
                new TwoPlayers.Step("Zone::.ctor", size, null), new TwoPlayers.Step("Zone::.ctor", OpCodes.Newarr, null),
                new TwoPlayers.Step("Zone::.ctor", OpCodes.Stfld, "Zone::places"),
            };
            TwoPlayers.Step[] Taker(string by) => new[]
            {
                new TwoPlayers.Step("Zone::Enter", OpCodes.Ldfld, "Zone::places"), new TwoPlayers.Step("Zone::Enter", OpCodes.Ldfld, by),
                new TwoPlayers.Step("Zone::Enter", OpCodes.Ldelem_Ref, null),
            };
            // The code that makes it can come after the code that takes from it.
            string Found(OpCode size, string by) => string.Join(" ", TwoPlayers.Find(Taker(by).Concat(Maker(size))));
            T.Check(Found(OpCodes.Ldc_I4_2, "Player::playerID") == "Zone::Enter", "two places");
            T.Check(Found(OpCodes.Ldc_I4_4, "Player::playerID") == "", "four places");
            T.Check(Found(OpCodes.Ldc_I4_2, "Zone::next") == "", "not a player's number");
        }

        [Test]
        private static void CodeForTwoPlayersNeedsAnAnswer()
        {
            using var root = new Root("two-players\tHud::Show\tcode\ntwo-players\tMenu::Click\tcode\ntwo-players\tZone::Enter\tcode\n");
            root.Write("WolMultiplayer/OwnHud.cs", "");
            const string good = "# comment\nHud::Show\thandled\tOwnHud.cs: the own one\nMenu::Click\tharmless\tone mouse\nGone::Do\tunused\told\n";
            root.Write("coverage/two-players.tsv", good);
            var lines = root.Checklist();
            Has(lines, "- [x] Hud::Show - handled: OwnHud.cs: the own one");
            Has(lines, "- [-] Menu::Click - left out: harmless: one mouse");
            Has(lines, "- [ ] Zone::Enter");
            T.Check(lines.SkipWhile(l => !l.Contains("two-players.tsv")).Any(l => l.Contains("Gone::Do")), "a line that fits no method is named");
            foreach (string bad in new[] { "A::B\thandled\tGone.cs: no such file", "A::B\tmaybe\twhy", "A::B\tharmless\t ", "A::B harmless why", "Hud::Show\tunused\ttwice" })
            {
                root.Write("coverage/two-players.tsv", good + bad + "\n");
                T.Check(root.Run(null, true) == 1, "refused: " + bad);
            }
        }

        // The same faults came back one by one for a year: missiles, phantoms, turrets, waves; the last boss's lamps, the crates of the hub.
        [Test]
        private static void CodeThatChoosesOnEachScreenByItselfIsFound()
        {
            string Found(string method, string? member) => string.Join(" ", OwnChoices.Find(new[] { new TwoPlayers.Step(method, OpCodes.Call, member) }).Select(f => f.Kind + " " + f.Method));
            T.Check(Found("HomingMissile::Update", "Entity::GetClosestTarget") == "nearest HomingMissile::Update", "the nearest");
            T.Check(Found("PhantomArcher::FindTarget", "Entity::GetAllTargetsInRange") == "nearest PhantomArcher::FindTarget", "one of those in reach");
            T.Check(Found("Globals::CheckCircle", "UnityEngine.Physics2D::OverlapCircleNonAlloc") == "nearest Globals::CheckCircle", "whom the engine finds in reach");
            T.Check(Found("Hub::ToggleBossRushArea", "GameDataManager::gameData") == "own-save Hub::ToggleBossRushArea", "what the save has beaten");
            T.Check(Found("ArcanaCount::ArcanaConditional", "Player+SkillState::isUnlocked") == "own-save ArcanaCount::ArcanaConditional", "which arcana it has");
            T.Check(Found("GameDataManager::Save", "GameDataManager::gameData") == "" && Found("Archer::Shoot", "Entity::GetTargetInfoFromObject") == "" && Found("Archer::Shoot", null) == "",
                "neither the save itself nor one who is named");
        }

        // Tornadoes 12 units apart, a cloud of 18 meteors on one screen only (2026-12-28_15-34-31).
        [Test]
        private static void WhatAimsLaterOrAtAWallIsFound()
        {
            string Found(string method, string member) => string.Join(" ", OwnChoices.Find(new[] { new TwoPlayers.Step(method, OpCodes.Call, member) }).Select(f => f.Kind + " " + f.Method));
            T.Check(Found("Player+UseHammerThrow::FixedUpdate", "Player+SkillState::GetInputVector") == "aims Player+UseHammerThrow::FixedUpdate", "when the hammer has gone round");
            T.Check(Found("Player+UseChaosWeapons::OnSkillExec", "Player::GetInputVector") == "aims Player+UseChaosWeapons::OnSkillExec", "of the wizard itself");
            T.Check(Found("Player+UseThrowBoulder::OnEnter", "Globals::GetFailSafeLinecastVector") == "aims Player+UseThrowBoulder::OnEnter", "a wall, also at the beginning");
            T.Check(Found("Player+SummonFireWall::ExecuteSkill", "Globals::GetSafeLinecastVector") == "aims Player+SummonFireWall::ExecuteSkill", "how far a way to a wall reaches");
            T.Check(Found("IonSpike::GetEndPointVector", "Globals::GetLinecastVector") == "aims IonSpike::GetEndPointVector", "of a wizard's thing too");
            // soak-versus-4p 2026-12-29_22-02-09, 830.4 s
            T.Check(Found("Player+UseChaosWeapons::WhileBuffActive", "UnityEngine.Rigidbody2D::get_velocity") == "aims Player+UseChaosWeapons::WhileBuffActive", "which way the body goes");
            T.Check(Found("Player+UseChaosWeapons::WhileBuffActive", "Entity::GetFacingDirectionVector") == "aims Player+UseChaosWeapons::WhileBuffActive", "or looks");
            T.Check(Found("Player+UseChessPiece::OnEnter", "Entity::GetFacingDirectionVector") == "" && Found("Fall::Update", "UnityEngine.Rigidbody2D::get_velocity") == "", "as a cast begins, or no arcana");
            T.Check(Found("Player+UseFlameWolf::OnEnter", "Player+SkillState::GetInputVector") == "" && Found("PlayerMarker::Update", "Player::GetInputVector") == "", "as a cast begins, or a mark on the floor");
        }

        // The ice boss's last ice went up to 4 units another way (playthrough-rush 2026-12-28_17-59-04): halfway between his way and that to the wizard, once, at the end.
        [Test]
        private static void AnEnemyThatAimsLaterOrGoesByWhereAWizardStandsIsFound()
        {
            var bases = new Dictionary<string, List<string>>
            {
                ["IceBoss"] = new List<string> { "Boss", "Enemy", "Entity" }, ["Archer"] = new List<string> { "Enemy", "Entity" }, ["FireMinion"] = new List<string> { "BasicMinion", "Enemy", "Entity" },
                ["Wave"] = new List<string>()
            };
            string Found(string method, OpCode code, string member) => string.Join(" ", OwnChoices.Find(new[] { new TwoPlayers.Step(method, code, member) }, bases).Select(f => f.Kind + " " + f.Method));
            T.Check(Found("IceBoss+IceDash::ExecuteSkill", OpCodes.Callvirt, "Enemy+SkillState::UpdateTargetVector") == "aims IceBoss+IceDash::ExecuteSkill", "the aim at the end of a dash");
            T.Check(Found("IceBoss+Javelin::Update", OpCodes.Call, "LightningBoss::GetTrackingPosition") == "aims IceBoss+Javelin::Update", "where a wizard will be");
            T.Check(Found("Archer+Volley::OnEnter", OpCodes.Ldfld, "TargetInfo::transform") == "aims Archer+Volley::OnEnter", "where a wizard stands, also at the beginning");
            T.Check(Found("Enemy::GetSurroundPoint", OpCodes.Ldfld, "TargetInfo::position") == "aims Enemy::GetSurroundPoint", "of every enemy");
            T.Check(Found("Archer+Volley::OnEnter", OpCodes.Callvirt, "Enemy+SkillState::UpdateTargetVector") == "" && Found("Enemy::SetTarget", OpCodes.Stfld, "TargetInfo::position") == "",
                "neither the aim at the beginning nor who sets the target");
            T.Check(Found("FireMinion+Attack::OnEnter", OpCodes.Ldfld, "TargetInfo::position") == "" && Found("Wave::Go", OpCodes.Ldfld, "TargetInfo::position") == "", "neither a wizard's helper nor a thing");
        }

        [Test]
        private static void WhatStrikesLongAfterItsCastIsFound()
        {
            string Found(string method, string member) => string.Join(" ", OwnChoices.Find(new[] { new TwoPlayers.Step(method, OpCodes.Callvirt, member) }).Select(f => f.Kind + " " + f.Method));
            T.Check(Found("Player+UseLeap::OnLanding", "Any::Thing") == "late Player+UseLeap::OnLanding", "as it lands");
            T.Check(Found("Player+UseKick::Update", "ChaosQuickStopwatch::get_IsRunning") == "late Player+UseKick::Update", "at a later step");
            T.Check(Found("Player+UseHammerThrow::FixedUpdate", "ChaosQuickStopwatch::get_TimePercentage") == "late Player+UseHammerThrow::FixedUpdate", "at a later step of the physics");
            T.Check(Found("Player+WetDash::OnExit", "FSM::get_nextStateName") == "late Player+WetDash::OnExit", "it asks what ends it");
            T.Check(Found("Player+RunState::Update", "ChaosQuickStopwatch::get_IsRunning") == "" && Found("Rock::OnLanding", "Any::Thing") == ""
                && Found("Player+UseKick::OnEnter", "ChaosStopwatch::Check") == "", "neither a run, a thing nor a cast that begins");
        }

        [Test]
        private static void WhatHurtsWithoutNewDataIsFound()
        {
            string Found(string method, OpCode code, string member) => string.Join(" ", OwnChoices.Find(new[] { new TwoPlayers.Step(method, code, member) }).Select(f => f.Kind + " " + f.Method));
            T.Check(Found("FrostNova::Activate", OpCodes.Callvirt, "Attack::EnableForOneFrame") == "strikes FrostNova::Activate", "it strikes once more");
            T.Check(Found("WhirlingAxe+AttackState::FixedUpdate", OpCodes.Stfld, "Attack::atkInfo") == "strikes WhirlingAxe+AttackState::FixedUpdate", "data in another way");
            T.Check(Found("Attack::SetAttackInfo", OpCodes.Stfld, "Attack::atkInfo") == "" && Found("FrostNova::Tell", OpCodes.Ldfld, "Attack::atkInfo") == "", "neither the attack itself nor who only looks");
        }

        // The whole manager had one word, "harmless": a friend's deed could give an achievement to the own account, for good.
        [Test]
        private static void EveryPlaceThatGivesAnAchievementNeedsItsOwnLine()
        {
            const string Give = "AchievementManager::UnlockAchievement";
            var names = new Dictionary<int, string> { [12] = "HitSpellCombo", [2] = "DefeatEarthBoss" };
            string Found(params (OpCode Code, int Operand)[] before) => string.Join(" ", OwnChoices.Find(
                before.Select(b => new TwoPlayers.Step("Boss::Update", b.Code, null, OwnChoices.NumberOf(b.Code, b.Operand))).Append(new TwoPlayers.Step("Boss::Update", OpCodes.Call, Give)), null, names)
                .Select(f => f.Kind + " " + f.Method));
            T.Check(Found((OpCodes.Ldc_I4_S, 12), (OpCodes.Ldc_I4_1, 0)) == "own-save Boss::Update gives HitSpellCombo", "by its number");
            T.Check(Found((OpCodes.Ldc_I4_2, 0), (OpCodes.Ldc_I4_0, 0)) == "own-save Boss::Update gives DefeatEarthBoss", "a small number has a code of its own");
            T.Check(Found((OpCodes.Ldc_I4, 99), (OpCodes.Ldc_I4_0, 0)) == "own-save Boss::Update gives number 99", "one that the game's list does not have");
            T.Check(Found((OpCodes.Callvirt, 0), (OpCodes.Ldc_I4_0, 0)) == "own-save Boss::Update gives any", "from a list");

            using var root = new Root("own-save\tRelic::Take\tcode\nown-save\tRelic::Take gives HoldFour\tcode\nown-save\tRelic::Drop gives HoldFour\tcode\n");
            root.Write("coverage/own-save.tsv", "Relic\tharmless\tthe own ones\nRelic::Take gives HoldFour\tharmless\tthe own bag\n");
            var lines = root.Checklist();
            Has(lines, "- [-] Relic::Take gives HoldFour - left out: harmless: the own bag");
            Has(lines, "- [ ] Relic::Drop gives HoldFour");
        }

        // Wind Slam came down short, twice: a correction took the place of a step.
        [Test]
        private static void WhatMovesItsWizardIsFound()
        {
            var bases = new Dictionary<string, List<string>> { ["SomeRelic"] = new List<string> { "Item" }, ["Knight"] = new List<string> { "Enemy" } };
            string Found(string method, string member) => string.Join(" ", OwnChoices.Find(new[] { new TwoPlayers.Step(method, OpCodes.Callvirt, member) }, bases).Select(f => f.Kind + " " + f.Method));
            T.Check(Found("Player+ChaosDashState::FixedUpdate", "UnityEngine.Rigidbody2D::MovePosition") == "moves Player+ChaosDashState::FixedUpdate", "by the clock");
            T.Check(Found("Player+BaseDashState::FixedUpdate", "Movement::DashToTarget") == "moves Player+BaseDashState::FixedUpdate", "by speed");
            T.Check(Found("Player+BaseJumpState::OnEnter", "ThrownItem::ThrowToTargetVector") == "moves Player+BaseJumpState::OnEnter", "a leap");
            T.Check(Found("SomeRelic::Use", "UnityEngine.Rigidbody2D::AddForce") == "moves SomeRelic::Use", "a relic");
            T.Check(Found("Knight::Leap", "ThrownItem::ThrowToTargetVector") == "", "an enemy goes by the host's stream");
        }

        // A touch made the leap back of a Flame Punch longer for good, on the screen that saw it.
        [Test]
        private static void WhatATouchLeavesInACastIsFound()
        {
            const string Punch = "Player+Punch";
            string Found(params TwoPlayers.Step[] more) => string.Join(" ", OwnChoices.Find(new[]
            {
                new TwoPlayers.Step(Punch + "::Start", OpCodes.Ldftn, Punch + "::OnHit"), new TwoPlayers.Step(Punch + "::Start", OpCodes.Newobj, "Attack+EntityCollisionEventHandler::.ctor"),
                new TwoPlayers.Step(Punch + "::OnHit", OpCodes.Stfld, "Player+Leap::range"), new TwoPlayers.Step(Punch + "::.ctor", OpCodes.Stfld, "Player+Leap::range")
            }.Concat(more), new Dictionary<string, List<string>> { [Punch] = new List<string> { "Player+Leap" } }).Where(f => f.Kind == "lasting").Select(f => f.Method));
            var read = new TwoPlayers.Step(Punch + "::Jump", OpCodes.Ldfld, "Player+Leap::range");
            T.Check(Found(read) == Punch + "::range", "a field of what it derives from");
            T.Check(Found() == "", "nobody reads it");
            T.Check(Found(read, new TwoPlayers.Step(Punch + "::OnEnter", OpCodes.Stfld, "Player+Leap::range")) == "", "each cast sets it anew");
            T.Check(Found(read, new TwoPlayers.Step("Player+Leap::OnEnter", OpCodes.Stfld, "Player+Leap::range")) == "", "or what it derives from does");
            T.Check(Found(read, new TwoPlayers.Step("Player+Other::OnEnter", OpCodes.Stfld, "Player+Leap::range")) == Punch + "::range", "another cast's is another's");
        }

        // Flame traps, falcons and wheels did something else on each screen once they had touched somebody there; found only by reading.
        [Test]
        private static void WhatAnAttackDoesOnceItHasTouchedSomebodyIsFound()
        {
            string Found(OpCode load, string given, string made) => string.Join(" ", OwnChoices.Find(new[]
            {
                new TwoPlayers.Step("FlameTrap::Start", load, given), new TwoPlayers.Step("FlameTrap::Start", OpCodes.Newobj, made)
            }).Select(f => f.Kind + " " + f.Method));
            T.Check(Found(OpCodes.Ldftn, "FlameTrap::OnTargetHit", "Attack+AttackCollisionEventHandler::.ctor") == "touch FlameTrap::OnTargetHit", "a collider");
            T.Check(Found(OpCodes.Ldftn, "Arrow::OnTargetHit", "Attack+EntityCollisionEventHandler::.ctor") == "touch Arrow::OnTargetHit", "an enemy or a wizard");
            T.Check(Found(OpCodes.Ldftn, "Relic::OnCrit", "Attack+CritEventHandler::.ctor") == "" && Found(OpCodes.Ldfld, "FlameTrap::attack", "Attack+EntityCollisionEventHandler::.ctor") == "",
                "neither another event nor something else than a method");
            T.Check(Found(OpCodes.Ldvirtftn, "Wave::OnWaveCollision", "WaveCollisionDetector+WaveCollisionEventHandler::.ctor") == "touch Wave::OnWaveCollision", "two waves, by a method that others can replace");
            var steps = new[]
            {
                new TwoPlayers.Step("Projectile::Start", OpCodes.Ldvirtftn, "Projectile::HandleCollision"), new TwoPlayers.Step("Projectile::Start", OpCodes.Newobj, "Attack+AttackCollisionEventHandler::.ctor"),
                new TwoPlayers.Step("Arrow::HandleCollision", OpCodes.Ret, null), new TwoPlayers.Step("Wall::HandleCollision", OpCodes.Ret, null), new TwoPlayers.Step("Arrow::Update", OpCodes.Ret, null)
            };
            var bases = new Dictionary<string, List<string>> { ["Arrow"] = new List<string> { "Projectile" }, ["Wall"] = new List<string> { "Entity" } };
            T.Check(string.Join(" ", OwnChoices.Find(steps, bases).Select(f => f.Method)) == "Arrow::HandleCollision Projectile::HandleCollision", "what a derived class does in its place");
        }

        // A shield that ends a wave of rocks did so on one screen only: no event, the engine calls it.
        [Test]
        private static void WhatTheEngineCallsAtATouchIsFound()
        {
            string Found(string method) => string.Join(" ", OwnChoices.Find(new[] { new TwoPlayers.Step(method, OpCodes.Ret, null) }).Select(f => f.Kind + " " + f.Method));
            foreach (string name in new[] { "NegateWaves::OnTriggerEnter2D", "MagSphere::OnTriggerStay2D", "Blockcade::OnTriggerExit2D", "BubbleProjectile::OnCollisionEnter2D" })
                T.Check(Found(name) == "touch " + name, name);
            T.Check(Found("SpikeSpider::OnCollision") == "" && Found("Shop::OnTriggerEntered") == "", "only the engine's names");
        }

        [Test]
        private static void ALineForATypeAnswersForItsMethods()
        {
            using var root = new Root("own-save\tBookUI::Load\tcode\nown-save\tBookUI::Open\tcode\nown-save\tHub::Start\tcode\n");
            root.Write("WolMultiplayer/Hub.cs", "");
            root.Write("coverage/own-save.tsv", "BookUI\tharmless\tthe own book\nBookUI::Open\thandled\tHub.cs: the host's\nGone\tunused\told\n");
            var lines = root.Checklist();
            Has(lines, "- [-] BookUI::Load - left out: harmless: the own book");
            Has(lines, "- [x] BookUI::Open - handled: Hub.cs: the host's");
            Has(lines, "- [ ] Hub::Start");
            T.Check(lines.SkipWhile(l => !l.Contains("own-save.tsv")).Any(l => l.Contains("Gone")), "a line that fits nothing is named");
        }

        // Every kind once, all of it left out with a reason: nothing is missing.
        private static Root Complete(string more = "")
        {
            string[] kinds = { "mode", "interaction", "status", "stat", "cue", "sound", "run-state", "outfit", "option", "setting", "dice", "maker", "two-players", "nearest", "own-save", "touch", "moves", "aims", "strikes", "late", "lasting", "message", "feature" };
            var root = new Root(string.Concat(kinds.Select(k => $"{k}\tThing\t{(k == "interaction" ? "game" : "code")}\n")) + more);
            var ids = File.ReadAllLines(Path.Combine(root.Dir, "autotest-runs", "catalog", "catalog.tsv")).Skip(1)
                .Select(l => l.Split('\t')).Where(p => p[1] != "Extra" && p[0] != "npc-class" && p[0] != "dice" && p[0] != "maker" && !CodeAnswers.Kinds.Contains(p[0]));
            root.Write("coverage/dice.tsv", "# comment\nThing\tlooks\ta reason\n");
            foreach (string kind in CodeAnswers.Kinds) root.Write($"coverage/{kind}.tsv", "Thing\tharmless\ta reason\n");
            root.Write("coverage/not-synced.tsv", string.Concat(ids.Select(p => $"{p[0]}\t{p[1]}\ta reason\n")) + "scenario\tby-hand\ta tool\n");
            return root;
        }

        // The one catalog-dump that was kept until 2026-12-28 was older than the list of interactions: eight of them (portals, shelves,
        // signs) were in no catalog, and the gate did not miss them.
        [Test]
        private static void OldIdsOfTheRunningGameAreAGap()
        {
            const string gap = "- Interactions: the ids of the running game are too old";
            using (var root = new Root("interaction\tDoctorNpc\tcode\n")) Has(root.Checklist(), gap);
            using (var root = new Root("interaction\tDoctorNpc\tcode\ninteraction\tPortal\tgame\n"))
                T.Check(!root.Checklist().Any(l => l.StartsWith(gap)), "a new one has some that the code does not show");
        }

        [Test]
        private static void AGapOrAnUnknownKindIsAnError()
        {
            using (var root = Complete()) T.Check(root.Run("2026-01-01", false) == 0, "nothing is missing");
            using (var root = Complete("boss\tExtra\tcode\n"))
            {
                T.Check(root.Run("2026-01-01", false) == 1, "a boss nobody tested");
                Has(root.Checklist(), "- Bosses (1): Extra");
            }
            using (var root = Complete("npc-class\tDoctor\tcode\n"))
            {
                T.Check(root.Run("2026-01-01", false) == 1, "a kind that the checklist does not print");
                Has(root.Checklist(), "- The catalog has a kind that the checklist does not know: npc-class");
            }
            using (var root = new Root())
            {
                Has(root.Checklist(), "- Outfits: no ids in the catalog");
                string[] gaps = root.Checklist().SkipWhile(l => !l.StartsWith("## Not tested")).ToArray();
                T.Check(Array.FindIndex(gaps, l => l.StartsWith("- Bosses (")) < Array.FindIndex(gaps, l => l.StartsWith("- Menus (")), "bosses before menus");
            }
        }

        [Test]
        private static void WhatOnlyTheHostShowsDoesNotCount()
        {
            using var root = new Root();
            var session = new Session();
            session.Host.First(e => e.Kind == "esp" && e.Key == "3").F[0] = "Ghost";
            root.AddRun(Run1, session);
            var lines = root.Checklist();
            Has(lines, "- [ ] Ghost");
            // The two recordings differ now, so the rest is seen and not tested.
            Has(lines, $"- [~] Knight - seen on both, but the run failed and the recordings differ: {Run1}");
        }

        [Test]
        private static void OneCleanRunIsEnough()
        {
            using var root = new Root();
            var different = new Session();
            different.Host.First(e => e.Kind == "esp" && e.Key == "3").F[0] = "Ghost";
            root.AddRun(Run1, different);
            root.AddRun(Run2, new Session());
            Has(root.Checklist(), $"- [x] Knight - {Run2}");
        }

        [Test]
        private static void SinceLeavesOutOlderRuns()
        {
            using var root = new Root();
            root.AddRun(Run1, new Session());
            Has(root.Checklist("2026-01-01_10"), $"- [x] Knight - {Run1}");
            var lines = root.Checklist("2026-01-02");
            Has(lines, "- [ ] Knight");
            Has(lines, "Only runs since 2026-01-02.");
            T.Check(File.ReadAllText(root.Cache).Contains(Run1), "a run that is not judged stays in the cache");
            var console = Console.Error;
            Console.SetError(TextWriter.Null);
            try { T.Check(Coverage.Run(root.Dir, "yesterday", true) == 1, "a wrong time is refused"); }
            finally { Console.SetError(console); }
        }

        [Test]
        private static void TheCacheIsUsedUntilSomethingChanges()
        {
            using var root = new Root();
            root.AddRun(Run1, new Session());
            Has(root.Checklist(), "- [x] Knight");

            // A mark in the cache shows whether it was used.
            void Mark() => File.WriteAllText(root.Cache, File.ReadAllText(root.Cache).Replace("tested\tenemy\tKnight", "seen\tenemy\tKnight"));
            Mark();
            Has(root.Checklist(), "- [~] Knight");

            string guest = Path.Combine(root.Dir, "autotest-runs", Run1, "recordings_client2", "a.wolrec");
            File.SetLastWriteTimeUtc(guest, File.GetLastWriteTimeUtc(guest).AddSeconds(5));
            Has(root.Checklist(), "- [x] Knight");

            Mark();
            string text = File.ReadAllText(root.Cache);
            File.WriteAllText(root.Cache, text.Substring(0, text.Length - 5)); // cut short
            Has(root.Checklist(), "- [x] Knight");

            Mark();
            File.WriteAllText(root.Cache, "other program" + File.ReadAllText(root.Cache).Substring(RunCache.Program().Length));
            Has(root.Checklist(), "- [x] Knight");
        }
    }
}

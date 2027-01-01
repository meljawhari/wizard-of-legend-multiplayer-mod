// coverage/relic-kinds.tsv: where each relic meets the kind of arcana that it asks for. That the pairs are those of the game, PatchCheck looks (RelicKinds.cs).
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class RelicKindsTests
    {
        // Pairs that nothing plays yet. It may only go down: a new relic for a kind of arcana gets its scenario with it.
        private const int Open = 0;

        private static List<string[]> Rows() => File.ReadAllLines(Path.Combine(InteractionTests.Root(), "coverage/relic-kinds.tsv"))
            .Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();

        [Test]
        private static void NoMoreAreOpen()
        {
            var open = Rows().Where(row => row[2] == "open").Select(row => row[0] + " " + row[1]).ToList();
            T.Check(open.Count == Open, $"{open.Count} pairs are open, not {Open}. Fewer: lower the number. More: play them. {string.Join(", ", open)}");
        }

        [Test]
        private static void TheSweepHasTheArcanaThatItIsSaidToHave()
        {
            foreach (string[] row in Rows().Where(row => row[2] == "relics"))
            {
                bool own = RelicSweepPlan.NeedsArcana.Any(n => n[0] == row[0] && n[2] == row[3]);
                bool seven = row[3] == "-" && RelicSweepPlan.ElementFor(row[0]) != null;
                T.Check(own || seven || RelicSweepPlan.StartHand.Contains(row[3]), $"{row[0]} {row[1]}: nobody has {row[3]} in relics-*");
                T.Check(RelicSweepPlan.NeededHere(row[0]).Count > 0, row[0] + " has no moment in relics-*");
            }
            foreach (string[] row in Rows().Where(row => row[2] == "relics-floors"))
                T.Check(RelicSweepPlan.LoadBatches.Any(batch => batch.Contains(row[0])), row[0] + " is not in relics-floors");
        }

        [Test]
        private static void EveryOtherScenarioIsThere()
        {
            var tests = Directory.GetFiles(Path.Combine(InteractionTests.Root(), "WolMultiplayer/AutoTest"), "*.cs").Select(File.ReadAllText).ToList();
            foreach (string[] row in Rows().Where(row => row[2] != "relics" && row[2] != "relics-floors" && row[2] != "open" && !row[2].StartsWith("relic-kinds")))
                T.Check(row[2] != "-" && tests.Any(code => code.Contains($"[Scenario(\"{row[2]}\"") && code.Contains(row[0])), $"{row[2]} does not name {row[0]}");
        }

        [Test]
        private static void RelicKindsPlaysWhatTheListSays()
        {
            string code = File.ReadAllText(Path.Combine(InteractionTests.Root(), "WolMultiplayer/AutoTest/RelicKindsProof.cs"));
            var listed = Rows().Where(row => row[2].StartsWith("relic-kinds")).ToList();
            foreach (string[] row in listed)
                T.Check(RelicKindsPlan.Rows.Any(r => r.Relic == row[0] && "relic-kinds-" + r.Part == row[2] && r.Arcana == row[3]), $"{row[2]} does not play {row[0]} with {row[3]}");
            foreach (var row in RelicKindsPlan.Rows)
            {
                T.Check(listed.Any(l => l[0] == row.Relic), row.Relic + " is not in the list");
                T.Check(code.Contains($"[Scenario(\"relic-kinds-{row.Part}\""), "part " + row.Part);
                T.Check(row.Least != 0f && new KindsLook().Of(row.Watch) <= 0f, row.Relic + " would pass where nothing happened");
            }
            T.Equal(RelicKindsPlan.Rows.Length, RelicKindsPlan.Rows.Select(r => r.Relic).Distinct().Count(), "a relic twice");
        }

        private static KindsLook OneCast(float rest, bool empowered = false) => new KindsLook { Round = 3, Casts = { new KindsLook.OneCast { Rest = rest, Empowered = empowered, Ready = true, Damage = 20, Crit = 0.05f } } };

        [Test]
        private static void ARelicThatDidNothingProvesNothing()
        {
            var shorter = RelicKindsPlan.Rows.First(r => r.Relic == "SummonCDItem");
            T.Equal("", RelicKindsPlan.Unmoved(shorter, OneCast(3f), OneCast(5f)), "2 s less");
            T.Check(RelicKindsPlan.Unmoved(shorter, OneCast(5f), OneCast(5f)) != "", "as long as without it");
            T.Check(RelicKindsPlan.Unmoved(shorter, OneCast(7f), OneCast(5f)) != "", "longer");
            T.Check(RelicKindsPlan.Unmoved(shorter, new KindsLook(), OneCast(5f)) != "", "no cast");
            T.Check(RelicKindsPlan.Unmoved(shorter, OneCast(3f), new KindsLook()) != "", "no cast without it");
            T.Check(RelicKindsPlan.Unmoved(shorter, OneCast(-1f), OneCast(5f)) != "", "never ready again");
            var shot = RelicKindsPlan.Rows.First(r => r.Watch == RelicKindsPlan.Shots);
            T.Check(!shot.NeedsPlain && RelicKindsPlan.Unmoved(shot, new KindsLook(), null) != "" && RelicKindsPlan.Unmoved(shot, new KindsLook { Shots = 1 }, null) == "", "a shot");
        }

        [Test]
        private static void TwoScreensAreComparedCastByCast()
        {
            string Differ(KindsLook a, KindsLook b) => string.Join("; ", KindsLook.Differences(a, b));
            T.Equal("", Differ(OneCast(3f), OneCast(3.3f)), "within the way of the message");
            T.Check(Differ(OneCast(3f), OneCast(3.5f)) != "", "half a second");
            T.Check(Differ(OneCast(3f), OneCast(-1f)) != "", "ready on one screen only");
            T.Check(Differ(OneCast(3f, true), OneCast(3f)) != "", "upgraded on one screen only");
            T.Check(Differ(OneCast(3f), new KindsLook()) != "", "cast on one screen only");
            T.Equal("", Differ(new KindsLook { Swings = 9 }, new KindsLook { Swings = 10 }), "the button let go in a stroke");
            T.Check(Differ(new KindsLook { Swings = 9 }, new KindsLook { Swings = 11 }) != "", "two strokes");
            foreach (var one in new[] { new KindsLook { Combo = 1 }, new KindsLook { Shots = 1 }, new KindsLook { PutOut = 1 }, new KindsLook { Minions = 1 }, new KindsLook { Health = 1 }, new KindsLook { Charges = 1 },
                         new KindsLook { Buff = 1f }, new KindsLook { CritSec = 1f }, new KindsLook { Life = 1f } })
                T.Check(Differ(one, new KindsLook()) != "", one.Told);
        }

        [Test]
        private static void ALookComesOverWhole()
        {
            var look = new KindsLook { Round = 12, Busy = true, Swings = 1, Combo = 2, Shots = 3, PutOut = 4, Minions = 5, Health = 6, Charges = 7, Buff = 8.25f, CritSec = 9.5f, Life = 10.75f };
            look.Casts.Add(new KindsLook.OneCast { Rest = -1f, Empowered = true, Damage = 33, Crit = 1.05f });
            look.Casts.Add(new KindsLook.OneCast { Rest = 2.5f, Ready = true });
            string text = look.ToString();
            T.Check(!text.Contains("|"), "the sign between the parts of an answer");
            T.Equal(text, KindsLook.Read(text)!.ToString(), "there and back");
            T.Check(KindsLook.Read("ready") == null && KindsLook.Read("") == null, "no look");
        }

        // relic-kinds-1 2026-12-29_01-42-16, 276.6 s: the look ended in the moment in which the charge came back, which one screen saw.
        [Test]
        private static void ARowOfDashesEndsWithTheChargeBack()
        {
            T.Check(KindsLook.DashesGoOn(1f, 3.4f, false, 1), "it still taps");
            T.Check(KindsLook.DashesGoOn(4f, 3.4f, true, 1) && KindsLook.DashesGoOn(8f, 3.4f, true, 2), "until the last dash has its charge back");
            T.Check(!KindsLook.DashesGoOn(4.1f, 3.4f, false, 1), "it is ready again");
            T.Check(!KindsLook.DashesGoOn(3.5f, 3.4f, true, 99), "free dashes are not waited for");
        }
    }
}

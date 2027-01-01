// Which relic is tried when, and which one is blamed for a difference.
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class RelicSweepTests
    {
        [Test]
        private static void EveryRelicOnceOnEachWizard()
        {
            var all = Enumerable.Range(0, 313).Select(i => "Relic" + i).ToList();
            var parts = Enumerable.Range(1, RelicSweepPlan.Parts).Select(p => RelicSweepPlan.Part(all, p)).ToList();
            T.Equal(string.Join(" ", all.OrderBy(r => r, System.StringComparer.Ordinal)),
                string.Join(" ", parts.SelectMany(p => p).OrderBy(r => r, System.StringComparer.Ordinal)), "all parts together");
            foreach (var part in parts)
            {
                var partners = Enumerable.Range(0, part.Count).Select(i => RelicSweepPlan.Partner(i, part.Count)).ToList();
                T.Equal(part.Count, partners.Distinct().Count(), "each once with the guest");
                T.Check(!partners.Where((p, i) => p == i).Any(), "never the same relic on both");
            }
        }

        // playthrough-loop 2026-12-27_20-30-31_L4: BurnChanceUp was bought and paid by a wizard that had ShockChanceUp. Both became one
        // group at once, and the test waited for BurnChanceUp for 45 s.
        [Test]
        private static void ARelicThatWasBoughtIsFoundInItsGroup()
        {
            const string group = "StatusChanceUpGroupItem";
            var recipes = new Dictionary<string, string[]> { { "Stanzas", new[] { "FireStanza", "IceStanza" } } };
            string As(string relic, string[] carried, params string[] inGroup) =>
                RelicSweepPlan.CarriedAs(relic, carried, r => r == group ? inGroup : new string[0], recipes);
            T.Equal("", As("BurnChanceUp", new[] { "PlayerStart", "ShockChanceUp" }), "before");
            T.Equal(group, As("BurnChanceUp", new[] { "PlayerStart", group }, "ShockChanceUp", "BurnChanceUp"), "after");
            T.Equal("", As("FreezeChanceUp", new[] { "PlayerStart", group }, "ShockChanceUp", "BurnChanceUp"), "the group alone does not say so");
            T.Equal("BurnChanceUp", As("BurnChanceUp", new[] { "BurnChanceUp" }), "alone");
            T.Equal("", As("FireStanza", new[] { "IceStanza" }), "half of a recipe");
            T.Equal("Stanzas", As("FireStanza", new[] { "Stanzas" }), "and the whole");
            T.Equal("", As("BurnChanceUp", new[] { "Stanzas" }), "another recipe");
        }

        [Test]
        private static void TheDuelLeavesOutOnlyWhatPreventsIt()
        {
            var all = Enumerable.Range(0, 312).Select(i => "Relic" + i).ToList();
            all.Add("BuffWithFriendship");
            var tried = Enumerable.Range(1, RelicSweepPlan.Parts).SelectMany(p => RelicSweepPlan.DuelPart(all, p)).ToList();
            T.Equal(312, tried.Distinct().Count(), "every other relic");
            T.Equal(312, tried.Count, "once");
            T.Check(!tried.Contains("BuffWithFriendship"), "no duel with it");
        }

        // With the starting arcana these relics changed nothing that a screen could show (checklist of 2026-12-28).
        [Test]
        private static void ARelicForSomeArcanaGetsOne()
        {
            T.Equal("", RelicSweepPlan.ArcanaOrder(new[] { "PlayerStart", "FrostAura" }), "the others keep the arcana of the start");
            T.Equal("arcana 1 0 UseEarthAxeBasic", RelicSweepPlan.ArcanaOrder(new[] { "FrostAura", "BasicChargeTimeUp" }), "the one who tries it");
            T.Equal("arcana 0 4 UseWindMinion 1 0 UseEarthAxeBasic", RelicSweepPlan.ArcanaOrder(new[] { "SummonHealthItem", "ReduceBasicChargeTime" }), "both");
            T.Equal("Player+UseBaseMinion.maxSummonStat", RelicSweepPlan.NumberMissing("SummonHealthItem", new string[0]), "a number that stays as it was fails the relic");
            T.Check(RelicSweepPlan.NumberMissing("SummonHealthItem", new[] { "Player+UseBaseMinion.maxSummonStat" }) == null, "it changed");
            T.Check(RelicSweepPlan.NumberMissing("FrostAura", new string[0]) == null, "nothing is asked of the others");
        }

        // Relics that want seven arcana of one element were tried only with the arcana of the start, where they do nothing.
        [Test]
        private static void HandsOfSeven()
        {
            string[] basics = { "B1", "B2" }, dashes = { "D1" }, rest = { "R1", "R2", "R3", "R4", "R5", "R6" };
            string Hand(string hand) => string.Join(" ", RelicSweepPlan.Hand(hand, basics, dashes, rest, "X")!);
            T.Equal("B1 D1 R1 R2 R3 R4 R5", Hand(RelicSweepPlan.FullHand), "seven of the element, the last one spare");
            T.Equal("B1 D1 R1 R2 R3 X R5", Hand(RelicSweepPlan.SixHand), "one slot of another");
            T.Equal("B1 D1 R1 R2 R3 R5 X", Hand(RelicSweepPlan.SwappedHand), "that slot and the spare one have changed places");
            T.Check(RelicSweepPlan.Hand(RelicSweepPlan.FullHand, basics, dashes, new[] { "R1", "R2", "R3", "R4" }, "X") == null, "too few");
            T.Equal("Water", RelicSweepPlan.ElementFor("SevenFlushWater"), "its element");
            T.Check(RelicSweepPlan.ElementFor("FrostAura") == null, "the others need none");
        }

        [Test]
        private static void ListsHaveReasons()
        {
            foreach (var entry in RelicSweepPlan.ByDesign.Concat(RelicSweepPlan.Stays))
                T.Check(entry.Length == 3 && entry[2].Length > 0, entry[0]);
            foreach (var entry in RelicSweepPlan.NotAround) T.Check(entry.Length == 3 && entry[2].Length > 0, entry[0]);
            foreach (var entry in RelicSweepPlan.NotUsable.Concat(RelicSweepPlan.NoDuel)) T.Check(entry.Length == 2 && entry[1].Length > 0, entry[0]);
            var batched = RelicSweepPlan.LoadBatches.SelectMany(b => b).ToList();
            T.Equal(batched.Count, batched.Distinct().Count(), "each load relic in one batch");
            T.Equal(0, RelicSweepPlan.LoadBatches.Length % 2, "the batches are halved");
        }

        // relics-11, -14 and relics-duel-10, -13 of 2026-12-27: bonuses that stayed. The mod takes them back, so none may stay.
        [Test]
        private static void OnlyLostArcanaMayStayAfterARelic()
        {
            string? Reason(string relic, string section) => RelicSweepPlan.ReasonOf(RelicSweepPlan.Stays, relic, section);
            foreach (string relic in new[] { "EmpowerBasicItem", "MoveSpeedUpPerCD", "DefenseUpOnTakeDamage" })
                T.Check(Reason(relic, "stats") == null && Reason(relic, "arcana") == null, relic + ": a bonus that stays is a fault");
            T.Check(Reason("ResurrectArcanaLoss", "arcana") != null && Reason("ResurrectArcanaLoss", "stats") == null, "arcana only");
            T.Check(!RelicSweepPlan.IsAround("StoreRestock", "currentSI") && RelicSweepPlan.IsAround("StoreRestock", "other"), "the shelf of the restocker");
        }

        [Test]
        private static void OnlyThreeRelicsOutliveThreeDeadlyBlows()
        {
            const string Other = "DefenseUpOnTakeDamage";
            int? Takes(string strikers, string own) => RelicSweepPlan.DeadlyBlowTakes(strikers, own, 500);
            T.Equal(50, Takes(Other, "CapDamageItem"), "a tenth");
            T.Equal(99, Takes(Other, "FlatDamage"), "always the same");
            T.Equal(99, Takes("FlatDamage", Other), "for both wizards");
            T.Equal(0, Takes(Other, "EvadeCrit"), "no critical one");
            T.Check(Takes("CapDamageItem", Other) == null && Takes("EvadeCrit", Other) == null && Takes(Other, Other) == null, "any other: three have to do");
        }

        [Test]
        private static void ChangeNamesWhatCameAndWent()
        {
            var change = RelicLook.Change("P0.max|100\nP0.stats|a=1\ngold|5\n", "P0.max|120\nP0.stats|a=1\ngold|5\n");
            T.Equal("P0.max", string.Join(" ", change.Keys), "only what changed");
            T.Equal("-100, +120", change["P0.max"], "both values");
            T.Equal(0, RelicLook.SlotOf("P0.max"), "slot");
            T.Equal(-1, RelicLook.SlotOf("gold"), "shared");
            T.Equal("max", RelicLook.NameOf("P0.max"), "name");
        }

        [Test]
        private static void ANumberIsShownOnlyIfItChangedAlike()
        {
            string Fields(string host, string guest) =>
                string.Join(" ", RelicLook.Fields(RelicLook.Change("", host), RelicLook.Change("", guest)).ToArray());
            const string gold = "team|LootManager.globalGoldModifier:GoldUp=0.25\n", held = "P1.arcana|Player+MeleeAttackState.autoHoldStat:Auto=True\n";
            T.Equal("Player+MeleeAttackState.autoHoldStat LootManager.globalGoldModifier", Fields(gold + held, gold + held), "both");
            T.Equal("LootManager.globalGoldModifier", Fields(gold + held, gold), "one that the guest does not have");
            T.Equal("", Fields(gold, gold.Replace("0.25", "0.5")), "another amount");
            T.Equal("", Fields("P0.stats|cooldown:Clock=-0.1\nP0.relics|Clock\n", "P0.stats|cooldown:Clock=-0.1\nP0.relics|Clock\n"), "not a field of the game");
        }

        [Test]
        private static void WhatDifferedBeforeDoesNotCount()
        {
            var host = RelicLook.Change("platinum|100\n", "platinum|100\nP1.stats|x=1\n");
            var guest = RelicLook.Change("platinum|7\n", "platinum|7\n");
            var found = RelicLook.Differences(host, guest);
            T.Equal("P1.stats", string.Join(" ", found.Keys), "sections");
            T.Equal("host +x=1; guest no change", found["P1.stats"], "text");
        }

        [Test]
        private static void PursesAreComparedByWhatTheyGainOrLose()
        {
            var host = RelicLook.Change("platinum|platinum 100\n", "platinum|platinum 120\n");
            var guest = RelicLook.Change("platinum|platinum 350\n", "platinum|platinum 370\n");
            T.Equal(0, RelicLook.Differences(host, guest).Count, "the same gain in other purses");
            var paidTwice = RelicLook.Change("platinum|platinum 350\n", "platinum|platinum 380\n");
            T.Equal("host by +20; guest by +30", RelicLook.Differences(host, paidTwice)["platinum"], "another gain");
            T.Equal("host by +20; guest no change", RelicLook.Differences(host, RelicLook.Change("", ""))["platinum"], "no gain");
        }

        private static RelicVerdicts Tried(params string[] relics)
        {
            var verdicts = new RelicVerdicts();
            foreach (string relic in relics) { verdicts.Tried(relic, 0); verdicts.Tried(relic, 1); }
            return verdicts;
        }

        [Test]
        private static void TheRelicOfBothStepsIsToBlame()
        {
            var verdicts = Tried("A", "B", "C");
            verdicts.SharedProblem("A", "B", "gold", "gold differs");
            verdicts.SharedProblem("C", "A", "gold", "gold differs again");
            var result = verdicts.Result(new[] { "A", "B", "C" }, 2);
            T.Equal("gold differs // gold differs again", result["A"], "A");
            T.Equal("", result["B"], "B");
            T.Equal("", result["C"], "C");
        }

        [Test]
        private static void BothAreNamedWhenItIsUnclear()
        {
            var verdicts = Tried("A", "B");
            verdicts.SharedProblem("A", "B", "gold", "gold differs");
            var result = verdicts.Result(new[] { "A", "B" }, 2);
            T.Equal("gold differs (or it was B)", result["A"], "A");
            T.Equal("gold differs (or it was A)", result["B"], "B");
        }

        [Test]
        private static void EachRelicKnowsItsMoment()
        {
            T.Equal("kill,critical hit", string.Join(",", RelicSweepPlan.NeededBy("VampireSet")), "two moments");
            T.Equal(RelicSweepPlan.Number, string.Join(",", RelicSweepPlan.NeededBy("DamageUp")), "a plain number");
            T.Equal(0, RelicSweepPlan.NeededHere("StageMap").Count, "relics-* loads no floor");
            T.Equal("its floor is loaded in relics-floors, not here", RelicSweepPlan.NotHere("StageMap"), "and says so");
            T.Equal("the doctor takes it in room-npcs, not here", RelicSweepPlan.NotHere("TokenDoctor"), "another scenario");
            T.Equal("", RelicSweepPlan.NotHere("DamageUp"), "nothing to say");
            foreach (string[] needs in RelicSweepPlan.Needs) T.Equal(needs.Length, needs.Distinct().Count(), needs[0] + ": one is named twice");
            T.Equal("", string.Join(",", RelicSweepPlan.HealsOnLoad.Except(RelicSweepPlan.LoadBatches.SelectMany(b => b))), "heals on a load that never comes");
            T.Equal("", string.Join(",", RelicSweepPlan.Lethal.Where(r => string.Join(",", RelicSweepPlan.NeededBy(r)) != RelicSweepPlan.Deadly)), "their moment is the deadly blow");
            T.Equal("", string.Join(",", RelicSweepPlan.Needs.Where(n => n[0] == RelicSweepPlan.Load).SelectMany(n => n.Skip(1))
                .Except(RelicSweepPlan.LoadBatches.SelectMany(b => b))), "a load that relics-floors does not do with it");
            T.Equal("", string.Join(",", RelicSweepPlan.Needs.Where(n => n[0] == RelicSweepPlan.Fellow).SelectMany(n => n.Skip(1))
                .Except(RelicSweepPlan.Fellows.Select(f => f[0]))), "no fellow is given");
            T.Equal("", string.Join(",", RelicSweepPlan.Harms.Select(h => h[1]).Where(r => !RelicSweepPlan.NeededBy(r).Contains(RelicSweepPlan.Burned))), "a harm that nobody waits for");
        }

        // 182 of 626 turns of the sweep proved nothing and were green (28 December). coverage/relics.txt is every relic of the game: PatchCheck compares them.
        [Test]
        private static void EveryRelicOfTheGameHasItsAnswer()
        {
            string[] game = System.IO.File.ReadAllLines(System.IO.Path.Combine(InteractionTests.Root(), "coverage/relics.txt")).Where(line => line != "" && line[0] != '#').ToArray();
            T.Check(game.Length > 300 && game.Distinct().Count() == game.Length, game.Length + " relics");
            var moved = RelicSweepPlan.Needs.SelectMany(n => n.Skip(1)).Distinct().ToList();
            var elsewhere = RelicSweepPlan.Elsewhere.Select(e => e[0]).ToList();
            T.Equal("", string.Join(",", game.Except(moved).Except(elsewhere)), "no moment: add them to Needs, or to Elsewhere with the scenario");
            T.Equal("", string.Join(",", moved.Intersect(elsewhere)), "in both tables");
            T.Equal("", string.Join(",", RelicSweepPlan.NamedByHand().Except(game)), "not a relic of the game");
        }

        // A scenario that is said to bring a moment about has to know the relic.
        [Test]
        private static void ElsewhereIsReallyThere()
        {
            var tests = System.IO.Directory.GetFiles(System.IO.Path.Combine(InteractionTests.Root(), "WolMultiplayer/AutoTest"), "*.cs")
                .Where(file => !file.EndsWith("RelicSweepPlan.cs")).Select(System.IO.File.ReadAllText).ToList(); // it names all of them itself
            foreach (string[] row in RelicSweepPlan.Elsewhere.Where(e => e[1] != ""))
            {
                string name = row[0].StartsWith("Token") ? row[0].Substring(5) : row[0];
                T.Check(RelicKindsPlan.Rows.Any(r => r.Relic == row[0] && "relic-kinds-" + r.Part == row[1]) || tests.Any(code => code.Contains($"\"{row[1]}\"") && code.Contains(name)), $"{row[1]} does not name {row[0]}");
            }
        }

        [Test]
        private static void NotTriedIsNotPassed()
        {
            var verdicts = new RelicVerdicts();
            verdicts.Tried("A", 1);
            T.Equal("tried on 1 of 2 wizards", verdicts.Result(new[] { "A" }, 2)["A"], "A");
        }
    }
}

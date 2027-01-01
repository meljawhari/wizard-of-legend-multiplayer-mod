using System;
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    // Who does what in the tests that play by a list: the host, the first guest, the second. Counted from the lists themselves, so that no deed can go to one of them for good.
    internal static class TurnsTests
    {
        private const int Seeds = 200;

        private sealed class Row
        {
            internal readonly int[] By = new int[4];
            internal string OnlyGuests = ""; // why the host never does it
        }

        private static string Table(SortedDictionary<string, Row> rows) => string.Join("\n", rows.Select(r =>
            $"{r.Key,-34} host {r.Value.By[0],6}  first guest {r.Value.By[1],6}  second guest {r.Value.By[2],6}{(r.Value.By[3] > 0 ? $"  third guest {r.Value.By[3],6}" : "")}").ToArray());

        // No less than this share of what an even one would be, for everybody who can do it.
        private static void Judge(SortedDictionary<string, Row> rows, double least, int wizards = 3)
        {
            Console.WriteLine(Table(rows));
            foreach (var row in rows)
            {
                bool guests = row.Value.OnlyGuests != "";
                int all = row.Value.By.Sum(), from = guests ? 1 : 0;
                T.Check(all > 0, row.Key + ": never comes");
                T.Check(!guests || row.Value.By[0] == 0, row.Key + ": the host does it after all: take the reason away");
                for (int slot = from; slot < wizards; slot++)
                    T.Check(row.Value.By[slot] >= least * all / (wizards - from), $"{row.Key}: slot {slot} does {row.Value.By[slot]} of {all}");
            }
        }

        private static Row Of(SortedDictionary<string, Row> rows, string name, string onlyGuests = "")
        {
            if (!rows.TryGetValue(name, out var row)) rows[name] = row = new Row { OnlyGuests = onlyGuests };
            return row;
        }

        [Test]
        private static void TheRandomPlayersDeedsGoToEverybody()
        {
            var rows = new SortedDictionary<string, Row>(StringComparer.Ordinal);
            for (int seed = 1; seed <= Seeds; seed++)
            {
                foreach (var form in new[] { MomentForm.Coop, MomentForm.Fight, MomentForm.Versus })
                    foreach (var deed in MomentPlan.Make(seed, 3, form).All.SelectMany(s => s.Deeds)) Of(rows, $"{form} {deed.Kind}").By[deed.Wizard]++;
                foreach (var deed in MomentPlan.MakeRefused(seed, 3).All.SelectMany(s => s.Deeds))
                    Of(rows, "Refused " + deed.Kind, "nobody refuses the host's own press").By[deed.Wizard]++;
            }
            var kinds = Enum.GetValues(typeof(DeedKind)).Cast<DeedKind>().ToList();
            foreach (var kind in kinds)
            {
                T.Check(rows.ContainsKey("Coop " + kind) && rows.ContainsKey("Fight " + kind), kind + " comes in co-op");
                // Nothing lies in the arena, and the world goes on behind a menu there.
                T.Check(rows.ContainsKey("Versus " + kind) != (kind == DeedKind.PickUp || kind == DeedKind.Pause), kind + " in versus");
            }
            Judge(rows, 0.85);
        }

        [Test]
        private static void TheMomentsGoToEverybody()
        {
            var rows = new SortedDictionary<string, Row>(StringComparer.Ordinal);
            var beside = new SortedDictionary<string, Row>(StringComparer.Ordinal);
            for (int seed = 0; seed < Seeds; seed++)
                foreach (bool versus in new[] { false, true })
                    foreach (var cell in MomentTable.Build(versus, seed))
                    {
                        string form = versus ? "versus " : "co-op ";
                        bool guests = cell.Phase == MomentPhase.Press || cell.Then == MomentThen.Refused;
                        string why = guests ? "nobody refuses the host's own press" : cell.Thing == MomentThing.Drop ? "the host's connection cannot be cut"
                            : cell.Thing == MomentThing.StallOwn || cell.Thing == MomentThing.StallFriend || cell.Thing == MomentThing.StallHost ? "the host's standing still is a kind of its own" : "";
                        Of(rows, form + cell.Thing + (guests ? ", refused" : ""), why).By[cell.Caster]++;
                        Of(beside, form + "beside").By[cell.Other]++;
                        if (cell.Thing == MomentThing.Both) Of(beside, form + "strikes the same enemy").By[cell.Other]++;
                    }
            // One row of the table is the host's or a guest's for good, so with three or four rows of a thing it can be one to three.
            Judge(rows, 0.5);
            Judge(beside, 0.5);
        }

        // By the names of the arcana; the elements of the sweeps have some 15 to 30 each.
        [Test]
        private static void BothGuestsAreRefused()
        {
            var rows = new SortedDictionary<string, Row>(StringComparer.Ordinal);
            foreach (string id in MomentTable.Arcana) Of(rows, "refused-sweep", "nobody refuses the host's own press").By[WhoDoes.GuestFor(id)]++;
            foreach (string id in MomentTable.Signatures) Of(rows, "refused-sweep signatures", "nobody refuses the host's own press").By[WhoDoes.GuestFor(id + "-signature")]++;
            Judge(rows, 0.8);
        }

        // Half an hour has four laps at the least, or some twenty rounds.
        [Test]
        private static void InTheSoakEverybodyBuysAndFalls()
        {
            int[] three = { 0, 1, 2 }, four = { 0, 1, 2, 3 };
            var rows = new SortedDictionary<string, Row>(StringComparer.Ordinal);
            for (int lap = 0; lap < 3; lap++)
            {
                Of(rows, "soak buys").By[WhoDoes.Buys(three, lap)]++;
                Of(rows, "soak falls").By[WhoDoes.Falls(three, lap)]++;
                var all = WhoDoes.InTurn(three, lap);
                T.Equal("0,1,2", string.Join(",", all.OrderBy(slot => slot)), "everybody falls at the end");
                Of(rows, "soak falls last").By[all[2]]++;
            }
            for (int lap = 0; lap < 6; lap++)
            {
                Of(rows, "soak is hurt but stands").By[WhoDoes.Stands(three, lap)]++;
                T.Check(WhoDoes.Stands(three, lap) != WhoDoes.Falls(three, lap), "the script lets another one fall");
            }
            Judge(rows, 1);
            var versus = new SortedDictionary<string, Row>(StringComparer.Ordinal);
            for (int round = 0; round < 4; round++)
            {
                var standing = four.ToList();
                while (standing.Count > 1) standing.Remove(WhoDoes.NextToFall(four, standing, round));
                Of(versus, "versus stands last").By[standing[0]]++;
            }
            Judge(versus, 1, 4);
            T.Equal(3, WhoDoes.NextToFall(four, new[] { 2, 3 }, 0), "a wizard of the bots' choice has fallen already");
        }

        [Test]
        private static void InThePlaythroughsEverybodyHasAFloor()
        {
            var rows = new SortedDictionary<string, Row>(StringComparer.Ordinal);
            for (int area = 0; area < 3; area++)
            {
                for (int floor = 1; floor <= 2; floor++) Of(rows, "playthrough floor").By[WhoDoes.OnFloor(area, floor, 3)]++;
                Of(rows, "playthrough after the boss").By[WhoDoes.AfterBoss(area, 3)]++;
            }
            int[] party = { 0, 1, 2 };
            for (int area = 0; area < 3; area++)
                foreach (int fight in new[] { 2 * area + 1, 2 * area + 2, area }) // PlaythroughProof: its floors and its boss
                {
                    Of(rows, "playthrough-earth is hurt but stands").By[WhoDoes.Stands(party, fight)]++;
                    Of(rows, "playthrough-earth goes in weak").By[WhoDoes.Weak(party, fight)]++;
                    T.Check(WhoDoes.Stands(party, fight) != WhoDoes.Weak(party, fight), "the weak one can fall");
                }
            for (int area = 0; area < 5; area++) Of(rows, "playthrough-rush floor").By[WhoDoes.OnFloor(area, 1, 3)]++;
            Judge(rows, 0.6);
        }

        // soak-coop-3p 2026-12-30_16-33-58, 340.2 s: the buyer died of its poison as it came to the shop
        [Test]
        private static void TheNextOneWhoLivesBuysForOneWhoFell()
        {
            for (int lap = 0; lap < 6; lap++)
                for (int fall = 0; fall <= 3; fall++) // so many die on their way to the shelf
                {
                    var living = new List<int> { 0, 1, 2 };
                    var came = new List<int>();
                    int bought = -1;
                    while (living.Count > 0)
                    {
                        int slot = WhoDoes.Buys(living, lap);
                        came.Add(slot);
                        if (came.Count <= fall) living.Remove(slot);
                        else bought = slot;
                        if (WhoDoes.BuyingIsOver(living.Contains(slot), bought == slot)) break;
                    }
                    T.Equal(came.Count, new HashSet<int>(came).Count, "nobody comes twice");
                    T.Equal(System.Math.Min(fall + 1, 3), came.Count, "so many come");
                    T.Equal(fall < 3, bought >= 0, "somebody buys as long as one lives");
                }
            T.Check(WhoDoes.BuyingIsOver(false, true), "one that falls after it has bought");
        }
    }
}

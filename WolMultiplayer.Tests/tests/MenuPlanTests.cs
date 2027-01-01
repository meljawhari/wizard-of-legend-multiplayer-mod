using System;
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    // moments-random-menus: every deed comes up at every moment, for the host and each guest alike, and the judge sees what it is there for.
    internal static class MenuPlanTests
    {
        private const int Seeds = 400, Wizards = 3;

        private static void Same<TValue>(TValue expected, TValue actual, string what = "not the same") => T.Equal(expected, actual, what);

        [Test]
        private static void EveryDeedAtEveryMomentForHostAndGuestsAlike()
        {
            foreach (bool versus in new[] { false, true })
            {
                var seen = new Dictionary<string, int[]>();
                for (int seed = 1; seed <= Seeds; seed++)
                {
                    var once = new HashSet<string>();
                    foreach (var one in MenuPlan.Make(seed, Wizards, versus))
                    {
                        T.Check(one.Acts.Select(a => a.Wizard).OrderBy(w => w).SequenceEqual(Enumerable.Range(0, Wizards)), $"seed {seed}: not one deed for each: {one}");
                        foreach (var act in one.Acts)
                        {
                            string what = act.Deed + " " + act.Moment;
                            once.Add(what);
                            if (!seen.ContainsKey(what)) seen.Add(what, new int[Wizards]);
                            seen[what][act.Wizard]++;
                            bool keeper = act.Deed == MenuDeed.Talk || act.Deed == MenuDeed.Shop;
                            T.Check(!keeper || one.From == MenuPlace.Room, "a keeper outside of his room: " + one);
                            T.Check(act.Wizard > 0 || act.Deed < MenuDeed.Leave, "the host leaves: " + one);
                            T.Check(act.Ms >= 0 && (act.Deed == MenuDeed.Wheel) == (act.HeldMs > 0), "times: " + one);
                        }
                        T.Check(one.Acts.Count(a => a.Deed >= MenuDeed.Leave) <= 1, "two leave at once: " + one);
                        T.Check(one.Gone == null || !one.ByBlow, "somebody leaves at a fall: " + one);
                        T.Check(one.Gone?.Deed != MenuDeed.Join || one.Acts.All(a => a == one.Gone || a.Moment != MenuMoment.Before), "before a moment nobody knows: " + one);
                        T.Check(!one.ByBlow || one.Acts.Any(a => a.Deed == MenuDeed.Pause) || one.Acts.Select(a => a.Deed).Distinct().Count() == 1, "nobody pauses at the fall: " + one);
                        // With everybody in the pause menu the world stands, and nobody could change the level.
                        T.Check(one.Acts.Count(a => a.Deed == MenuDeed.Pause && a.Moment == MenuMoment.Before) < Wizards, "all pause before: " + one);
                    }
                    int kinds = MenuPlan.ButtonsIn(versus).Length * MenuPlan.Moments.Length + 4 + 5;
                    T.Check(once.Count >= (versus ? kinds - 8 : kinds - 3), $"seed {seed}: only {once.Count} of {kinds} in one run");
                    foreach (MenuDeed deed in Enum.GetValues(typeof(MenuDeed)))
                    {
                        bool has = !versus || !MenuPlan.NotInVersus.Contains(deed); // the arena has no map
                        T.Check(once.Any(w => w.StartsWith(deed + " ", StringComparison.Ordinal)) == has, $"seed {seed}: {(has ? "no" : "in versus a")} {deed}");
                    }
                }
                Same(MenuPlan.ButtonsIn(versus).Length * MenuPlan.Moments.Length + 4 + 5, seen.Count);
                foreach (var one in seen)
                {
                    bool leaves = one.Key.StartsWith("Leave", StringComparison.Ordinal) || one.Key.StartsWith("Join", StringComparison.Ordinal);
                    var counts = one.Value.Skip(leaves ? 1 : 0).ToArray();
                    // A guest that is away presses nothing: up to one event of six.
                    T.Check(counts.Min() >= 80 && counts.Min() >= 0.65 * counts.Max(), $"{(versus ? "versus" : "co-op")} {one.Key}: {string.Join("/", one.Value)} for wizard 0/1/2");
                }
                Console.WriteLine($"  {(versus ? "versus" : "co-op")}: " + string.Join(", ", seen.OrderBy(s => s.Key).Select(s => $"{s.Key} {string.Join("/", s.Value)}")));
            }
        }

        [Test]
        private static void TheSameSeedIsTheSameListAndAFileOfItToo()
        {
            foreach (bool versus in new[] { false, true })
            {
                var list = MenuPlan.Make(7, Wizards, versus);
                string text = MenuPlan.Write(7, versus, list);
                Same(text, MenuPlan.Write(7, versus, MenuPlan.Make(7, Wizards, versus)));
                Same(text, MenuPlan.Write(7, versus, MenuPlan.Read(text)));
                T.Check(text != MenuPlan.Write(7, versus, MenuPlan.Make(8, Wizards, versus)), "another seed, the same list");
                T.Check(text.IndexOf('|') < 0, "'|' parts the orders");
            }
        }

        // moments-random-menus 2026-12-29_20-43-32: 0.6 s for a menu that needs 2.3 s, and none opened in a whole run.
        [Test]
        private static void AShopHasTheTimeToOpenInEveryRun()
        {
            foreach (bool versus in new[] { false, true })
                for (int seed = 1; seed <= Seeds; seed++)
                {
                    var plan = MenuPlan.Make(seed, Wizards, versus);
                    foreach (var one in plan)
                        foreach (var act in one.Acts.Where(a => a.Moment == MenuMoment.Before && a.Deed < MenuDeed.Leave))
                            T.Check(one.LeadSec(1f) >= act.Ms / 1000f + 0.4f, $"seed {seed}: the level changes too early for {act} of {one}");
                    var shops = plan.SelectMany(one => one.Acts).Where(a => a.Deed == MenuDeed.Shop && a.Moment == MenuMoment.Before).ToList();
                    T.Check(shops.Count > 0 && shops[0].Ms >= 4000, $"seed {seed} {(versus ? "versus" : "co-op")}: no shop has 4 s; {string.Join(", ", shops.Select(a => a.ToString()))}");
                }
        }

        // The round that a guest who has come back only watches is won by one of the others, and by another than the next one: two rounds won end the match.
        [Test]
        private static void WhoWinsTheWatchedRoundDoesNotWinTheNextOne()
        {
            for (int number = 1; number <= 30; number++)
                for (int guest = 1; guest < Wizards; guest++)
                {
                    int wins = new MenuEvent { Number = number }.WinnerWithout(guest, Wizards), next = MenuEvent.WinnerOf(number + 1, Wizards);
                    T.Check(wins >= 0 && wins < Wizards && wins != guest && wins != next, $"event {number}, P{guest} watches: P{wins} wins it, P{next} the next one");
                }
        }

        private static List<MenuLook> Screens() => Enumerable.Range(0, Wizards).Select(slot => new MenuLook
        {
            Slot = slot, Scene = "Floor", Floor = "1-2", Paused = "000", State = "Idle", Paths = new[] { 2f, 2f, 2f },
        }).ToList();

        [Test]
        private static void TheJudgeSeesEveryFault()
        {
            Same(0, MenuVerdict.WhileOpen(Screens(), false).Count + MenuVerdict.Closed(Screens()).Count + MenuVerdict.Walked(Screens(), new[] { 0, 1, 2 }).Count);

            void Wrong(Action<List<MenuLook>> what, bool open, string says)
            {
                var screens = Screens();
                what(screens);
                var wrong = open ? MenuVerdict.WhileOpen(screens, false) : MenuVerdict.Closed(screens);
                T.Check(wrong.Any(w => w.Contains(says)), $"'{says}' not in: {string.Join("; ", wrong)}");
            }

            // One screen has not heard that the host pauses.
            Wrong(s => { s[0].OwnPause = true; s[0].Paused = s[1].Paused = "100"; }, true, "P2's screen says 000");
            Wrong(s => s[1].Open.Add("equipment:P2"), true, "a menu of somebody else");
            Wrong(s => s[2].Time = 0f, true, "time runs at 0 for P2");
            Wrong(s => s[1].WorldPaused = true, true, "the world stands for P1");
            Wrong(s => s[1].Floor = "1-1", true, "P1 is in Floor 1-1");
            Wrong(s => s[1].Loading = true, false, "still loading");
            Wrong(s => s[2].Open.Add("dialogue"), false, "still open on P2");
            Wrong(s => s[0].Paused = "010", false, "still says 010");
            Wrong(s => s[0].Wheel = true, false, "the wheel");
            Wrong(s => s[0].Time = 0.3f, false, "time runs at 0.3");
            Wrong(s => s[2].Error = "x", false, "error on P2");

            var stuck = Screens();
            stuck[1].Paths[2] = 0.2f;
            Same(1, MenuVerdict.Walked(stuck, new[] { 0, 1, 2 }).Count);
            Same(0, MenuVerdict.Walked(stuck, new[] { 0, 1 }).Count); // P2 lies dead: it need not walk
        }

        [Test]
        private static void TheWorldStandsWhileAllPauseButNeverInVersus()
        {
            var screens = Screens();
            foreach (var s in screens) { s.OwnPause = true; s.Paused = "111"; s.WorldPaused = true; s.Time = 0f; s.Open.Add("pause"); }
            Same(0, MenuVerdict.WhileOpen(screens, false).Count);
            Same(2 * Wizards, MenuVerdict.WhileOpen(screens, true).Count);
            foreach (var s in screens) { s.WorldPaused = false; s.Time = 1f; }
            Same(0, MenuVerdict.WhileOpen(screens, true).Count);
            Same(2 * Wizards, MenuVerdict.WhileOpen(screens, false).Count);
        }

        [Test]
        private static void ALookComesOverAsItIs()
        {
            var look = Screens()[1];
            look.Open.AddRange(new[] { "pause", "equipment:P1" });
            look.Error = "a|b~c";
            look.Time = 0.25f;
            look.Wheel = look.OwnPause = true;
            string text = look.Write();
            T.Check(text.IndexOf('|') < 0, "'|' parts the answers");
            Same(text, MenuLook.Read(text).Write());
            Same("pause equipment:P1", string.Join(" ", MenuLook.Read(text).Open));
        }
    }
}

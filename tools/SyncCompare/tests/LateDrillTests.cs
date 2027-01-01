// fresh-drill lets drills of the host's strike too early on purpose, and says so for each.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class LateDrillTests
    {
        private static Ev New(double at, string kind, string key, params string[] fields) => new Ev { T = Session.T0 + (long)Math.Round(at * 1000), Kind = kind, Key = key, F = fields };

        private static void Strike(List<Ev> side, double at, string x)
        {
            side.Add(New(at, "cos", "901", "HitSparkEmitter", x, "38.55"));
            side.Add(New(at, "snd", "902", "ImpactEarth", x, "38.75", "1", "0", "0", "-1.00", "1.00"));
        }

        // 2026-12-29_16-44-22, 35.5 s: eight drills a round, 0.31 s from each other, each strikes 15 ms after it was made; then the one that turns strikes on both screens.
        [Test]
        private static void OnlyTheStrikeThatTheTestSaidIsLeftOut()
        {
            foreach (var (what, said, wordX, afterMs, onGuest, clean) in new[]
            {
                ("as recorded", true, "0.00", 15, false, true), ("the test did not say it", false, "0.00", 15, false, false), ("said of another place", true, "5.00", 15, false, false),
                ("long after the word", true, "0.00", 120, false, false), ("before the word", true, "0.00", -15, false, false),
            })
            {
                var s = new Session();
                for (int i = 0; i < 8; i++)
                {
                    double at = 50 + 0.31 * i;
                    if (said) s.Host.Add(New(at, "apart", "drill", wordX, "38.00"));
                    Strike(s.Host, at + afterMs / 1000.0, "0.00");
                }
                foreach (var side in new[] { s.Host, s.Guest }) Strike(side, 52.6, "0.00");
                Look(what, clean, s, "cos", "snd");
            }
        }

        // The guest's drills are the ones that the test is about.
        [Test]
        private static void StrikesOfTheGuestsAreTold()
        {
            var s = new Session();
            for (int i = 0; i < 8; i++)
            {
                s.Host.Add(New(50 + 0.31 * i, "apart", "drill", "0.00", "38.00"));
                Strike(s.Guest, 50.015 + 0.31 * i, "0.00");
            }
            foreach (var side in new[] { s.Host, s.Guest }) Strike(side, 52.6, "0.00");
            Look("the guest's alone struck early", false, s, "cos", "snd");
        }

        // One word leaves out one strike.
        [Test]
        private static void ASecondStrikeAfterOneWordIsTold()
        {
            var s = new Session();
            for (int i = 0; i < 8; i++)
            {
                s.Host.Add(New(50 + 0.31 * i, "apart", "drill", "0.00", "38.00"));
                Strike(s.Host, 50.015 + 0.31 * i, "0.00");
                Strike(s.Host, 50.155 + 0.31 * i, "0.00");
            }
            foreach (var side in new[] { s.Host, s.Guest }) Strike(side, 52.6, "0.00");
            Look("each struck twice", false, s, "cos", "snd");
        }

        private static void Look(string what, bool clean, Session s, params string[] kinds)
        {
            foreach (var list in new[] { s.Host, s.Guest })
            {
                var sorted = list.OrderBy(e => e.T).ToList();
                list.Clear();
                list.AddRange(sorted);
            }
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            foreach (string kind in kinds)
            {
                var found = c.Mismatches.Where(m => m.Kind == kind).Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}, {kind}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }
    }
}

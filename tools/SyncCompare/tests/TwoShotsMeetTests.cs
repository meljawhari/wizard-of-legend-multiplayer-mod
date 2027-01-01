using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // TwoShotsMeet.cs, as playthrough-earth 2026-12-30_17-08-13 recorded it (405.1 to 405.8 s), and beside it those that stay differences.
    internal static class TwoShotsMeetTests
    {
        private const string Wizard = "w1", Fire = "FlameBuster";

        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + (long)Math.Round(ms), Kind = kind, Key = key, F = f };

        private static void Fires(List<Ev> side, int key, double second, double ring, double x, double y, double firstX = 349.88)
        {
            void Shot(double at, double sx, double sy) => side.Add(New(at, "prj", key++.ToString(), Wizard, Fire, Session.N(sx), Session.N(sy), "4-4-4-4", "Effect"));
            Shot(0, firstX, -252.48);
            Shot(second, 349.77, -252.24);
            foreach (var (dx, dy) in new[] { (0.20, 0.06), (0.09, 0.05), (-0.01, 0.02), (-0.10, -0.03), (-0.18, -0.10) }) Shot(ring, x + dx, y + dy);
            side.Add(New(ring + 1, "snd", (9000 + key).ToString(), "VacuumExplosion", Session.N(x + 0.19), Session.N(y - 0.44), "1", "0", "0", "-1.00", "1.00"));
            side.Add(New(ring + 210, "cos", (9000 + key).ToString(), "SmokeEmitter", Session.N(x + 0.19), Session.N(y - 0.44), "-", "-", "-", "-"));
        }

        [Test]
        private static void TwoFiresMeetFurtherOnAfterALongPicture()
        {
            foreach (var (what, later, picture, x, y, firstX, clean) in new[]
            {
                ("as recorded", 355, 114, 348.23, -248.64, 349.88, true), ("no long picture", 355, 0, 348.23, -248.64, 349.88, false), ("a short one", 355, 55, 348.23, -248.64, 349.88, false),
                ("cast no later", 249, 114, 348.23, -248.64, 349.88, false), ("further than it flies", 355, 114, 347.0, -245.5, 349.88, false), ("begun elsewhere", 355, 114, 348.23, -248.64, 351.6, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind is "prj" or "slow" && Math.Abs(e.T - Session.T0 - 50400) < 1500);
                Fires(s.Host, 7000, later, later + 67, x, y, firstX);
                Fires(s.Guest, 7000, 249, 282, 348.85, -250.10);
                if (picture > 0) s.Host.Add(New(248, "feel", "-", "hitchMs", picture + ".00"));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                foreach (string name in clean ? new[] { "shot w1 FlameBuster", "sound VacuumExplosion", "effect SmokeEmitter" } : new[] { "shot w1 FlameBuster", "sound VacuumExplosion" })
                {
                    var found = c.Mismatches.Where(m => m.Text.Contains(name) && m.Text.Contains("units apart")).Select(m => m.Text).ToList();
                    T.Check(found.Count == 0 == clean, $"{what}, {name}: clean should be {clean}: {string.Join(" | ", found)}");
                }
                T.Check(c.Excused.Any(e => e.Rule == "OfTwoFiresThatMetLater") == clean, $"{what}: the rule counted");
            }
        }
    }
}

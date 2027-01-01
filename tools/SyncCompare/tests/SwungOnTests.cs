using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // SwungOn.cs, by the numbers of tap-edge-versus 2026-12-31_18-32-39, 105.2 s (there 129.51 s).
    internal static class SwungOnTests
    {
        private const string Swing = "WindSlashBasic";

        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        [Test]
        private static void OneMoreSwingAsItsPlayersGameStoodStill()
        {
            foreach (var (what, stoodMs, slot, second, clean) in new[]
            {
                ("as recorded", 553, "1", 50.110, true), ("its game did not stand still", 0, "1", 50.110, false), ("not for long", 90, "1", 50.110, false),
                ("the host's own wizard", 553, "0", 50.110, false), ("begun long after it", 553, "1", 50.750, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "wst" && e.Key == slot);
                void Swings(List<Ev> side, params double[] at)
                {
                    side.Add(New(48, "wst", slot, "Idle", "-"));
                    foreach (double t in at)
                    {
                        side.Add(New(t, "wst", slot, Swing, Swing));
                        side.Add(New(t + 0.09, "atk", "9" + side.Count, "w" + slot, Swing, "1.00", "2.00"));
                    }
                    side.Add(New(at.Last() + 0.44, "wst", slot, "Idle", "-"));
                }
                Swings(s.Host, 50.011, second, 50.775);
                Swings(s.Guest, 49.998, 50.578);
                if (stoodMs > 0) s.Guest.Add(New(50.564, "feel", "-", "hitchMs", stoodMs + ".00"));
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    var sorted = list.OrderBy(e => e.T).ToList();
                    list.Clear();
                    list.AddRange(sorted);
                }
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind is "atk" or "wst").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                T.Check(c.Excused.Any(e => e.Rule == "SwungOnAsItsPlayersGameStood") == clean, $"{what}: counted, of {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
            }
        }
    }
}

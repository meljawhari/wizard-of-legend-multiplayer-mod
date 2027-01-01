using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // An own shot that struck, thrown just before a slow motion here and in it on the host (OwnShots.cs), and beside it those that stay faults.
    internal static class ShardInSlowTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static void Check(string what, bool clean, Session s, string kind, string text, string rule)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == kind && m.Text.Contains(text)).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: {rule} counted");
        }

        private static void Slow(List<Ev> side, double from, double to)
        {
            side.RemoveAll(e => e.Kind == "slow");
            side.Add(New(from, "slow", "-", "1"));
            side.Add(New(to, "slow", "-", "0"));
        }

        [Test]
        private static void AnOwnShardThrownAsTheTimeSlowedDown()
        {
            // Slot 1's Frost Fan: when the shard left, where from, where it was over.
            foreach (var (what, slow, owner, struck, hostLeft, hostY, endX, endY, burstX, clean) in new[]
            {
                ("as recorded", true, "w1", true, 50.595, 100.00, 107.60, 104.50, 108.10, true), ("no slow motion", false, "w1", true, 50.595, 100.00, 107.60, 104.50, 108.10, false),
                ("a friend's", true, "w2", true, 50.595, 100.00, 107.60, 104.50, 108.10, false), ("it struck nobody", true, "w1", false, 50.595, 100.00, 107.60, 104.50, 108.10, false),
                ("the shard beside it", true, "w1", true, 50.595, 100.30, 107.60, 104.80, 108.10, false), ("another way", true, "w1", true, 50.595, 100.00, 106.20, 106.20, 106.70, false),
                ("the host's was over sooner", true, "w1", true, 50.595, 100.00, 101.70, 101.00, 101.70, false), ("the burst is not at its end", true, "w1", true, 50.595, 100.00, 107.60, 104.50, 110.00, false),
                ("after the slow motion", true, "w1", true, 51.900, 100.00, 107.60, 104.50, 108.10, false),
            })
            {
                var s = PlacesTests.Newer();
                double hostEnd = hostLeft + 0.9, guestEnd = hostEnd - 0.17;
                s.Guest.Add(New(50, "prj", "900", owner, "FrostFanProjectile", "100.00", "100.00", "4-4-4-4", "Effect"));
                s.Guest.Add(New(guestEnd, "went", "p900", "104.63", "102.74"));
                s.Guest.Add(New(guestEnd - 0.01, "cos", "900", "Test", "104.94", "102.92", "1.00", "90", "4-4-4-4", "Actor"));
                if (struck) s.Guest.Add(New(guestEnd - 0.013, "hit", "e7", "1", "0", owner));
                s.Host.Add(New(hostLeft, "prj", "900", owner, "FrostFanProjectile", "100.00", N(hostY), "4-4-4-4", "Effect"));
                s.Host.Add(New(hostEnd, "went", "p900", N(endX), N(endY)));
                s.Host.Add(New(hostEnd - 0.003, "cos", "900", "Test", N(burstX), N(endY), "1.00", "90", "4-4-4-4", "Actor"));
                if (slow) { Slow(s.Host, 50.007, 51.492); Slow(s.Guest, 50.041, 51.526); }
                Check(what, clean, s, "cos", "Test", "OwnShotThatTheHostsMissed");
            }

            static string N(double x) => x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}

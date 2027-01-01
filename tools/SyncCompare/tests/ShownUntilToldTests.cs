using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // What a cast showed that the word of a blow met as it began (ShownUntilTold.cs), and beside it those that stay faults.
    internal static class ShownUntilToldTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // Of these kinds nothing may be left, and the rule must have been counted, if clean; and the other way round.
        private static void Check(string what, bool clean, Session s, string rule, params string[] kinds)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => kinds.Contains(m.Kind)).Select(m => m.Kind + " " + m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: {rule} counted");
        }

        [Test]
        private static void ThunderDropShowsItsFieldBeforeTheWordOfTheBlow()
        {
            foreach (var (what, blow, theirs, shown, hostCasts, cast, effect, x, y, clean) in new[]
            {
                ("as recorded", "Hurt", 50.004, 50.002, false, "UseThunderDrop", "LightningField", -3.09, 42.89, true),
                ("its mark", "Hurt", 50.004, 50.003, false, "UseThunderDrop", "BurnMarkXSmallEmitter", 1.0, 39.22, true),
                ("no blow", "Idle", 50.004, 50.002, false, "UseThunderDrop", "LightningField", -3.09, 42.89, false),
                ("the blow came later", "Hurt", 50.200, 50.002, false, "UseThunderDrop", "LightningField", -3.09, 42.89, false),
                ("shown long after it", "Hurt", 50.004, 50.120, false, "UseThunderDrop", "LightningField", -3.09, 42.89, false),
                ("the host cast it too", "Hurt", 50.004, 50.002, true, "UseThunderDrop", "LightningField", -3.09, 42.89, false),
                ("another cast", "Hurt", 50.004, 50.002, false, "ChaosDash", "ChaosPortal", 1.0, 39.22, false),
                ("further than it leaps", "Hurt", 50.004, 50.002, false, "UseThunderDrop", "LightningField", -12.0, 42.89, false),
                ("a mark elsewhere", "Hurt", 50.004, 50.003, false, "UseThunderDrop", "BurnMarkXSmallEmitter", 4.0, 39.22, false),
            })
            {
                var s = new Session(0) { TripMs = 20 };
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.T >= Session.T0 + 48500 && e.T <= Session.T0 + 52500 && (e.Kind is "wst" or "wiz" && e.Key == "1" || e.Kind is "pic" or "move" && e.Key == "w1"));
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(48.5, "wst", "1", "Idle", "-"));
                    for (double at = 48.55; at < 52.5; at += 0.1) side.Add(New(at, "wiz", "1", "1.00", "39.22", "100", "Idle", "1"));
                    side.Add(New(50.6, "wst", "1", "Idle", "-"));
                }
                if (hostCasts) s.Host.Add(New(49.98, "wst", "1", cast, cast));
                s.Host.Add(New(blow == "Hurt" ? 49.991 : 50.004, "wst", "1", blow, "-"));
                s.Guest.Add(New(50, "wst", "1", cast, cast));
                s.Guest.Add(New(theirs, "wst", "1", blow, "-"));
                s.Guest.Add(New(shown, "cos", "9000", effect, Session.N(x), Session.N(y), "2.00", "90", "4-4-4-4", "Actor"));
                Check(what, clean, s, "OfACastThatTheBlowMetAsItBegan", "cos");
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // A friend's leap that struck before the word of its fall (LeapUntold.cs), and beside it those that stay faults.
    internal static class LeapUntoldTests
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
        private static void AFriendsLeapStrikesJustBeforeTheWordOfItsFall()
        {
            foreach (var (what, strikes, told, hostEnds, guestEnds, hostStrikes, x, clean) in new[]
            {
                ("as recorded", 50.404, 50.424, "Fall", "Fall", false, 0.66, true), ("the host's stood", 50.404, 50.424, "Idle", "Fall", false, 0.66, false), ("the copy never fell", 50.404, 50.424, "Fall", "Idle", false, 0.66, false),
                ("it went on for long after its strike", 50.404, 50.700, "Fall", "Fall", false, 0.66, false), ("it struck elsewhere", 50.404, 50.424, "Fall", "Fall", false, 3.0, false),
                ("it struck long before the host's fell", 50.300, 50.320, "Fall", "Fall", false, 0.66, false),
            })
            {
                var s = new Session(0) { TripMs = 20 };
                foreach (var (side, begins, ends, state) in new[] { (s.Host, 50.0, 50.390, hostEnds), (s.Guest, 50.014, told, guestEnds) })
                {
                    side.Add(New(49, "wst", "2", "Idle", "-"));
                    side.Add(New(begins, "wst", "2", "UseEarthJump", "UseEarthJump"));
                    side.Add(New(ends, "wst", "2", state, "-"));
                    side.Add(New(ends, "wiz", "2", "0.42", "33.38", "100", state, "1", "GroundSlamDown")); // the recorder writes the place as a state begins
                    for (double at = 49.95; at < 52; at += 0.1) side.Add(New(at, "wiz", "2", Session.N(0.42 - 4.4 * Math.Clamp((50.39 - at) / 0.39, 0, 1)), "33.38", "100", at < begins ? "Idle" : at < ends ? "UseEarthJump" : state, "1", "JumpRight"));
                }
                s.Guest.Add(New(strikes, "atk", "9000", "w2", "UseEarthJump", Session.N(x), "33.37"));
                s.Guest.Add(New(strikes, "warn", "9001", "-", "CastingCircle", Session.N(x), "33.37"));
                s.Guest.Add(New(strikes, "cos", "9002", "ExplosionEmitter", Session.N(x), "33.37", "3.00", "90", "4-4-4-4", "Actor"));
                Check(what, clean, s, "LandedBeforeTheWordOfItsFall", "atk", "warn", "cos");
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // Something that an own shot grazed and the host's, a little beside it, passed by (GrazedByOne.cs), and beside it those that stay faults.
    internal static class GrazedByOneTests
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
        private static void AnOwnShotGrazesWhatTheHostsPassesBy()
        {
            foreach (var (what, owner, hostX, ends, broke, clean) in new[]
            {
                ("as recorded", "w1", -7.90, 50.051, false, true), ("a friend's", "w2", -7.90, 50.051, false, false), ("it ended there", "w1", -7.90, 49.99, false, false),
                ("the host's was as near", "w1", -8.22, 50.051, false, false), ("something broke", "w1", -7.90, 50.051, true, false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    string x = Session.N(side == s.Host ? hostX : -8.22);
                    side.Add(New(58, "snd", "9009", "ImpactAir", "0.00", "0.00", "1", "0", "0", "-1.00", "1.00"));
                    side.Add(New(49.8, "prj", "9010", owner, "AirChannelDash", x, "43.00", "4-4-4-4", "Air"));
                    side.Add(New(side == s.Host ? 50.051 : ends, "went", "p9010", x, "46.70"));
                }
                if (broke) s.Guest.Add(New(50, "cos", "9004", "IcicleBreakEffect", "-9.00", "45.40", "1.00", "90", "4-4-4-4", "Actor"));
                s.Guest.Add(New(50, "snd", "9003", "ImpactAir", "-9.00", "45.75", "1", "0", "0", "-1.00", "1.00"));
                Check(what, clean, s, "GrazedByAnOwnShotBesideTheHosts", "snd");
            }
        }
    }
}

// AtTheEdge.cs: a shot that bounced before the recorder looked, and the last moment of a level.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class AtTheEdgeTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static void Check(string what, bool clean, Session s, string rule, string kind)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == kind).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: {rule} counted, of {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
        }

        // playthrough-earth 2026-12-29_20-50-34, 377.2 s
        [Test]
        private static void ABallThatBouncedBeforeTheLook()
        {
            foreach (var (what, name, x, y, age, ended, clean) in new[]
            {
                ("as in the run", "WaterBounce", -0.27, 56.31, 3760, true, true), ("it ended elsewhere", "WaterBounce", 0.0, 31.4, 3760, true, false), ("it ended much sooner", "WaterBounce", -0.27, 56.31, 3400, true, false),
                ("no end on the guest", "WaterBounce", -0.27, 56.31, 3760, false, false), ("a shot that does not bounce", "IceDagger", -0.27, 56.31, 3760, true, false),
            })
            {
                var s = new Session(0);
                s.Host.Add(New(50, "prj", "900", "w0", name, "0.00", "43.86", "4-4-4-3", "Effect"));
                s.Host.Add(New(50.033, "turn", "p900", "90", "1.00", "cut"));
                s.Host.Add(New(53.765, "went", "p900", "0.00", "56.46"));
                s.Guest.Add(New(50.017, "prj", "900", "w0", name, "0.00", "43.91", "4-4-4-3", "Effect"));
                s.Guest.Add(New(50.05, "turn", "p900", "-90", "1.00"));
                if (ended) s.Guest.Add(New(50.017 + age / 1000.0, "went", "p900", Session.N(x), Session.N(y)));
                Check(what, clean, s, "BouncedBeforeTheLook", "prj");
            }
        }

        // soak-coop-3p 2026-12-29_22-02-08, 629.2 and 572.5 s
        [Test]
        private static void TheLastMomentOfALevel()
        {
            foreach (string kind in new[] { "est", "run" })
                foreach (var (what, next, livesHere, livesThere, clean) in new[]
                {
                    ("as in the run", 0.95, 0.03, 0.03, true), ("the guest's world went on", 0.95, 0.7, 0.03, false), ("the host's world went on", 0.95, 0.03, 0.7, false), ("the next level is far off", 2.5, 0.03, 0.03, false),
                    ("no level comes", 0, 0.03, 0.03, false),
                })
                {
                    const double At = 50;
                    var s = new Session(0);
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        side.RemoveAll(e => e.T > Session.T0 + (long)(At * 1000) && e.T < Session.T0 + 64000);
                        double lives = At + (side == s.Host ? livesThere : livesHere);
                        side.Add(New(48, "esp", "900", "Archer", "1.00", "2.00"));
                        side.Add(New(48.1, "est", "900", "Attack"));
                        side.Add(New(48.1, "run", "defeated", "5"));
                        for (double t = 48.1; t <= lives; t += 0.05) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", "Attack"));
                        if (next > 0) side.Add(New(At + next, "scene", "-", "EarthBossLevel"));
                        if (next == 0) for (double t = 55; t < 60; t += 0.05) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", "Attack"));
                    }
                    s.Host.Add(kind == "est" ? New(At, "est", "900", "GoBack") : New(At, "run", "defeated", "6"));
                    Check($"{kind}, {what}", clean, s, "InTheLastMomentOfALevel", kind);
                }
        }
    }
}

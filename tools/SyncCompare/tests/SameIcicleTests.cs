using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // An icicle that two shots reach in one moment (SameIcicle.cs), and beside it those that stay faults.
    internal static class SameIcicleTests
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
        private static void OnlyTheFirstOfTwoShotsIsHeardOnAnIcicle()
        {
            foreach (var (what, hostBreaks, wave, ends, theirs, endX, clean) in new[]
            {
                ("as recorded", 50.0, true, 50.027, "UseFrostFan", 6.29, true), ("the host's icicle stood", 55.0, true, 50.027, "UseFrostFan", 6.29, false), ("nothing else struck there", 50.0, false, 50.027, "UseFrostFan", 6.29, false),
                ("the host's shot flew on", 50.0, true, 51.0, "UseFrostFan", 6.29, false), ("another shot", 50.0, true, 50.027, "UseFireball", 6.29, false),
                ("it ended elsewhere", 50.0, true, 50.027, "UseFrostFan", 4.5, false),
            })
                foreach (bool onGuest in new[] { true, false })
                {
                    var s = new Session(0);
                    var (here, there) = onGuest ? (s.Guest, s.Host) : (s.Host, s.Guest);
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        foreach (string other in new[] { "ImpactIce", "ImpactWater" }) side.Add(New(58, "snd", "9009", other, "0.00", "0.00", "1", "0", "0", "-1.00", "1.00"));
                        double breaks = side == there ? hostBreaks : 50.004, end = side == there ? ends : 50.013;
                        side.Add(New(breaks, "cos", "9001", "IcicleBreakEffect", "9.00", "34.40", "1.00", "90", "4-4-4-4", "Actor"));
                        if (wave) side.Add(New(49.996, "snd", "9002", "ImpactWater", "9.00", "34.75", "1", "0", "0", "-1.00", "1.00"));
                        side.Add(New(49.8, "prj", "9010", "w1", side == there ? theirs : "UseFrostFan", "5.00", "34.00", "4-4-4-4", "Air"));
                        side.Add(New(end, "went", "p9010", Session.N(side == there ? endX : 6.68), "34.94"));
                    }
                    here.Add(New(50, "snd", "9003", "ImpactIce", "8.00", "33.75", "1", "0", "0", "-1.00", "1.00"));
                    Check($"{what}, on the {(onGuest ? "guest" : "host")}", clean, s, "BrokenByAnotherShotOnOneScreen", "snd");
                }
        }
    }
}

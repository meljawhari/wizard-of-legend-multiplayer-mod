using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // A wizard that stood after a cast too many had cut its swing (CutSwingStood.cs), and beside it those that stay faults.
    internal static class CutSwingStoodTests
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
        private static void AWizardStandsForTheRestOfTheSwingThatACastTooManyCut()
        {
            const string Swing = "UseIceChargeSwordBasic";
            foreach (var (what, said, ends, theirs, clean) in new[]
            {
                ("as recorded", true, 50.279, "Frozen", true), ("the mod ended nothing", false, 50.279, "Frozen", false), ("it stood for longer than a stroke", true, 50.700, "Frozen", false),
                ("another end there", true, 50.279, "Dead", false),
            })
            {
                var s = new Session(0) { TripMs = 20 };
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "slow"); // the session has a slow motion of its own at 50.2 s
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(49, "wst", "2", "Idle", "-"));
                s.Host.Add(New(49.9, "wst", "2", Swing, Swing));
                s.Host.Add(New(50.143, "wst", "2", Swing, Swing));
                if (said) s.Host.Add(New(50.146, "xtra", "w2", Swing));
                s.Host.Add(New(50.146, "wst", "2", "Idle", "-"));
                s.Host.Add(New(ends, "wst", "2", "Frozen", "-"));
                s.Guest.Add(New(49.915, "wst", "2", Swing, Swing));
                s.Guest.Add(New(ends + 0.01, "wst", "2", theirs, "-"));
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(52, "wst", "2", "Idle", "-"));
                Check(what, clean, s, "StoodAfterACastTooMany", "wst");
            }
        }

        // versus-match-chaos 2027-01-01_06-52-30, 85.0 s: the third swing of a held button, one too many, began just as the time slowed down at the end of a round
        [Test]
        private static void ItStandsLongerInSlowMotion()
        {
            const string Swing = "ShockTouchBasic";
            foreach (var (what, said, slowTo, ends, theirSwings, theirs, clean) in new[]
            {
                ("as recorded", true, 51.05, 50.935, 2, "Dead", true), ("the time did not slow down", true, 0, 50.935, 2, "Dead", false), ("the slow motion was over long before", true, 50.2, 50.935, 2, "Dead", false),
                ("the mod ended nothing", false, 51.05, 50.935, 2, "Dead", false), ("another end there", true, 51.05, 50.935, 2, "Frozen", false), ("the others made that swing", true, 51.05, 50.935, 3, "Dead", false),
            })
            {
                var s = new Session(0) { TripMs = 20 };
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "slow"); // the session has a slow motion of its own at 50.2 s
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(49, "wst", "2", "Idle", "-"));
                    if (slowTo > 0) { side.Add(New(50.07, "slow", "-", "1")); side.Add(New(slowTo, "slow", "-", "0")); }
                }
                s.Guest.Add(New(49.887, "wst", "2", Swing, Swing));
                s.Guest.Add(New(49.988, "wst", "2", Swing, Swing));
                s.Guest.Add(New(50.090, "wst", "2", Swing, Swing));
                if (said) s.Guest.Add(New(50.092, "xtra", "w2", Swing));
                s.Guest.Add(New(50.092, "wst", "2", "Idle", "-"));
                s.Guest.Add(New(ends, "wst", "2", "Dead", "-"));
                for (int i = 0; i < theirSwings; i++) s.Host.Add(New(49.876 + i * 0.1, "wst", "2", Swing, Swing));
                s.Host.Add(New(ends + 0.003, "wst", "2", theirs, "-"));
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(53, "wst", "2", "Idle", "-"));
                Check(what, clean, s, "StoodAfterACastTooMany", "wst");
            }
        }
    }
}

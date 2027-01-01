// A picture that still ran as the recording ended has no record (StillRunning.cs).
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class StillRunningTests
    {
        private static Ev New(double at, string kind, string key, params string[] fields) => new Ev { T = Session.T0 + (long)Math.Round(at * 1000), Kind = kind, Key = key, F = fields };

        // chest-sync 2026-12-30_20-12-36, 132.7 to 133.6 s. samples: the picture that the looks at the late screen's body name after the last record, until when.
        private static Session Struck(bool guestIsLate, string samples, bool written, string from, double until)
        {
            var s = PlacesTests.Newer();
            foreach (bool late in new[] { false, true })
            {
                var side = late == guestIsLate ? s.Guest : s.Host;
                double lag = late ? 0.086 : 0;
                side.Add(New(49, "esp", "90", "Rogue", "0.00", "38.00"));
                side.Add(New(50.0 + lag, "est", "90", "Attack"));
                side.Add(New(50.0 + lag, "pic", "e90", "RunRight", "0.00", "2.11", "1443", "1457", "1.00", "683"));
                side.Add(New(50.117 + lag, "est", "90", "Attack"));
                side.Add(New(50.117 + lag, "pic", "e90", "Attack", late ? from : "0.40", "0.60", "100", "116", "1.00", "500"));
                if (!late || written) side.Add(New(51.01 + lag, "pic", "e90", "Attack", "0.25", "2.00", "875", "893", "1.00", "500"));
                for (double t = 50.17; t < (late ? until : 51); t += 0.1) side.Add(New(t + lag, "ene", "90", "0.00", "38.00", "140", "Attack", "3", late ? samples : "Attack"));
            }
            s.Host.ByTime();
            s.Guest.ByTime();
            return s;
        }

        [Test]
        private static void ThePictureThatStillRanTakesItsPlace()
        {
            foreach (var (what, samples, written, from, until, clean) in new[]
            {
                ("as in the run", "Attack", false, "0.40", 51.0, true), ("both written down", "Attack", true, "0.40", 51.0, true), ("the body shows another picture", "Hurt", false, "0.40", 51.0, false),
                ("it stood there for good", "Attack", false, "0.40", 53.0, false), ("the first one began elsewhere", "Attack", false, "0.00", 51.0, false), ("the same, both written down", "Attack", true, "0.00", 51.0, false),
            })
                foreach (bool guestIsLate in new[] { true, false })
                {
                    var s = Struck(guestIsLate, samples, written, from, until);
                    var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                    T.Check(c.Mismatches.Any(m => m.Kind == "pic") != clean, $"{what}, {(guestIsLate ? "guest" : "host")} late: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
                }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class PutPortalTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // coop-move-smoke 2027-01-01_12-36-13, 10.1 s: the host's portal at (0, -1), the test moved the wizard to (0, 0.7), and the guest showed both there.
        [Test]
        private static void ThePortalOfAWizardThatTheTestMovedAsItCame()
        {
            foreach (var (what, putAfter, guestsAt, standsAt, wasThere, clean) in new[]
            {
                ("as recorded", 0.016, 0.7, 0.7, false, true),
                ("the test moved nobody", 0.0, 0.7, 0.7, false, false),
                ("it moved it long after", 0.3, 0.7, 0.7, false, false),
                ("the guest's portal is elsewhere", 0.016, 2.7, 0.7, false, false),
                ("the wizard stands elsewhere", 0.016, 0.7, -1.3, false, false),
                ("the guest had that wizard before", 0.016, 0.7, 0.7, true, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    double comes = host ? 45 : 45.054;
                    side.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T >= Session.T0 + 43000 && e.T <= Session.T0 + 46000);
                    side.Add(New(comes, "cos", "901", "SpawnPortal", "0.00", host ? "-1.00" : Session.N(guestsAt), "1.05", "90", "0-4-4-4", "Actor"));
                    if (host && putAfter > 0) side.Add(New(comes + putAfter, "apart", "wizard", "1", "1", "0.00", "-1.00", "0.00", "0.70"));
                    if (!host && wasThere) side.Add(New(44.8, "wiz", "1", "0.00", "0.70", "100", "Idle", "2", "IdleDown"));
                    for (double t = comes + 0.045; t < 46; t += 0.1) side.Add(New(t, "wiz", "1", "0.00", host ? "0.70" : Session.N(standsAt), "100", "Idle", "2", "IdleDown"));
                    side.ByTime();
                }
                // Places are only judged if every effect has all its fields.
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Effect" }).ToArray();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Text.Contains("SpawnPortal")).Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                T.Check(c.Excused.Any(e => e.Rule == "PortalOfOneThatTheTestMovedAsItCame") == clean, $"{what}: counted");
            }
        }
    }
}

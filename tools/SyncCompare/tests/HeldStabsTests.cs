using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class HeldStabsTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // ground-aims 2027-01-01_12-20-01, 311.45 to 311.95 s. The struck wizard flies to the right at 14 units a second from 45.45 s on, and each stab after the first is made where it is.
        [Test]
        private static void StabsThatComeLateAsTheStepHoldsTheirPlaceBack()
        {
            const string Overdue = "places and times of the thrown things: overdue", Aim = "places and times of the thrown things: aim";
            foreach (var (what, step, second, beside, last, clean) in new[]
            {
                ("as recorded", Overdue, 0.193, 0.0, true, true),
                ("no step held it back", "", 0.193, 0.0, true, false),
                ("a step that holds it back for less", Aim, 0.193, 0.0, true, false),
                ("far later than the step makes it", Overdue, 0.3, 0.0, true, false),
                ("not at the wizard", Overdue, 0.193, 2.0, true, false),
                ("one stab is missing", Overdue, 0.193, 0.0, false, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.RemoveAll(e => e.Kind == "wiz" && e.Key == "0" && e.T >= Session.T0 + 44000 && e.T <= Session.T0 + 48000);
                    for (double t = 44; t <= 48; t += 0.1) side.Add(New(t, "wiz", "0", Session.N(At(t)), "50.00", "100", "Hurt", "3", "HurtRight"));
                    if (!host && step != "") side.Add(New(44.92, "apart", "step", "1", "1", step));
                    double[] at = host ? new[] { 45.45, 45.62, 45.79, 45.94 } : second > 0.25 ? new[] { 45.5, 45.62 + second, 45.79 + second, 45.94 + second } : new[] { 45.5, 45.62 + second, 45.83, 45.95 };
                    for (int i = 0; i < (host || last ? 4 : 3); i++)
                        side.Add(New(at[i], "atk", (900 + i).ToString(), "-", "ThunderRogueTeleStrike", i == 0 ? "98.00" : Session.N(At(at[i])), Session.N(i == 0 ? 52 : !host && i == 1 ? 50 + beside : 50)));
                    side.ByTime();
                }
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Text.Contains("ThunderRogueTeleStrike")).Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                T.Check(c.Excused.Any(e => e.Rule == "StabbedLateAsItsPlaceWasHeld") == clean, $"{what}: counted");

                static double At(double t) => 100 + 14 * Math.Clamp(t - 45.45, 0, 0.6);
            }
        }
    }
}

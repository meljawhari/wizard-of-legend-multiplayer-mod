// own-kicks lets the copy of an enemy wind up longer, and says so (LateWindUps.cs).
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class LateWindUpTests
    {
        private static Ev New(double at, string kind, string key, params string[] fields) => new Ev { T = Session.T0 + (long)Math.Round(at * 1000), Kind = kind, Key = key, F = fields };

        private const double Begins = 50, LetsOff = 50.18, Ends = 51.48;

        // 2026-12-29_17-11-39, 29.4 to 30.9 s: the rogue rushes 9.9 units down with 34 a second, stands there and explodes.
        private static double At(double t) => Math.Max(28.1, 38 - 34 * Math.Max(0, t - LetsOff));

        private static Session Rush(string said, double smokeThere, double smokeX = 0, double endThere = Ends - 0.017, bool guestEnds = false)
        {
            var s = PlacesTests.Newer();
            foreach (var (side, lag) in new[] { (s.Host, 0.0), (s.Guest, 0.06) })
            {
                side.Add(New(49 + lag, "esp", "90", "FlameRogue", "0.00", "38.00"));
                side.Add(New(49 + lag, "est", "90", "Chase"));
                side.Add(New(Begins + lag, "est", "90", "FlameRogueFlameRush"));
                side.Add(New(Ends + lag, "est", "90", "Chase"));
                for (double t = 49.05; t < 52; t += 0.1) side.Add(New(t + lag, "ene", "90", "0.00", Session.N(At(t)), "190", t < Begins || t > Ends ? "Chase" : "FlameRogueFlameRush", "1", "Dash"));
            }
            if (said != "") s.Guest.Add(New(Begins + 0.07, "apart", "windup", said, "120"));
            s.Host.Add(New(50.92, "cos", "901", "SmokeEmitter", "0.00", "37.56", "1.50", "90", "0-0-0-1", "Trail"));
            s.Guest.Add(New(51.08, "cos", "901", "SmokeEmitter", Session.N(smokeX), Session.N(smokeThere), "1.50", "90", "0-0-0-1", "Trail"));
            foreach (var side in guestEnds ? new[] { s.Host, s.Guest } : new[] { s.Host })
            {
                side.Add(New(endThere, "atk", "50", "-", "FlameRogueFlameRush", "0.00", "28.10"));
                side.Add(New(endThere, "cos", "902", "FireExplosion", "0.00", "28.10", "0.00", "0", "4-4-4-4", "Effect"));
                side.Add(New(endThere, "snd", "903", "BlazingBlitzEnd", "0.00", "28.10", "1", "0", "0", "-1.00", "1.00"));
            }
            return s;
        }

        [Test]
        private static void WhatFollowsFromTheWordIsLeftOut()
        {
            Look("as recorded", "", Rush("90", 31.54));
            Look("nobody said it", "atk cos snd", Rush("", 31.54));
            Look("said of another enemy", "atk cos snd", Rush("91", 31.54));
        }

        // wind-shield 2026-12-30_20-34-55, 22.2 s: the picture of the shield begins at its half on the host.
        [Test]
        private static void APictureThatTheWindUpHoldsIsSeenFromItsStart()
        {
            foreach (var (what, said, saidAt, from, hostFrom, hostAfter, clean) in new[]
            {
                ("another picture", "90", 0.0, "0.00", "0.50", 0.017, false), ("in another state", "90", 0.0, "0.00", "0.50", 0.017, false),
                ("as recorded", "90", 0.0, "0.00", "0.50", 0.017, true), ("nobody said it", "", 0.0, "0.00", "0.50", 0.017, false), ("said of another enemy", "91", 0.0, "0.00", "0.50", 0.017, false),
                ("said of an earlier attack", "90", -1.0, "0.00", "0.50", 0.017, false), ("not from its start", "90", 0.0, "0.20", "0.70", 0.017, false),
                ("the guest's was put on", "90", 0.0, "0.50", "0.00", 0.017, false), ("the host's came late in the state", "90", 0.0, "0.00", "0.50", 0.1, false),
            })
            {
                var s = PlacesTests.Newer();
                foreach (var (side, lag, begins, after) in new[] { (s.Host, 0.0, hostFrom, hostAfter), (s.Guest, 0.07, from, 0.017) })
                {
                    side.Add(New(49 + lag, "esp", "90", "WindKnight", "0.00", "38.00"));
                    side.Add(New(49 + lag, "est", "90", "Chase"));
                    side.Add(New(Begins + lag, "est", "90", what == "in another state" ? "WindKnightWindLunge" : "WindKnightAirShield"));
                    side.Add(New(Begins + lag + 0.763, "est", "90", "Attack"));
                    double lasts = 0.763 - after, to = double.Parse(begins, System.Globalization.CultureInfo.InvariantCulture) + lasts * 2;
                    side.Add(New(Begins + lag + 0.763, "pic", "e90", what == "another picture" ? "Charge" : "ChargeAlt", begins, Session.N(to), Session.N(lasts * 1000), Session.N(lasts * 1000), "1.00", "500"));
                }
                if (said != "") s.Guest.Add(New(Begins + 0.07 + saidAt, "apart", "windup", said, "200"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                T.Check(c.Mismatches.Any(m => m.Text.Contains("of its length on the guest")) != clean, $"{what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        [Test]
        private static void WhatDoesNotFollowIsTold()
        {
            Look("smoke beside the way", "cos", Rush("90", 31.54, smokeX: 4));
            Look("smoke further on than the body goes in that time", "cos", Rush("90", 28.1));
            Look("an explosion in the middle of the attack, which the copy had time for", "atk cos snd", Rush("90", 31.54, endThere: Ends - 0.5));
            Look("the copy came to its end too", "", Rush("90", 31.54, guestEnds: true));
        }

        private static void Look(string what, string found, Session s)
        {
            foreach (var list in new[] { s.Host, s.Guest })
            {
                var sorted = list.OrderBy(e => e.T).ToList();
                list.Clear();
                list.AddRange(sorted);
            }
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            string told = string.Join(" ", c.Mismatches.Select(m => m.Kind).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToArray());
            T.Check(told == found, $"{what}: told [{told}], expected [{found}]: " + string.Join(" | ", c.Mismatches.Select(m => m.Text).ToArray()));
        }
    }
}

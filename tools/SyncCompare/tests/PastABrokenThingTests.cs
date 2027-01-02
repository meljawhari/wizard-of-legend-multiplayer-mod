using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // A weapon that bursts at a thing as another one breaks it, and on the other screen flies on through the gap (PastABrokenThing.cs); beside it what stays a fault.
    internal static class PastABrokenThingTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private sealed class Case
        {
            public string What = "";
            public bool Clean;
            public double LaterBreaks;     // seconds later on the screen where the weapon flew past
            public double EarlierBreaks;   // seconds earlier on the screen where it burst
            public double ThingX;          // on the screen where it flew past
            public double EndX = -0.29, EndY = 13.34, EndsAt = 55.472, StartX = -0.29;
            public bool NothingBroke;
        }

        // The times and places of step-ways 2027-01-02_08-28-01.
        private static Session With(Case c, bool hostFlewPast)
        {
            var s = new Session(0);
            var (at, past) = hostFlewPast ? (s.Guest, s.Host) : (s.Host, s.Guest);
            Ev Atk(double t, string id, string name, double x, double y) => New(t, "atk", id, "w1", name, Session.N(x), Session.N(y));
            at.Add(Atk(55.167, "9001", "UseChaosWeapons", -0.29, -0.66));
            past.Add(Atk(55.122, "9001", "UseChaosWeapons", c.StartX, -0.66));
            at.Add(Atk(55.461, "9002", "UseChaosWeapons", -0.29, 10.94));
            past.Add(Atk(c.EndsAt, "9002", "UseChaosWeapons", c.EndX, c.EndY));
            at.Add(New(55.460 - c.EarlierBreaks, "cos", "9003", "GlassBreakEffect", "0.00", "11.78", "0.92", "90", "4-2-2-3", "WallDoodad"));
            if (!c.NothingBroke) past.Add(New(55.408 + c.LaterBreaks, "cos", "9003", "GlassBreakEffect", Session.N(c.ThingX), "11.78", "0.92", "90", "4-2-2-3", "WallDoodad"));
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            return s;
        }

        [Test]
        private static void OneScreensWeaponFliesOnThroughTheGap()
        {
            foreach (var c in new[]
            {
                new Case { What = "as recorded", Clean = true },
                new Case { What = "nothing broke where it flew past", NothingBroke = true },
                new Case { What = "another thing broke there", ThingX = 0.6 },
                new Case { What = "it broke there only after the weapon was past", LaterBreaks = 0.07 },
                new Case { What = "it had broken long before on the screen where it burst", EarlierBreaks = 0.06 },
                new Case { What = "it set off elsewhere", StartX = -0.9, EndX = -0.9 },
                new Case { What = "it flew another way", EndX = 1.8 },
                new Case { What = "it burst far too late for that place", EndsAt = 55.560 },
            })
                foreach (bool hostFlewPast in new[] { false, true })
                {
                    var s = With(c, hostFlewPast);
                    var compared = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                    var found = compared.Mismatches.Where(m => m.Kind == "atk").Select(m => m.Text).ToList();
                    string what = $"{c.What}, past it on the {(hostFlewPast ? "host" : "guest")}";
                    T.Check(found.Count == 0 == c.Clean, $"{what}: clean should be {c.Clean}: {string.Join(" | ", found)}");
                    T.Check(compared.Excused.Any(e => e.Rule == "FlewPastWhatHadJustBroken") == c.Clean, $"{what}: counted only if let pass");
                }
        }
    }
}

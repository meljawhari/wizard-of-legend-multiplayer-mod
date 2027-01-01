// A thrown weapon met the wall in the last picture of its flight on one screen only: step-ways 2026-12-30_19-09-28, 130.7 s.
using System;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class WallSparkTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static Session Throw(bool onHost = false, double flies = 0.35, double x = 45.6, string skill = "UseChaosWeapons", bool cast = true, bool hit = false, bool nobody = true)
        {
            const double At = 90;
            var s = new Session();
            var (here, there) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
            here.Add(New(At, "atk", "911", "w0", "UseChaosWeapons", "50.00", "40.00"));
            here.Add(New(At + 0.347, "cos", "91", "HitSparkEmitter", "46.00", "50.00", "4.00", "90", "4-4-4-4", "Effect"));
            here.Add(New(At + 0.35, "went", "a911", "45.90", "49.80"));
            if (cast) there.Add(New(At, "atk", "911", "w0", skill, "50.00", "40.00"));
            there.Add(New(At + flies, "went", "a911", x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture), "49.60"));
            if (hit) here.Add(New(At + 0.347, "hit", "e777", "5", "0", "w0"));
            if (!nobody) foreach (double t in new[] { 0.3, 0.4 }) here.Add(New(At + t, "ene", "777", "46.20", "50.10", "50", "Idle", "1", "IdleDown"));
            return s;
        }

        private static void Check(string what, bool clean, Session s)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == "cos").Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
        }

        [Test]
        private static void TheSparkAtTheWallAsTheFlightWasOver()
        {
            Check("on the guest", true, Throw());
            Check("on the host", true, Throw(onHost: true));
            Check("it flew on there", false, Throw(flies: 0.6));
            Check("it was over long before", false, Throw(flies: 0.2));
            Check("it ended far away", false, Throw(x: 43));
            Check("another arcana", false, Throw(skill: "UseEarthDrill"));
            Check("never thrown there", false, Throw(cast: false));
            Check("it hit somebody", false, Throw(hit: true));
            Check("somebody stood there", false, Throw(nobody: false));
        }
    }
}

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

        // step-ways-3p at 120 pictures a second, 2027-01-02_06-02-57, 39.3 s (the lance stood in the wall on the host) and 44.4 s (on the guest).
        private static Session Lance(bool onHost = true, double stays = 0.345, double fliesThere = 0.537, double sparkX = 0.32, bool spark = true, bool hit = false, string name = "IceLance")
        {
            const double At = 90, Flies = 0.544;
            var s = new Session();
            var (here, there) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
            foreach (var (game, flies) in new[] { (here, Flies), (there, fliesThere) })
            {
                game.Add(New(At, "atk", "21", "w1", "ThrowIceLance", "-0.69", "0.67"));
                game.Add(New(At, "prj", "21", "w1", name, "-0.25", "0.90", "4-4-4-4", "Effect"));
                game.Add(New(At + flies, "went", "a21", "0.27", "-15.55"));
            }
            if (spark) here.Add(New(At + Flies - 0.001, "cos", "116", "HitSparkEmitter", sparkX.ToString("F2", System.Globalization.CultureInfo.InvariantCulture), "-16.20", "4.00", "90", "4-4-4-4", "Effect"));
            if (hit) here.Add(New(At + Flies, "hit", "e777", "5", "0", "w1"));
            here.Add(New(At + Flies + stays, "went", "p21", "0.28", "-15.70"));
            there.Add(New(At + fliesThere, "went", "p21", "0.20", "-14.65"));
            return s;
        }

        private static void Lasted(string what, bool clean, Session s)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == "prj" && m.Text.Contains("was there for")).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
        }

        [Test]
        private static void ALanceInTheWallAsItsFlightWasOver()
        {
            Lasted("on the host", true, Lance());
            Lasted("on the guest", true, Lance(onHost: false));
            Lasted("it stayed longer than a wall holds it", false, Lance(stays: 0.6));
            Lasted("it was over long before there", false, Lance(fliesThere: 0.2));
            Lasted("over sooner there, and both times together are as long", false, Lance(stays: 0.305, fliesThere: 0.49));
            Lasted("no spark of a wall", false, Lance(spark: false));
            Lasted("the spark was elsewhere", false, Lance(sparkX: 4));
            Lasted("it hit somebody", false, Lance(hit: true));
            Lasted("another shot", false, Lance(name: "ChaosSword"));
        }
    }
}

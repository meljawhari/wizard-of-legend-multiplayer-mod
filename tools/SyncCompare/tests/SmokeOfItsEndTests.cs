using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // The smoke of a flame or an arc of fire that ended elsewhere on one screen (SmokeOfItsEnd.cs), and beside each those that stay faults.
    internal static class SmokeOfItsEndTests
    {
        private static Ev New(double sec, string kind, string key, params string[] f) => new Ev { T = Session.T0 + (long)System.Math.Round(sec * 1000), Kind = kind, Key = key, F = f };

        private static void Puff(List<Ev> side, double at, int number, double x, double y, string size) =>
            side.Add(New(at, "cos", number.ToString(), "SmokeEmitter", Session.N(x), Session.N(y), size, "90", "0-0-0-1", "Trail"));

        private static void Judge(Session s, string what, bool clean)
        {
            foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
            foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
            var found = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load(), null).Mismatches
                .Where(m => m.Kind == "cos" && m.Text.Contains("SmokeEmitter")).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
        }

        // clear-view-versus-4p 2027-01-02_04-35-51, 68.7 s: thrown on its player's own screen 24 ms before the word of the blow, in the hand on the host.
        [Test]
        private static void AFlameThrownHereJustBeforeTheBlowThatFoundItInTheHandThere()
        {
            foreach (var (what, wizard, shot, guestBlow, turned, turnedMs, hostX, hostY, guestX, guestY, leftOut, clean) in new[]
            {
                ("as recorded", "w1", "VacuumFlame", "308", "-103", 24, -4.95, 3.09, -5.26, 1.37, -1, true),
                ("a friend's", "w0", "VacuumFlame", "308", "-103", 24, -4.95, 3.09, -5.26, 1.37, -1, false),
                ("another shot", "w1", "Test", "308", "-103", 24, -4.95, 3.09, -5.26, 1.37, -1, false),
                ("another blow", "w1", "VacuumFlame", "311", "-103", 24, -4.95, 3.09, -5.26, 1.37, -1, false),
                ("no blow here", "w1", "VacuumFlame", "", "-103", 24, -4.95, 3.09, -5.26, 1.37, -1, false),
                ("never thrown here", "w1", "VacuumFlame", "308", "-", 24, -4.95, 3.09, -5.26, 1.37, -1, false),
                ("thrown long before the word", "w1", "VacuumFlame", "308", "-103", 400, -4.95, 3.09, -5.26, 1.37, -1, false),
                ("not on the way of the throw", "w1", "VacuumFlame", "308", "80", 24, -4.95, 3.09, -5.26, 1.37, -1, false),
                ("further than it can have flown", "w1", "VacuumFlame", "308", "-103", 24, -4.95, 3.09, -6.07, -1.13, -1, false),
                ("thrown on the host too", "w1", "VacuumFlame", "308", "-103", 24, -4.55, 5.09, -5.26, 1.37, -1, false),
                ("one puff is missing here", "w1", "VacuumFlame", "308", "-103", 24, -4.95, 3.09, -5.26, 1.37, 2, false),
            })
            {
                var s = new Session();
                foreach (var (side, made, x, y, end, atX, atY, blow) in new[] { (s.Host, 50.002, -4.95, 3.09, 50.164, hostX, hostY, "308"), (s.Guest, 49.971, -5.07, 3.15, 50.177, guestX, guestY, guestBlow) })
                {
                    side.Add(New(made, "prj", "77710", wizard, shot, Session.N(x), Session.N(y), "4-4-4-4", "Effect"));
                    if (blow != "") side.Add(New(end, "blow", "1", blow, "stuns"));
                    int n = 0;
                    foreach (var (dx, dy) in new[] { (-1, 1.2), (1, 1.2), (1, -1.2), (-1, -1.2), (0, 0.0) })
                    {
                        if (side != s.Guest || n != leftOut) Puff(side, end, 77720 + n, atX + dx, atY + dy, "2.00");
                        n++;
                    }
                }
                s.Host.Add(New(50.035, "turn", "p77710", "-", "1.00", "unsent"));
                s.Guest.Add(New(50.177 - turnedMs / 1000.0, "turn", "p77710", turned, "1.00"));
                Judge(s, what, clean);
            }
        }

        // clear-view-cost 2027-01-01_20-53-12, 35.5 s: the host's arc was made a hand nearer to the wall. At 32.2 s one made just there had ended at once on all four screens.
        [Test]
        private static void AnArcMadeAtAWallEndsAtOnceOnOneScreenOnly()
        {
            foreach (var (what, shot, guestX, guestY, wallX, wallHere, wallThere, hostLives, turnedRound, clean) in new[]
            {
                ("as recorded", "FireArc", 11.68, 43.57, 11.86, true, true, false, false, true), ("the other way round", "FireArc", 11.68, 43.57, 11.86, true, true, false, true, true),
                ("another shot", "Test", 11.68, 43.57, 11.86, true, true, false, false, false), ("made elsewhere on the guest", "FireArc", 11.28, 43.57, 11.86, true, true, false, false, false),
                ("no other arc ended there", "FireArc", 11.68, 43.57, 9.0, true, true, false, false, false), ("the other one flew on here", "FireArc", 11.68, 43.57, 11.86, false, true, false, false, false),
                ("the other one flew on there", "FireArc", 11.68, 43.57, 11.86, true, false, false, false, false), ("it flew for a while there", "FireArc", 11.68, 43.57, 11.86, true, true, true, false, false),
            })
            {
                var s = new Session();
                var (near, far) = turnedRound ? (s.Guest, s.Host) : (s.Host, s.Guest);
                foreach (var (side, atOnce) in new[] { (near, wallThere), (far, wallHere) })
                {
                    side.Add(New(46.670, "prj", "77701", "w1", "FireArc", Session.N(wallX), "43.88", "4-4-4-4", "Effect"));
                    side.Add(New(atOnce ? 46.689 : 46.9, "went", "p77701", Session.N(wallX), "43.88"));
                }
                near.Add(New(50.043, "prj", "77764", "w1", shot, "11.76", "43.37", "4-4-4-4", "Effect"));
                near.Add(New(hostLives ? 50.143 : 50.062, "went", "p77764", "11.76", "43.37"));
                Puff(near, hostLives ? 50.140 : 50.059, 77737, 11.22, 43.81, "1.00");
                far.Add(New(50.007, "prj", "77766", "w1", shot, Session.N(guestX), Session.N(guestY), "4-4-4-4", "Effect"));
                far.Add(New(50.149, "went", "p77766", "10.31", "45.49"));
                Puff(far, 50.147, 77717, 10.12, 46.37, "1.00");
                Judge(s, what, clean);
            }
        }
    }
}

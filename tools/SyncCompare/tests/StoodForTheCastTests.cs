using System;
using System.Linq;

namespace SyncCompare.Tests
{
    // Two buttons around the end of the own stun, as recorded in stun-edge-versus 2026-12-30_13-33-51 at 57.3 s (StoodForTheCast.cs).
    internal static class StoodForTheCastTests
    {
        private static Ev State(double ms, string name) => new() { T = Session.T0 + 50000 + (long)ms, Kind = "wst", Key = "1", F = new[] { name, name is "Dash" or "ShootFireball" ? name : "-" } };

        private static readonly (double, string)[] Own = { (9, "Hurt"), (389, "Idle"), (472, "Dash"), (621, "PlayerSlide"), (869, "ShootFireball"), (1300, "Idle") };
        private static readonly (double, string)[] Hosts = { (0, "Hurt"), (293, "Idle"), (359, "Dash"), (508, "PlayerSlide"), (757, "Idle"), (889, "ShootFireball"), (1320, "Idle") };

        private static (double, string)[] With((double, string)[] of, int at, double ms, string? name = null) => of.Select((s, i) => i == at ? (ms, name ?? s.Item2) : s).ToArray();

        [Test]
        private static void TheHostsStandsUntilItsPlayersCastIsThere()
        {
            foreach (var (what, host, guest, clean) in new[]
            {
                ("as in the run", Hosts, Own, true),
                ("it stood on after the cast had come", With(With(Hosts, 5, 1050), 6, 1480), Own, false),
                ("the host's was not ahead", new (double, string)[] { (0, "Hurt"), (380, "Idle"), (474, "Dash"), (623, "PlayerSlide"), (757, "Idle"), (889, "ShootFireball"), (1320, "Idle") }, Own, false),
                ("another step before it", With(Hosts, 3, 508, "Run"), Own, false),
                ("no blow before it", With(Hosts, 0, 0, "Frozen"), With(Own, 0, 9, "Frozen"), false),
                ("the own slide a picture longer (16-26-56, 28.6 s)", new (double, string)[] { (0, "Hurt"), (296, "Idle"), (362, "Dash"), (512, "PlayerSlide"), (760, "Idle"), (893, "ShootFireball"), (1324, "Idle") },
                    new (double, string)[] { (8, "Hurt"), (387, "Idle"), (470, "Dash"), (603, "PlayerSlide"), (868, "ShootFireball"), (1298, "Idle") }, true),
                ("the own slide much longer: it stood for that", new (double, string)[] { (0, "Hurt"), (296, "Idle"), (362, "Dash"), (512, "PlayerSlide"), (760, "Idle"), (933, "ShootFireball"), (1364, "Idle") },
                    new (double, string)[] { (8, "Hurt"), (387, "Idle"), (470, "Dash"), (603, "PlayerSlide"), (908, "ShootFireball"), (1338, "Idle") }, false),
                ("clocks 29 ms apart and the news three frames on its way (21-04-14, 40.7 s)", new (double, string)[] { (0, "Hurt"), (296, "Idle"), (379, "Dash"), (529, "PlayerSlide"), (776, "Idle"), (909, "ShootFireball"), (1340, "Idle") },
                    new (double, string)[] { (-29, "Hurt"), (351, "Idle"), (433, "Dash"), (565, "PlayerSlide"), (831, "ShootFireball"), (1261, "Idle") }, true),
                ("the guest's clock 35 ms behind", Hosts, Own.Select(o => (o.Item1 - 35, o.Item2)).ToArray(), true),
                ("the same, and it stood on after the cast had come", With(With(Hosts, 5, 960), 6, 1390), Own.Select(o => (o.Item1 - 35, o.Item2)).ToArray(), false),
                ("another cast", With(Hosts, 5, 889, "UseTeleStrike"), Own, false),
            })
            {
                var s = new Session(0) { TripMs = 10 };
                foreach (var (screen, states) in new[] { (s.Host, host), (s.Guest, guest) })
                {
                    screen.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > Session.T0 + 46800 && e.T < Session.T0 + 54200); // what the session's own wizard does then
                    screen.AddRange(states.Select(one => State(one.Item1, one.Item2)));
                    screen.Add(New(50.7, "feel", "-", "frameMs", "16.70")); // as in the run: 60 pictures a second
                    var sorted = screen.OrderBy(e => e.T).ToList();
                    screen.Clear();
                    screen.AddRange(sorted);
                }
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                T.Check(c.Excused.Any(e => e.Rule == "StoodUntilItsPlayersCastCame") == clean, what + ": counted, of " + string.Join(" ", c.Excused.Select(e => e.Rule + " " + e.Times)));
                T.Check(c.Mismatches.Any(m => m.Kind == "wst") != clean, $"{what}: clean should be {clean}: {string.Join(" | ", c.Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text))}");
            }
        }

        // stun-edge 2026-12-30_16-25-16, 46.8 s: the own ball began 0.48 units further on and struck before its trail was due.
        [Test]
        private static void ABallThatBeganFurtherOnHadNoTrail()
        {
            const string Held = "the host's word on a press is heard late";
            foreach (var (what, words, x, struck, whom, clean) in new[]
            {
                ("as in the run", Held, 2.03, 82, "e16386", true), ("no step held anything back", "a blow is told late", 2.03, 82, "e16386", false),
                ("both began at one place", Held, 1.56, 82, "e16386", false), ("it flew on past the time of the trail", Held, 2.03, 130, "e16386", false),
                ("it struck another one", Held, 2.03, 82, "e16385", false), ("it struck nobody", Held, 2.03, 82, "", false), ("much further on", Held, 3.03, 82, "e16386", false),
            })
            {
                var s = new Session(0) { TripMs = 10 };
                s.Guest.Add(New(49.1, "apart", "step", "1", "1", words));
                s.Guest.Add(New(50, "feel", "-", "frameMs", "16.70"));
                s.Host.Add(New(50, "prj", "902", "w1", "Fireball", "1.55", "1.78", "4-4-4-4", "Effect"));
                s.Host.Add(New(50.066, "cos", "903", "SmokeEmitter", "1.55", "1.78", "1.00", "90", "0-0-0-1", "Trail"));
                s.Host.Add(New(50.132, "hit", "e16386", "50", "0", "w1"));
                s.Guest.Add(New(49.965, "prj", "902", "w1", "Fireball", Session.N(x), "1.78", "4-4-4-4", "Effect"));
                if (whom != "") s.Guest.Add(New(49.965 + struck / 1000.0, "hit", whom, "50", "0", "w1"));
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    var sorted = side.OrderBy(e => e.T).ToList();
                    side.Clear();
                    side.AddRange(sorted);
                }
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                T.Check(c.Excused.Any(e => e.Rule == "TrailOfABallThatBeganBehind") == clean, what + ": counted, of " + string.Join(" ", c.Excused.Select(e => e.Rule + " " + e.Times)));
                T.Check(c.Mismatches.Any(m => m.Text.Contains("SmokeEmitter")) != clean, $"{what}: clean should be {clean}");
            }
        }

        private static Ev New(double sec, string kind, string key, params string[] fields) => new() { T = Session.T0 + (long)Math.Round(sec * 1000), Kind = kind, Key = key, F = fields };
    }
}

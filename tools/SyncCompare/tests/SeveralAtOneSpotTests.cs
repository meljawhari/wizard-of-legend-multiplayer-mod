using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // SeveralAtOneSpot.cs: refused-sweep-air 2027-01-01_15-17-17, 121.7 s. Three arrows touched a wall in one frame, in another order on each screen, and the recorder wrote one spark.
    internal static class SeveralAtOneSpotTests
    {
        private const string Puff = "WindWallHitEffect";
        private static readonly (string X, string Y, string Way)[] Arrows = { ("0.30", "48.79", "20"), ("-0.03", "49.00", "95"), ("-0.10", "48.98", "108") };

        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + (long)ms, Kind = kind, Key = key, F = f };

        private static bool Told(Session s, bool hostKeeps = false, bool guestKeeps = false, string what = "the turn")
        {
            static string With(string text, bool keeps) => keeps ? text.Replace("\t2026-12-27T", "\talso\t2026-12-27T") : text;
            return new Comparer(Recording.Parse(With(s.HostText(), hostKeeps), "host"), Recording.Parse(With(s.GuestText(), guestKeeps), "guest"), Rules.Load(), null)
                .Mismatches.Any(m => m.Text.Contains("had " + what));
        }

        private static void Spark(List<Ev> screen, (string X, string Y, string Way) at, string name = Puff, string colour = "4-4-4-2") =>
            screen.Add(New(7, "cos", "900", name, at.X, at.Y, "3.00", at.Way, colour, "Effect"));

        private static void Also(List<Ev> screen, (string X, string Y, string Way) at, double ms = 7, string name = Puff, string colour = "4-4-4-2") =>
            screen.Add(New(ms, "also", "-", name, at.X, at.Y, "3.00", at.Way, colour, "Effect"));

        // A recording that does not say what was left out: the arrows themselves do.
        [Test]
        private static void OfThreeArrowsAtOneWallEachScreenWroteAnotherSpark()
        {
            foreach (var (what, change, told) in new (string, Action<Session>, bool)[]
            {
                ("as recorded", _ => { }, false),
                ("no other arrow ended there on the guest", s => s.Guest.RemoveAll(e => e.Kind == "feel" && e.F[0] == "arrowEnd" && e.F[2].Contains("at=0.30")), true),
                ("no other arrow ended there on the host", s => s.Host.RemoveAll(e => e.Kind == "feel" && e.F[0] == "arrowEnd" && e.F[2].Contains("at=-0.03")), true),
                ("the other arrow flew another way on the guest", s => s.Guest.Find(e => e.Kind == "turn" && e.Key == "p9000")!.F[0] = "60", true),
                ("it ended without a wall", s => s.Guest.ForEach(e => { if (e.Kind == "feel" && e.F[0] == "arrowEnd") e.F[2] = e.F[2].Replace("wall=True", "wall=False"); }), true),
                ("it ended a unit away", s => s.Guest.ForEach(e => { if (e.Kind == "feel" && e.F[0] == "arrowEnd") e.F[2] = e.F[2].Replace("at=0.30", "at=1.30"); }), true),
                ("it ended in another frame", s => { foreach (var e in s.Guest.Where(e => e.Kind == "feel" && e.F[0] == "arrowEnd" && e.F[2].Contains("at=0.30"))) e.T += 60; }, true),
                ("another colour", s => s.Guest.Find(e => e.Kind == "cos" && e.Key == "900")!.F[5] = "4-0-0-4", false),
            })
            {
                var s = PlacesTests.Newer();
                foreach (var (screen, first) in new[] { (s.Host, 0), (s.Guest, 1) })
                {
                    for (int i = 0; i < Arrows.Length; i++)
                    {
                        screen.Add(New(0, "prj", $"900{i}", "w1", "Arrow", "0.00", "48.68", "4-4-4-2", "Effect"));
                        screen.Add(New(7, "feel", "-", "arrowEnd", "0.24", $"wall=True touched=True at={Arrows[i].X},{Arrows[i].Y} of=Player1"));
                        screen.Add(New(16, "turn", $"p900{i}", Arrows[i].Way, "1.00", "cut"));
                    }
                    Spark(screen, Arrows[first]);
                }
                change(s);
                T.Check(Told(s) == told, what);
                if (what == "another colour") T.Check(Told(s, what: "the colour"), what + " is told");
            }
        }

        // A recording that says what was left out.
        [Test]
        private static void TheLookOfOneThatWasLeftOutIsKnown()
        {
            var moved = ("1.00", "48.79", "20");
            foreach (var (what, host, guest, told) in new (string, Action<List<Ev>>, Action<List<Ev>>, bool)[]
            {
                ("both had both", h => Also(h, Arrows[1]), g => Also(g, Arrows[0]), false), ("a little later", h => Also(h, Arrows[1], 45), g => Also(g, Arrows[0], 30), false),
                ("none was left out", _ => { }, _ => { }, true), ("the host had one only", _ => { }, g => Also(g, Arrows[0]), true), ("the guest had one only", h => Also(h, Arrows[1]), _ => { }, true),
                ("the guest's other one is turned elsewhere", h => Also(h, Arrows[1]), g => Also(g, ("0.30", "48.79", "60")), true),
                ("it lies elsewhere", h => Also(h, Arrows[1]), g => Also(g, moved), true), ("another effect", h => Also(h, Arrows[1]), g => Also(g, Arrows[0], name: "WindBurstEffect"), true),
                ("it has another colour", h => Also(h, Arrows[1]), g => Also(g, Arrows[0], colour: "4-0-0-4"), true), ("much later", h => Also(h, Arrows[1]), g => Also(g, Arrows[0], 200), true),
                ("more than were looked at", h => h.Add(New(7, "also", "-", Puff, "0.10", "48.80")), g => g.Add(New(7, "also", "-", Puff, "0.10", "48.80")), false),
            })
            {
                var s = PlacesTests.Newer();
                Spark(s.Host, Arrows[0]);
                Spark(s.Guest, Arrows[1]);
                host(s.Host);
                guest(s.Guest);
                T.Check(Told(s, true, true) == told, what);
            }
        }

        // moments-random 2026-12-31_14-49-19, 340.4 s: red on a wizard, white on an enemy. Where the recorders say what they left out, two flashes alone are no reason any more.
        [Test]
        private static void TwoBodiesAtOneSpot()
        {
            foreach (var (what, keeps, also, told) in new[] { ("an old recording", false, false, false), ("both sparks are known", true, true, false), ("only one was there", true, false, true) })
            {
                var s = PlacesTests.Newer();
                foreach (var (screen, body, colour, other) in new[] { (s.Host, "w1", "4-0-0-4", "4-4-4-4"), (s.Guest, "e7", "4-4-4-4", "4-0-0-4") })
                {
                    Spark(screen, Arrows[0], "HitSparkEmitter", colour);
                    screen.Add(New(8, "cos", "901", "Flash." + body, "0.30", "48.00", "1.00", "90", "4-4-4-4", "Floor"));
                    if (also) Also(screen, Arrows[0], name: "HitSparkEmitter", colour: other);
                }
                T.Check(Told(s, keeps, keeps, "the colour") == told, what);
            }
        }
    }
}

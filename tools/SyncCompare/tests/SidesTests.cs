using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // To which side the pictures look (Sides.cs).
    internal static class SidesTests
    {
        // From when (ms after 50 s), for how long, and to which side: U, R, D, L; "?" = to the right or left, and an older recording does not say which.
        private readonly struct Up
        {
            internal readonly int From, Ms;
            internal readonly char Side;
            internal Up(int from, int ms, char side) => (From, Ms, Side) = (from, ms, side);
        }

        private const string Foe = "e900", Friend = "w0", Own = "w1", Helper = "h610";

        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + (long)ms, Kind = kind, Key = key, F = f };

        private static Session With(string who, string clip, Up[] host, Up[] guest)
        {
            var s = new Session(0);
            foreach (var (screen, shown) in new[] { (s.Host, host), (s.Guest, guest) })
            {
                screen.RemoveAll(e => e.Kind == "pic" && e.Key == who && Math.Abs(e.T - Session.T0 - 51000) < 3000);
                if (who == Foe) screen.Add(New(-500, "esp", "900", "Knight", "1.00", "2.00"));
                foreach (var p in shown)
                {
                    string name = clip + (p.Side == 'U' ? "Up" : p.Side == 'D' ? "Down" : "Right");
                    var f = new List<string> { name, "0.00", "0.95", p.Ms.ToString(), p.Ms.ToString() };
                    if (p.Side != '?') f.Add(p.Side == 'L' ? "1.00" : p.Side == 'l' ? "0.49" : p.Side == 'm' ? "0.67" : p.Side == 'k' ? "0.15" : "0.00"); // l: to the right first, then to the left
                    screen.Add(New(p.From + p.Ms, "pic", who, f.ToArray()));
                }
                if (who == Foe) screen.Add(New(3000, "edie", "900"));
                var sorted = screen.OrderBy(e => e.T).ToList();
                screen.Clear();
                screen.AddRange(sorted);
            }
            return s;
        }

        private static List<string> Said(Session s) =>
            new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load())
                .Mismatches.Where(m => m.Text.Contains("to another side")).Select(m => m.Text).ToList();

        private static void Check(string what, string who, string clip, Up[] host, Up[] guest, string? says)
        {
            var said = Said(With(who, clip, host, guest));
            T.Check(says == null ? said.Count == 0 : said.Count == 1 && said[0].Contains(says), $"{what}: {string.Join(" | ", said)}");
        }

        private static Up[] Shows(params (int From, int Ms, char Side)[] all) => all.Select(p => new Up(p.From, p.Ms, p.Side)).ToArray();

        // spells-earth 2026-12-28_05-02-54, 52.0 s: a knight.
        [Test]
        private static void AWholePictureToAnotherSideIsAlwaysReported()
        {
            foreach (string who in new[] { Foe, Friend, Own, Helper })
            {
                Check(who + ", the same", who, "Attack", Shows((0, 600, 'R')), Shows((30, 600, 'R')), null);
                Check(who + ", another", who, "Attack", Shows((0, 600, 'R')), Shows((30, 600, 'D')), "for 600 ms: down, on the host right");
                Check(who + ", a short one", who, "Attack", Shows((0, 66, 'D')), Shows((30, 50, 'U')), "for 50 ms: up, on the host down");
                Check(who + ", mirrored", who, "Attack", Shows((0, 600, 'R')), Shows((30, 600, 'L')), "left, on the host right");
                Check(who + ", mirrored on both", who, "Attack", Shows((0, 600, 'L')), Shows((30, 600, 'L')), null);
            }
            Check("a single frame", Foe, "Attack", Shows((0, 16, 'R')), Shows((30, 16, 'D')), null);
        }

        // soak-versus-4p 2026-12-30_15-26-47, 1063.7 s: in Chaos Drop the wizard is out of sight until it comes down, and the host's turned to where it aims meanwhile.
        [Test]
        private static void ToWhichSideAWizardLooksThatNobodySees()
        {
            foreach (var (what, cast, hostHides, guestHides, back, clean) in new[]
            {
                ("as recorded", "UseChaosDrop", 150, 140, 940, true), ("seen on the host", "UseChaosDrop", -1, 140, 940, false), ("seen on the guest", "UseChaosDrop", 150, -1, 940, false),
                ("hidden long after the cast", "UseChaosDrop", 600, 600, 940, false), ("back while it still looks there", "UseChaosDrop", 150, 140, 500, false), ("back a frame sooner than it turns", "UseChaosDrop", 150, 140, 830, true), ("back a while sooner", "UseChaosDrop", 150, 140, 780, false),
                ("another cast", "UseEarthDrop", 150, 140, 940, false),
            })
            {
                var s = With(Own, "Idle", Shows((0, 50, 'D'), (50, 813, 'U')), Shows((0, 848, 'D')));
                foreach (var (screen, hides) in new[] { (s.Host, hostHides), (s.Guest, guestHides) })
                {
                    screen.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && Math.Abs(e.T - Session.T0 - 51000) < 3000);
                    screen.Add(New(-3, "wst", "1", cast, cast));
                    screen.Add(New(1090, "wst", "1", "Run", "-"));
                    if (hides >= 0) screen.Add(New(hides, "sign", Own, "Hidden", "1.00"));
                    if (hides >= 0) screen.Add(New(back, "sign", Own, "Hidden", "0.00"));
                    var sorted = screen.OrderBy(e => e.T).ToList();
                    screen.Clear();
                    screen.AddRange(sorted);
                }
                var said = Said(s);
                T.Check(said.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", said)}");
            }
        }

        // playthrough-rush 2026-12-29_20-21-10, 444.0 s: a dash to the left whose first frame was not mirrored on the guest, and that a blow ended.
        [Test]
        private static void OneFrameToTheOtherSideIsNotTheWholePicture()
        {
            Check("as recorded", Foe, "Dash", Shows((0, 52, 'L')), Shows((35, 30, 'l')), null);
            Check("all of it", Foe, "Dash", Shows((0, 52, 'L')), Shows((35, 46, 'R')), "for 46 ms: right, on the host left");
            Check("half of a long one", Foe, "Dash", Shows((0, 300, 'L')), Shows((35, 300, 'l')), "for 300 ms: right, on the host left");
        }

        // helpers 2026-12-28_09-55-30, 16.3 s: a seeker over its target.
        [Test]
        private static void ASeekerGoneBeforeTheWordOfItsTurnBack()
        {
            var twice = Shows((0, 64, 'L'), (64, 51, 'L'));
            Check("as recorded", Helper, "Roll", twice, Shows((22, 39, 'L'), (61, 43, 'R')), null);
            Check("never to the right side", Helper, "Roll", twice, Shows((61, 43, 'R')), "right, on the host left");
            Check("too long", Helper, "Roll", twice, Shows((22, 39, 'L'), (61, 200, 'R')), "for 200 ms: right, on the host left");
            Check("another picture", Helper, "Attack", twice, Shows((22, 39, 'L'), (61, 43, 'R')), "right, on the host left");
            Check("an enemy", Foe, "Roll", twice, Shows((22, 39, 'L'), (61, 43, 'R')), "right, on the host left");
        }

        // spells-versus-water-guest 2026-12-29_23-29-41, 58.2 and 58.5 s: two seekers in frames of 119, 69 and 73 ms. m and k: mirrored for 67 and 15 % of it.
        [Test]
        private static void ASeekerThatIsATurnBehindInLongFrames()
        {
            var right = Shows((0, 107, 'R'));
            Check("turned back in the next roll", Helper, "Roll", right, Shows((75, 82, 'L'), (157, 70, 'm')), null);
            Check("never turned back", Helper, "Roll", right, Shows((75, 82, 'L')), "for 82 ms: left, on the host right");
            Check("too long in all", Helper, "Roll", right, Shows((75, 120, 'L'), (195, 70, 'm')), "for 120 ms: left, on the host right");
            Check("an enemy", Foe, "Roll", right, Shows((75, 82, 'L'), (157, 70, 'm')), "left, on the host right");

            var turned = Shows((0, 534, 'R'), (534, 35, 'L'));
            Check("turned within the roll before", Helper, "Roll", turned, Shows((91, 500, 'k'), (591, 40, 'R')), null);
            Check("never turned", Helper, "Roll", turned, Shows((91, 500, 'R'), (591, 40, 'R')), "for 40 ms: right, on the host left");
            Check("turned for less than the host's", Helper, "Roll", Shows((0, 534, 'R'), (534, 95, 'L')), Shows((91, 500, 'k'), (591, 40, 'R')), "for 40 ms: right, on the host left");
            Check("another enemy", Foe, "Roll", turned, Shows((91, 500, 'k'), (591, 40, 'R')), "right, on the host left");
        }

        // clear-view-versus-who 2027-01-01_23-07-18, 47.9 s, and helpers-1 at 120 pictures a second 2026-12-31_10-28-29, 86.8 s. The last roll of each is in no recording, only its death.
        [Test]
        private static void ASideOfOneFrameThatASendingCaught()
        {
            Up[] host = Shows((0, 102, 'U'), (102, 48, 'L'), (150, 33, 'D'), (183, 15, 'R')), guest = Shows((56, 99, 'U'), (158, 50, 'L'), (208, 49, 'R'));
            Up[] host120 = Shows((0, 58, 'U'), (58, 74, 'L'), (132, 8, 'R'), (140, 24, 'D'), (164, 51, 'D'), (215, 49, 'D'), (264, 41, 'D')), guest120 = Shows((44, 50, 'U'), (94, 50, 'L'), (144, 49, 'R'));
            const string Right = "right, on the host down";
            foreach (var (what, who, clip, there, here, died, says) in new (string, string, string, Up[], Up[], int, string?)[]
            {
                ("as recorded", Helper, "Roll", host, guest, 389, null),
                ("as recorded at 120", Helper, "Roll", host120, guest120, 333, null),
                ("the host's never looked there", Helper, "Roll", host[..3], guest, 389, Right),
                ("the host's had looked there long before", Helper, "Roll", Shows((0, 15, 'R'), (15, 87, 'U'), (102, 48, 'L'), (150, 120, 'D')), guest, 389, Right),
                ("the host's looked there only later", Helper, "Roll", Shows((0, 102, 'U'), (102, 48, 'L'), (150, 73, 'D'), (223, 15, 'R')), guest, 389, Right),
                ("for two sendings", Helper, "Roll", host, Shows((56, 99, 'U'), (158, 50, 'L'), (208, 99, 'R')), 389, "for 99 ms: right"),
                ("gone with it", Helper, "Roll", host, guest, 262, Right),
                ("nobody knows its end", Helper, "Roll", host, guest, -1, Right),
                ("another picture", Helper, "Attack", host, guest, 389, Right),
                ("an enemy", Foe, "Roll", host, guest, 389, Right),
            })
            {
                var s = With(who, clip, there, here);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    if (died >= 0) screen.Add(New(died, "hst", who, "Dead"));
                    screen.ByTime();
                }
                var said = Said(s);
                T.Check(says == null ? said.Count == 0 : said.Count == 1 && said[0].Contains(says), $"{what}: {string.Join(" | ", said)}");
            }
        }

        // versus-match-chaos 2026-12-28_07-10-44, 176.6 s.
        [Test]
        private static void AStrokeThatALongFrameOfTheHostHeldUpMayTurn()
        {
            foreach (var (what, frame, frameEnds, clean) in new[]
                { ("as recorded", 117, 60, true), ("no long frame", 0, 60, false), ("a frame that was over before it", 117, -10, false), ("a frame that began after it", 40, 60, false) })
            {
                var s = With(Friend, "Forehand", Shows((65, 99, 'D')), Shows((0, 99, 'L')));
                if (frame > 0) s.Host.Add(New(frameEnds, "feel", "-", "hitchMs", frame.ToString()));
                s.Host.ByTime();
                T.Check(Said(s).Count == (clean ? 0 : 1), $"{what}: clean should be {clean}");
            }
        }

        // versus-match 2026-12-28_08-05-29, 151.2 s: it ran to the left, down and to the left again on both screens, and then struck.
        [Test]
        private static void TheOwnStrokeOnADiagonalMayLookToTheOtherSide()
        {
            foreach (var (what, who, ms, host, guest, x, y, clean) in new[]
            {
                ("as recorded", Own, 99, "LDL", "LDL", -0.70, -0.66, true), ("a longer one", Own, 300, "LDL", "LDL", -0.70, -0.66, false), ("a friend's", Friend, 99, "LDL", "LDL", -0.70, -0.66, false),
                ("it ran straight on the host", Own, 99, "LLL", "LDL", -0.70, -0.66, false), ("it ran straight here", Own, 99, "LDL", "LLL", -0.70, -0.66, false),
                ("its way was no diagonal", Own, 99, "LDL", "LDL", -0.90, -0.30, false), ("another diagonal", Own, 99, "LDL", "LDL", -0.70, 0.66, false), ("it stood", Own, 99, "LDL", "LDL", -0.01, -0.01, false),
            })
            {
                var s = With(who, "Backhand", Shows((0, ms, 'L')), Shows((-20, ms, 'D')));
                foreach (var (screen, ways, late) in new[] { (s.Host, host, 0), (s.Guest, guest, -20) })
                {
                    screen.RemoveAll(e => e.Kind == "wiz" && e.Key == who[1..] && Math.Abs(e.T - Session.T0 - 50000) < 400);
                    for (int i = 0; i < 3; i++) screen.Add(New(late - 210 + 100 * i, "wiz", who[1..], Session.N(5 + x * i), Session.N(5 + y * i), "100", "Run", "3"));
                    for (int i = 0; i < 3; i++)
                        screen.Add(New(late - 150 + 50 * i, "pic", who, ways[i] == 'D' ? "RunDown" : "RunRight", "0.00", "0.05", "50", "50", ways[i] == 'L' ? "1.00" : "0.00"));
                    screen.ByTime();
                }
                T.Check(Said(s).Count == (clean ? 0 : 1), $"{what}: clean should be {clean}: {string.Join(" | ", Said(s))}");
            }
        }

        [Test]
        private static void ATurnThatComesATenthLaterIsBorne()
        {
            Check("turned at once", Foe, "Attack", Shows((0, 600, 'R')), Shows((50, 100, 'D'), (150, 450, 'R')), null);
            Check("turned late", Foe, "Attack", Shows((0, 600, 'R')), Shows((50, 200, 'D'), (250, 350, 'R')), "for 200 ms");
            foreach (string clip in new[] { "Run", "Idle", "Walk" })
            {
                Check(clip + ", turned soon", Foe, clip, Shows((0, 500, 'D'), (500, 900, 'R')), Shows((60, 590, 'D'), (650, 750, 'R')), null);
                Check(clip + ", turned late", Foe, clip, Shows((0, 500, 'D'), (500, 900, 'R')), Shows((60, 800, 'D'), (860, 540, 'R')), "down, on the host right");
                Check(clip + ", never", Foe, clip, Shows((0, 900, 'R')), Shows((60, 900, 'L')), "left, on the host right");
            }
        }

        // The mod turns a friend's wizard that stands after 0.1 s, the own one after 0.2 s and the way there and back.
        [Test]
        private static void TheOwnWizardMayTurnATenthLaterThanAFriends()
        {
            Up[] host = Shows((0, 2000, 'R')), guest = Shows((0, 700, 'R'), (700, 200, 'D'), (900, 1100, 'R'));
            Check("a friend", Friend, "Idle", host, guest, "for 200 ms: down");
            Check("the own", Own, "Idle", host, guest, null);
            Check("the own, longer", Own, "Idle", host, Shows((0, 700, 'R'), (700, 600, 'D'), (1300, 700, 'R')), "for 600 ms: down");
        }

        [Test]
        private static void OnlyTheSamePictureIsCompared()
        {
            Check("the host's second is the one", Foe, "Attack", Shows((0, 200, 'R'), (250, 600, 'D')), Shows((270, 600, 'D')), null);
            Check("of two within a tenth", Friend, "Hurt", Shows((0, 60, 'R'), (60, 700, 'U')), Shows((50, 60, 'U'), (110, 650, 'U')), null);
            // fault-wan-200-versus 2026-12-28_02-23-11, 39.8 s: a blow ended the host's volley before its last strokes.
            foreach (var (what, blowAt, clean) in new[] { ("a blow kept the host's from making it", 150, true), ("no blow", 0, false), ("a blow long after it", 700, false) })
            {
                var s = With(Own, "Forehand", Shows((0, 100, 'R')), Shows((76, 100, 'U')));
                s.Host.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && Math.Abs(e.T - Session.T0 - 50000) < 1000);
                if (blowAt > 0) s.Host.Add(New(blowAt, "wst", "1", "Hurt", "-"));
                s.Host.ByTime();
                T.Check(Said(s).Count == (clean ? 0 : 1), $"{what}: {string.Join(" | ", Said(s))}");
            }
            // last-boss 2026-12-30_00-09-53, 73.6 s: the blow ended the host's third stroke and the guest's fourth.
            foreach (var (what, who, hostBlow, guestBlow, hostStrokes, clean) in new[]
                     {
                         ("as recorded", Own, 180, 191, 1, true), ("a friend's", Friend, 180, 191, 1, true), ("the host had made as many", Own, 180, 191, 2, false),
                         ("no blow on the host", Own, 0, 191, 1, false), ("no blow here", Friend, 180, 0, 1, false), ("another blow", Own, 700, 191, 1, false),
                     })
            {
                var s = With(who, "Forehand", hostStrokes == 1 ? Shows((0, 116, 'R')) : Shows((0, 116, 'R'), (116, 64, 'R')), Shows((-113, 99, 'R'), (86, 105, 'D')));
                foreach (var (side, from, blow) in new[] { (s.Host, -10, hostBlow), (s.Guest, -120, guestBlow) })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == who[1..] && Math.Abs(e.T - Session.T0 - 50000) < 1000);
                    side.Add(New(from, "wst", who[1..], "ShootFireArc", "ShootFireArc"));
                    if (blow > 0) side.Add(New(blow, "wst", who[1..], "Hurt", "-"));
                    side.ByTime();
                }
                T.Check(Said(s).Count == 0 == clean, $"{what}: {string.Join(" | ", Said(s))}");
            }
            Check("a friend's can be later", Friend, "Forehand", Shows((0, 100, 'R')), Shows((76, 100, 'U')), "up, on the host right");
        }

        // attack-meets 2026-12-28_07-00-00, 214.6 s: an archer walked to the left on the host all along, its copy looked to the right for 20 of 62 s. By its
        // larger part both walked to the left.
        [Test]
        private static void APartOfAPictureToAnotherSideIsTold()
        {
            foreach (string clip in new[] { "Run", "Attack" })
                foreach (var (what, hostMs, hostPart, guestMs, guestPart, clean) in new[]
                {
                    ("a third of it", 1000, "1.00", 1000, "0.68", false), ("the other way round", 1000, "0.00", 1000, "0.32", false),
                    ("a turn a tenth later", 1000, "0.60", 1000, "0.70", true), ("the same on both", 1000, "0.55", 1000, "0.55", true),
                    ("it was over sooner", 1000, "0.80", 700, "1.00", true), ("shorter, and too long to the other side", 1000, "0.90", 700, "0.51", false),
                })
                {
                    var s = With(Foe, clip, Shows((0, hostMs, 'R')), Shows((30, guestMs, 'R')));
                    foreach (var (side, part) in new[] { (s.Host, hostPart), (s.Guest, guestPart) }) side.Find(e => e.Kind == "pic" && e.Key == Foe)!.F[5] = part;
                    var said = Said(s);
                    T.Check(clean ? said.Count == 0 : said.Count == 1 && said[0].Contains(" ms of its "), $"{clip}, {what}: {string.Join(" | ", said)}");
                }
        }

        // moments-random-fight 2026-12-30_20-48-26, 188.3 s: one picture of standing, and from the cast of Chaos Drop on nobody saw it.
        [Test]
        private static void APartThatNobodySawIsNotTold()
        {
            foreach (var (what, cast, hidden, back, clean) in new[]
            {
                ("as recorded", "UseChaosDrop", 1950, 4100, true), ("another cast", "UseEarthDrop", 1950, 4100, false), ("it was seen for most of that time", "UseChaosDrop", 3300, 4100, false),
                ("it came down before", "UseChaosDrop", 1950, 3500, false),
            })
            {
                var s = With(Friend, "Idle", Shows((0, 4000, 'R')), Shows((10, 4000, 'R')));
                foreach (var (side, part) in new[] { (s.Host, "0.68"), (s.Guest, "1.00") })
                {
                    side.Find(e => e.Kind == "pic" && e.Key == Friend && e.T >= Session.T0 + 54000)!.F[5] = part;
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == Friend[1..] && e.T > Session.T0 + 45000 && e.T < Session.T0 + 60000);
                    side.Add(New(-3000, "wst", Friend[1..], "Idle", "-"));
                    side.Add(New(hidden - 150, "wst", Friend[1..], cast, cast));
                    side.Add(New(4300, "wst", Friend[1..], "Idle", "-"));
                    side.Add(New(hidden, "sign", Friend, "Hidden", "1.00"));
                    side.Add(New(back, "sign", Friend, "Hidden", "0.00"));
                    side.ByTime();
                }
                var said = Said(s).FindAll(row => row.Contains(" ms of its "));
                T.Check(said.Count == 0 == clean, $"{what}: {string.Join(" | ", said)}");
            }
        }

        // moments-random-fight 2026-12-31_02-17-51, 156.8 s: one sample of the guest fell between the two casts, which lay 34 ms apart, and still had the old side.
        [Test]
        private static void ASampleBetweenTheTwoCastsOfADrop()
        {
            foreach (var (what, cast, guestCast, guestHides, hostBefore, clean) in new[]
            {
                ("as recorded", "UseChaosDrop", 534, 650, "1", true), ("another cast", "UseEarthDrop", 534, 650, "1", false), ("seen on the guest", "UseChaosDrop", 534, -1, "1", false),
                ("the casts far apart", "UseChaosDrop", 620, 700, "1", false), ("the host looked there before the cast", "UseChaosDrop", 534, 650, "3", false),
            })
            {
                var s = With(Friend, "Idle", Shows((0, 2300, 'R')), Shows((5, 2300, 'm')));
                foreach (var (side, casts, hides, before, first) in new[] { (s.Host, 500, 630, hostBefore, 55), (s.Guest, guestCast, guestHides, "1", 60) })
                {
                    side.RemoveAll(e => e.Kind is "wiz" or "wst" && e.Key == Friend[1..] && e.T > Session.T0 + 48000 && e.T < Session.T0 + 54000);
                    for (int at = first; at < 2300; at += 115)
                        side.Add(New(at, "wiz", Friend[1..], "5.00", "5.00", "99", at < casts ? "Idle" : cast, at < 300 ? "1" : at < casts ? before : "3", "IdleRight"));
                    side.Add(New(-1500, "wst", Friend[1..], "Idle", "-"));
                    side.Add(New(casts, "wst", Friend[1..], cast, cast));
                    side.Add(New(2650, "wst", Friend[1..], "Idle", "-"));
                    if (hides >= 0) side.Add(New(hides, "sign", Friend, "Hidden", "1.00"));
                    if (hides >= 0) side.Add(New(2350, "sign", Friend, "Hidden", "0.00"));
                    side.ByTime();
                }
                T.Check(Said(s).Count == 0 == clean, $"{what}: {string.Join(" | ", Said(s))}");
            }
        }

        // versus-match-chaos 2027-01-01_06-52-30, 130.7 s: two blows 17 ms apart, and the second killed. The guest drew the first alone, for as long as both.
        [Test]
        private static void TheFirstOfTwoBlowsIsTheOneThatTheGuestDrew()
        {
            foreach (var (what, firstSide, firstEnds, clean) in new[] { ("as recorded", 'L', 39, true), ("the first to another side too", 'U', 39, false), ("over long before the guest's", 'L', 12, false) })
            {
                var s = With(Friend, "Hurt", Shows((6, firstEnds - 6, firstSide), (39, 17, 'D')), Shows((0, 51, 'L')));
                foreach (var e in s.Host.Where(e => e.Kind == "pic" && e.Key == Friend))
                    if (e.T == Session.T0 + 50000 + firstEnds) e.F[3] = Math.Min(17, firstEnds - 6).ToString();
                    else if (e.T == Session.T0 + 50056) e.F[3] = "0";
                var said = Said(s);
                T.Check(said.Count == 0 == clean, $"{what}: {string.Join(" | ", said)}");
            }
        }

        // moments-random 2026-12-30_06-42-42, 226.4 s: cast to the left, dead 14 to 34 ms later, and the dead are turned to the right.
        [Test]
        private static void ACastThatEndedInDeathHasTheSideThatItBeganWith()
        {
            foreach (var (what, who, ms, guestBegan, dies, clean) in new[]
            {
                ("as recorded", Friend, 36, "3", "Dead", true), ("it began to the other side", Friend, 36, "1", "Dead", false), ("nobody died", Friend, 36, "3", "Idle", false),
                ("for longer", Friend, 90, "3", "Dead", false),
            })
            {
                var s = With(who, "Forehand", Shows((0, 46, 'L')), Shows((26, ms, 'R')));
                foreach (var (side, began, faces, died) in new[] { (s.Host, 0, "3", 28), (s.Guest, 26, guestBegan, 40) })
                {
                    side.RemoveAll(e => e.Kind is "wiz" or "wst" && e.Key == who[1..] && Math.Abs(e.T - Session.T0 - 50000) < 300);
                    side.Add(New(began, "wiz", who[1..], "5.00", "5.00", "99", "UseLightningFist", faces, "ForehandRight"));
                    side.Add(New(died, "wst", who[1..], dies, "-"));
                    side.Add(New(died + 6, "wiz", who[1..], "5.00", "5.00", "0", dies, "1", "ForehandRight"));
                    side.ByTime();
                }
                T.Check(Said(s).Count == 0 == clean, $"{what}: {string.Join(" | ", Said(s))}");
            }
        }

        // playthrough-air 2026-12-28_10-42-22, 626.7 s: the host's stroke came 124 ms later, after a frame of 130 ms, and its player had turned.
        [Test]
        private static void AStrokeThatLongFramesOfItsComboHeldUpMayTurn()
        {
            foreach (var (what, who, frame, frameAt, before, clean) in new[]
            {
                ("as recorded", Friend, 130, -150, "0.00", true), ("no long frame", Friend, 0, 0, "0.00", false), ("a frame too short for it", Friend, 60, -150, "0.00", false),
                ("a frame before the combo", Friend, 130, -500, "0.00", false), ("its player never turned", Friend, 130, -150, "1.00", false), ("the own wizard", Own, 130, -150, "0.00", false),
            })
            {
                var s = With(who, "Backhand", Shows((0, 300, 'L')), Shows((-124, 400, 'R')));
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == who[1..] && Math.Abs(e.T - Session.T0 - 50000) < 1000);
                    foreach (int at in new[] { -400, -200, 0 }) side.Add(New(at, "wst", who[1..], "FireballState", "Fireball"));
                }
                s.Host.Add(New(0, "pic", who, "ForehandRight", "0.00", "0.50", "200", "200", before));
                if (frame > 0) s.Host.Add(New(frameAt, "feel", "-", "hitchMs", frame.ToString()));
                foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
                T.Check(Said(s).Count == 0 == clean, $"{what}: {string.Join(" | ", Said(s))}");
            }
        }

        // ground-aims 2026-12-30_06-26-33, 201.2 s: struck, then a frame of 105 ms, and the news of its next side at the end of that.
        [Test]
        private static void ASideThatCameAtTheEndOfALongFrameWasSeenForADrawing()
        {
            foreach (var (what, who, ms, frame, facing, clean) in new[]
            {
                ("as recorded", Friend, 122, 105, "3", true), ("no long frame", Friend, 122, 0, "3", false), ("seen for longer than a drawing", Friend, 180, 105, "3", false),
                ("it looked to that side before", Friend, 122, 105, "1", false),
            })
            {
                var s = With(who, "Hurt", Shows((0, 98, 'L')), Shows((26, ms, 'R')));
                foreach (var e in s.Guest.Where(e => e.Kind == "wiz" && e.Key == who[1..])) e.F[4] = facing;
                if (frame > 0) s.Guest.Add(New(26 + frame + 1, "feel", "-", "hitchMs", frame.ToString()));
                s.Guest.ByTime();
                T.Check(Said(s).Count == 0 == clean, $"{what}: {string.Join(" | ", Said(s))}");
            }
        }

        // playthrough-air 2026-12-28_10-42-22, 393.7 s: right, down, down for its player, and right, right, down on the host.
        [Test]
        private static void TheOwnWizardMayTurnAStrokeSooner()
        {
            foreach (var (what, who, before, after, ms, clean) in new[]
            {
                ("as recorded", Own, 'R', 'D', 99, true), ("a friend", Friend, 'R', 'D', 99, false), ("it looked so before too", Own, 'D', 'D', 99, false),
                ("the host's never turned", Own, 'R', 'R', 99, false), ("too long", Own, 'R', 'D', 250, false),
            })
            {
                var s = With(who, "Forehand", Shows((23, 99, 'R')), Shows((0, ms, 'D')));
                s.Guest.Add(New(0, "pic", who, "Backhand" + (before == 'R' ? "Right" : "Down"), "0.00", "0.50", "200", "200", "0.00"));
                s.Host.Add(New(222, "pic", who, "Backhand" + (after == 'R' ? "Right" : "Down"), "0.00", "0.50", "100", "100", "0.00"));
                foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
                var said = Said(s).FindAll(m => m.Contains("Forehand"));
                T.Check(said.Count == 0 == clean, $"{what}: {string.Join(" | ", said)}");
            }
        }

        // enemies-super-2 2026-12-28_13-56-51, 135.8 s: right, left and down, a frame each.
        [Test]
        private static void ThreeBlowsInOneMomentShowNoSideThatCounts()
        {
            foreach (var (what, who, hostBlows, guestBlows, after, guestMs, clean) in new[]
            {
                ("as recorded", Friend, 3, 3, 'D', 36, true), ("the own wizard", Own, 3, 3, 'D', 36, true), ("two blows", Friend, 2, 2, 'D', 36, false),
                ("one was missing here", Friend, 3, 2, 'D', 36, false), ("it went on to another side", Friend, 3, 3, 'U', 36, false), ("for longer", Friend, 3, 3, 'D', 90, false),
            })
            {
                var s = With(who, "Hurt", Shows((0, 27, 'L'), (27, 215, 'D')), Shows((-4, guestMs, 'R'), (guestMs - 4, 225, after)));
                foreach (var (side, blows, from) in new[] { (s.Host, hostBlows, -8), (s.Guest, guestBlows, -5) })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == who[1..] && Math.Abs(e.T - Session.T0 - 50000) < 1000);
                    for (int i = 0; i < blows; i++) side.Add(New(from + 16 * i, "wst", who[1..], "Hurt", "-"));
                    side.ByTime();
                }
                var said = Said(s).FindAll(m => m.Contains("right, on the host left"));
                T.Check(said.Count == 0 == clean, $"{what}: {string.Join(" | ", Said(s))}");
            }
        }

        // moments-random-versus 2026-12-30_23-32-58, 78.3 s: a wizard under 40 blows. The host drew one picture to the left for 631 ms where the guest drew five, then one of 14 ms that the guest had not.
        [Test]
        private static void ThePictureThatWasThereAllTheWhileIsMeant()
        {
            foreach (var (what, side, lasts, clean) in new[]
                     { ("as recorded", 'L', 631, true), ("the host's looked the other way", 'R', 631, false), ("the host's was over before", 'L', 560, false), ("it turned in the middle", 'm', 631, false) })
            {
                var said = Said(With(Friend, "Hurt",
                    Shows((0, lasts, side), (631, 14, 'D'), (645, 84, 'L'), (729, 68, 'D'), (797, 69, 'L'), (866, 33, 'D'), (899, 123, 'L'), (1022, 29, 'D')),
                    Shows((368, 51, 'L'), (419, 53, 'L'), (472, 48, 'L'), (520, 84, 'L'), (604, 133, 'L'), (737, 69, 'D'), (806, 67, 'L'), (873, 34, 'D'), (907, 72, 'L'), (979, 33, 'L'), (1012, 32, 'D'))));
                T.Check(said.Count == 0 == clean, $"{what}: {string.Join(" | ", said)}");
            }
        }

        // fault-jitter-50 at 120 pictures a second 2026-12-31_17-22-07, 74.5 s: blow after blow, all shown some 115 ms later on the guest. The pictures and their order are the same.
        [Test]
        private static void TheSamePicturesATripLaterAreTheSame()
        {
            foreach (var (what, after, lasts, clean) in new[]
                     { ("as recorded", 'U', 77, true), ("the one after it looks elsewhere", 'L', 77, false), ("for much longer", 'U', 98, false) })
            {
                var s = With(Friend, "Hurt",
                    Shows((22, 82, 'D'), (163, 16, 'D'), (179, 102, 'R'), (281, 133, 'D'), (414, 73, 'D'), (620, 190, 'U'), (810, 82, 'D'), (941, 74, 'D'), (1065, 26, 'D'), (1091, 98, 'D'), (1189, 125, 'D'), (1314, 76, 'D'), (1524, 262, 'U')),
                    Shows((129, 80, 'D'), (254, 27, 'D'), (281, 116, 'R'), (397, 134, 'D'), (531, lasts, 'D'), (706, 203, after), (909, 65, 'D'), (1025, 136, 'D'), (1179, 120, 'D'), (1299, 134, 'D'), (1433, 76, 'D'), (1644, 273, 'U')));
                s.Guest.RemoveAll(e => e.Kind == "clk" && Math.Abs(e.T - Session.T0 - 50000) < 6000);
                s.Guest.Add(New(0, "clk", "-", "0", "180"));
                s.Guest.ByTime();
                var said = Said(s).FindAll(m => m.Contains(": down, on the host"));
                T.Check(said.Count == 0 == clean, $"{what}: {string.Join(" | ", Said(s))}");
            }
        }

        // moments-versus 2026-12-28_19-00-32, 160.1 s: the host's picture went on over the next blow, from the other side, in one long frame.
        [Test]
        private static void ABlowInALongFrameOfTheHostEndsThePictureUnseen()
        {
            foreach (var (what, frame, looked, blow, clean) in new[]
                     { ("as recorded", "88.00", "3", 91, true), ("no long frame", "17.00", "3", 91, false), ("it looked the other way before", "88.00", "1", 91, false), ("no blow then", "88.00", "3", -1, false) })
            {
                var s = With(Friend, "Hurt", Shows((0, 121, 'R')), Shows((2, 99, 'L')));
                s.Host.RemoveAll(e => (e.Kind == "wst" || e.Kind == "wiz") && e.Key == "0" && Math.Abs(e.T - Session.T0 - 50000) < 1000);
                s.Host.Add(New(-2, "wst", "0", "Hurt", "-"));
                if (blow >= 0) s.Host.Add(New(blow, "wst", "0", "Hurt", "-"));
                s.Host.Add(New(80, "wiz", "0", "26.52", "-24.16", "404", "Hurt", looked, "HurtRight"));
                s.Host.Add(New(105, "feel", "-", "frameMs", frame));
                s.Host.ByTime();
                T.Check(Said(s).Count == 0 == clean, $"{what}: {string.Join(" | ", Said(s))}");
            }
        }

        // spells-versus-chaos-guest 2026-12-28_15-16-01, 141.6 s: four blows within 35 ms, and a picture of no length before them on the host only, so the pairs are shifted by one.
        [Test]
        private static void BlowsInOneMomentAreFoundWhereThePairsAreShifted()
        {
            foreach (var (what, guestBlows, after, clean) in new[] { ("as recorded", 4, 'U', true), ("one was missing here", 3, 'U', false), ("it went on to another side", 4, 'D', false) })
            {
                var s = With(Friend, "Hurt", Shows((-265, 16, 'R'), (-249, 215, 'D'), (-34, 34, 'R'), (0, 33, 'R'), (33, 132, 'U'), (165, 116, 'D')),
                    Shows((-255, 216, 'D'), (-39, 33, 'R'), (-6, 33, 'L'), (27, 133, after), (160, 16, 'R'), (176, 99, 'D')));
                foreach (var (side, blows, from) in new[] { (s.Host, 4, -2), (s.Guest, guestBlows, -6) })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == Friend[1..] && Math.Abs(e.T - Session.T0 - 50000) < 1000);
                    for (int i = 0; i < blows; i++) side.Add(New(from + 10 * i, "wst", Friend[1..], "Hurt", "-"));
                    side.ByTime();
                }
                var said = Said(s).FindAll(m => m.Contains("left, on the host"));
                T.Check(said.Count == 0 == clean, $"{what}: {string.Join(" | ", Said(s))}");
            }
        }

        // moments-random 2026-12-29_03-12-18, 74.4 s, and spells-water 04-10-02, 136.4 s (the other way round): one screen went on with the picture through the turn.
        [Test]
        private static void OnePictureThroughATurnBesideTwo()
        {
            foreach (bool hostLong in new[] { false, true })
                foreach (var (what, shortWays, longWays, clean) in new[]
                {
                    ("both turned at the same time", "33331111", "33331111", true), ("the one with the long picture looked to the other side", "33331111", "11111111", false),
                    ("it turned much too early", "33331111", "31111111", false), ("no samples", "", "", false), ("neither turned, but the picture was another one", "33333333", "33333333", false),
                })
                {
                    var two = Shows((0, 400, 'L'), (400, 2000, 'R'));
                    var one = Shows((0, 2400, 'R'));
                    var s = With(Foe, "Run", hostLong ? one : two, hostLong ? two : one);
                    foreach (var (screen, ways) in new[] { (s.Host, hostLong ? longWays : shortWays), (s.Guest, hostLong ? shortWays : longWays) })
                    {
                        screen.RemoveAll(e => e.Kind == "ene" && e.Key == "900");
                        for (int i = 0; i < ways.Length; i++) screen.Add(New(20 + 110 * i, "ene", "900", "1.00", "2.00", "55", "Run", ways[i].ToString(), "RunRight"));
                        screen.ByTime();
                    }
                    var said = Said(s);
                    T.Check(clean == (said.Count == 0), $"{what}, {(hostLong ? "the host's" : "the guest's")} is one: {string.Join(" | ", said)}");
                }
        }

        // versus-match-chaos 2026-12-30_00-37-58, 84.7 s: a run to the left for 0.18 s, all of it in one frame of the host's.
        [Test]
        private static void ARunWhollyInOneFrameOfTheHost()
        {
            foreach (var (what, frame, next, clean) in new[] { ("as recorded", 208, 'R', true), ("a shorter frame", 150, 'R', false), ("the next one looks elsewhere", 208, 'U', false) })
            {
                var s = With(Friend, "Run", Shows((-1, 217, 'D'), (216, 249, 'R')), Shows((6, 16, 'D'), (22, 182, 'L'), (204, 266, next)));
                s.Host.Add(New(226, "feel", "-", "hitchMs", frame.ToString()));
                s.Host.ByTime();
                var said = Said(s);
                T.Check(said.Count == 0 == clean, $"{what}: {string.Join(" | ", said)}");
            }
        }

        // Before package SIDES a recording did not say how long a picture was mirrored; the samples tell which way its body looked.
        [Test]
        private static void OlderRecordingsTellTheLeftByTheirSamples()
        {
            foreach (var (what, host, guest, says) in new[]
                     {
                         ("both to the left", "33", "33", (string?)null), ("to the other", "33", "11", "right, on the host left"),
                         ("it turned meanwhile", "13", "11", null), ("no sample", "", "11", null)
                     })
            {
                var s = With(Foe, "Attack", Shows((0, 400, '?')), Shows((30, 400, '?')));
                foreach (var (screen, ways) in new[] { (s.Host, host), (s.Guest, guest) })
                {
                    for (int i = 0; i < ways.Length; i++) screen.Add(New(100 + 150 * i, "ene", "900", "1.00", "2.00", "55", "Attack", ways[i].ToString(), "AttackRight"));
                    screen.ByTime();
                }
                var said = Said(s);
                T.Check(says == null ? said.Count == 0 : said.Count == 1 && said[0].Contains(says), $"{what}: {string.Join(" | ", said)}");
            }
        }

        // attack-meets-4 2026-12-30_15-44-35, 449.0 s: the last boss dashed down and at once up. The copy slid down for 34 ms in between.
        [Test]
        private static void ACopySlidesTillTheWordOfTheNextDashComes()
        {
            foreach (var (what, slid, hostGap, hostWay, second, clean) in new[]
            {
                ("as recorded", 34, 0, "DashDown", true, true), ("for longer", 60, 0, "DashDown", true, false), ("the host's dashed another way", 34, 0, "DashRight", true, false),
                ("the host's did not dash on at once", 34, 30, "DashDown", true, false), ("the copy does not dash on", 34, 0, "DashDown", false, false),
            })
            {
                var s = With(Foe, "Slide", Shows((-918, 956, 'U'), (319, 500, 'U')), Shows((-793, 936, 'U'), (258, slid, 'D'), (374 + slid, 500, 'U')));
                s.Host.Add(New(187, "pic", Foe, hostWay, "0.00", "7.95", "149", "149", "0.00"));
                s.Host.Add(New(319, "pic", Foe, "DashUp", "0.00", "6.96", $"{132 - hostGap}", $"{132 - hostGap}", "0.00"));
                s.Guest.Add(New(258, "pic", Foe, "DashDown", "0.00", "5.95", "115", "115", "0.00"));
                if (second) s.Guest.Add(New(258 + slid + 116, "pic", Foe, "DashUp", "0.00", "5.97", "116", "116", "0.00"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var said = Said(s);
                T.Check((said.Count == 0) == clean, $"{what}: {string.Join(" | ", said)}");
            }
        }

        // attack-meets-4 2026-12-30_16-42-57, 379.3 s: the last boss turned right, down and right in his grab, and the copy, held back by a test, the same 0.36 s later.
        [Test]
        private static void ACopyTurnsAsLongAfterAStateThatATestHeld()
        {
            foreach (var (what, held, down, state, clean) in new[]
            {
                ("as recorded", "Grab", 360, "Grab", true), ("nothing was held", "", 360, "Grab", false), ("another state was held", "Dash", 360, "Grab", false),
                ("it turned too late even so", "Grab", 440, "Grab", false), ("in another state than the host's", "Grab", 360, "Dash", false),
            })
            {
                var s = With(Foe, "Backhand", Shows((-615, 615, 'U'), (0, 379, 'D'), (379, 398, 'U')), Shows((-255, 615, 'U'), (down, 379, 'D'), (down + 379, 397, 'U')));
                s.Host.Add(New(-633, "est", "900", "Grab"));
                if (held != "") s.Guest.Add(New(-554, "held", "900", held));
                s.Guest.Add(New(-273, "est", "900", state));
                s.Host.ByTime();
                s.Guest.ByTime();
                var said = Said(s);
                T.Check((said.Count == 0) == clean, $"{what}: {string.Join(" | ", said)}");
            }
        }
    }
}

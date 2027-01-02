// Flights.cs: the two screens at two places of one flight.
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class FlightsTests
    {
        private static Ev New(double sec, string kind, string key, params string[] f) => new Ev { T = Session.T0 + (long)(sec * 1000), Kind = kind, Key = key, F = f };

        private static List<string> Found(Session s, string kind)
        {
            s.Host.ByTime();
            s.Guest.ByTime();
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load(), null).Mismatches
                .Where(m => m.Kind == kind).Select(m => m.Text).ToList();
        }

        // moments-4 2026-12-28_19-35-15, 108.2 s
        [Test]
        private static void AShotThatFlewOnInALongFrame()
        {
            foreach (var (what, frameMs, hostFrameMs, x, y, thenY, clean) in new[]
            {
                ("as recorded", 69, 0, 100.0, 141.46, 139.54, true), ("the host's frame was long", 0, 69, 100.0, 141.46, 139.54, true),
                ("no long frame", 0, 0, 100.0, 141.46, 139.54, false), ("further than that frame", 69, 0, 100.0, 144.0, 139.54, false),
                ("beside its way", 69, 0, 102.0, 139.54, 139.54, false), ("it was never put right", 69, 0, 100.0, 141.46, 141.46, false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(49, "atk", "900", "w0", "UseTest", "100.00", "137.90"));
                s.Host.Add(New(50, "atk", "901", "w0", "UseTest", "100.00", "139.54"));
                s.Guest.Add(New(50.046, "atk", "901", "w0", "UseTest", Session.N(x), Session.N(y)));
                s.Host.Add(New(50.116, "snd", "902", "Test", "100.00", "139.54", "1", "0", "0"));
                s.Guest.Add(New(50.178, "snd", "902", "Test", Session.N(x), Session.N(thenY), "1", "0", "0"));
                if (frameMs > 0) s.Guest.Add(New(50.031, "feel", "-", "hitchMs", frameMs.ToString()));
                if (hostFrameMs > 0) s.Host.Add(New(49.985, "feel", "-", "hitchMs", hostFrameMs.ToString()));
                var found = Found(s, "atk");
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // step-ways 2026-12-30_16-14-52, 43.6 s
        [Test]
        private static void TheSmokeOfAFireballThatFlewOnInALongFrame()
        {
            foreach (var (what, frameMs, x, y, endX, clean) in new[]
            {
                ("as recorded", 94, -3.79, -1.49, -10.28, true), ("no long frame", 0, -3.79, -1.49, -10.28, false), ("further than that frame", 60, -7.0, -3.53, -10.28, false),
                ("beside its way", 94, -3.79, 0.4, -10.28, false), ("the ball ended elsewhere", 94, -3.79, -1.49, -7.0, false),
            })
            {
                var s = new Session();
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                foreach (var (side, lag) in new[] { (s.Host, 0.0), (s.Guest, 0.057) })
                    side.Add(New(49.944 + lag, "prj", "77715", "w0", "Fireball", "0.00", "0.90", "4-4-4-4", "Effect"));
                s.Host.Add(New(50, "cos", "77738", "SmokeEmitter", "-2.16", "-0.47", "1.00", "90", "0-0-0-1", "Trail"));
                s.Guest.Add(New(50.14, "cos", "77738", "SmokeEmitter", Session.N(x), Session.N(y), "1.00", "90", "0-0-0-1", "Trail"));
                s.Host.Add(New(50.296, "cos", "77743", "FireExplosion", "-10.28", "-5.60", "0.00", "0", "4-4-4-4", "Effect"));
                s.Guest.Add(New(50.378, "cos", "77743", "FireExplosion", Session.N(endX), "-5.60", "0.00", "0", "4-4-4-4", "Effect"));
                if (frameMs > 0) s.Guest.Add(New(50.141, "feel", "-", "hitchMs", frameMs.ToString()));
                var found = Found(s, "cos").Where(text => text.Contains("SmokeEmitter")).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // relics-duel-8 2026-12-31_15-58-08, 105.3 s, in slow motion, and memory-rounds 2026-12-30_16-59-59, 68.6 s
        [Test]
        private static void SmokeThatBeganJustAsTheBallLeftTheHand()
        {
            foreach (var (what, hostX, hostY, guestX, guestY, guestAge, madeX, guestEndX, clean) in new[]
            {
                ("as recorded", -2.22, 1.62, -3.27, 2.76, 0.741, -3.27, 5.90, true), ("the other way round", -3.27, 2.76, -2.22, 1.62, 0.701, -3.27, 5.90, true),
                ("neither in the hand", -2.22, 1.62, -0.97, 0.36, 0.741, -3.27, 5.90, false), ("much later", -2.22, 1.62, -3.27, 2.76, 0.85, -3.27, 5.90, false),
                ("too far on", -1.60, 1.00, -3.27, 2.76, 0.741, -3.27, 5.90, false), ("beside its way", -3.0, 1.1, -3.27, 2.76, 0.741, -3.27, 5.90, false),
                ("made elsewhere on the guest", -2.22, 1.62, -3.87, 2.76, 0.741, -3.87, 5.90, false), ("it burst elsewhere on the guest", -2.22, 1.62, -3.27, 2.76, 0.741, -3.27, 7.2, false),
            })
            {
                var s = new Session();
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "0.00", "0", "4-4-4-4", "Effect" }).ToArray();
                s.Host.Add(New(50, "prj", "77715", "w0", "Fireball", "-3.27", "2.76", "4-4-4-4", "Effect"));
                s.Guest.Add(New(50.013, "prj", "77715", "w0", "Fireball", Session.N(madeX), "2.76", "4-4-4-4", "Effect"));
                s.Host.Add(New(50.701, "cos", "77738", "SmokeEmitter", Session.N(hostX), Session.N(hostY), "1.00", "90", "0-0-0-1", "Trail"));
                s.Guest.Add(New(50.013 + guestAge, "cos", "77738", "SmokeEmitter", Session.N(guestX), Session.N(guestY), "1.00", "90", "0-0-0-1", "Trail"));
                s.Host.Add(New(51.126, "cos", "77743", "FireExplosion", "5.92", "-6.52", "0.00", "0", "4-4-4-4", "Effect"));
                s.Guest.Add(New(51.181, "cos", "77743", "FireExplosion", Session.N(guestEndX), "-6.50", "0.00", "0", "4-4-4-4", "Effect"));
                var found = Found(s, "cos").Where(text => text.Contains("SmokeEmitter")).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // The same run as the first, 122.7 s: two of seven that fly side by side.
        [Test]
        private static void FlashesOnTheWayOfAShot()
        {
            foreach (var (what, name, shot, hostX, hostY, guestX, guestY, clean) in new[]
            {
                ("as recorded", "ChaosLightningBurst", "ChaosEraser", 96.25, 112.23, 97.5, 109.0, true), ("another effect", "Test", "ChaosEraser", 96.25, 112.23, 97.5, 109.0, false),
                ("another shot", "ChaosLightningBurst", "Test", 96.25, 112.23, 97.5, 109.0, false), ("between two of them", "ChaosLightningBurst", "ChaosEraser", 96.25, 112.23, 98.1, 109.0, false),
                ("behind them", "ChaosLightningBurst", "ChaosEraser", 96.25, 112.23, 97.5, 99.0, false), ("further than it can be", "ChaosLightningBurst", "ChaosEraser", 96.25, 112.23, 97.5, 140.0, false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    foreach (var e in side.Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                    foreach (var e in side.Where(e => e.Kind == "wiz" && e.Key == "0")) (e.F[0], e.F[1]) = ("100.00", "104.00");
                    for (int i = -3; i <= 3; i++) side.Add(New(49.5, "prj", (900 + i).ToString(), "w0", shot, Session.N(100 + 1.25 * i), "105.40"));
                }
                s.Host.Add(New(50, "cos", "910", name, Session.N(hostX), Session.N(hostY), "2.00", "90", "4-4-4-2", "Effect"));
                s.Guest.Add(New(50.02, "cos", "910", name, Session.N(guestX), Session.N(guestY), "2.00", "90", "4-4-4-2", "Effect"));
                var found = Found(s, "cos").Where(text => text.Contains(name)).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // A drop every 0.2 s from a flying Aqua Prison, and one long picture on one screen as one falls.
        [Test]
        private static void ADropOfAFlightFallsLateInALongFrame()
        {
            foreach (var (what, frameMs, lateX, lateY, nextX, onHost, clean) in new[]
            {
                ("as recorded", 85, -22.45, 1.6, -24.95, true, true), ("the same on the guest", 85, -22.45, 1.6, -24.95, false, true),
                ("no long picture", 0, -22.45, 1.6, -24.95, true, false), ("further than the picture explains", 40, -22.45, 1.6, -24.95, true, false),
                ("beside the flight", 85, -22.45, 2.2, -24.95, true, false), ("the next one lies elsewhere too", 85, -22.45, 1.6, -27.0, true, false),
                ("back along the flight", 85, -18.45, 1.6, -24.95, true, false)
            })
            {
                var s = new Session(0);
                var (late, soon) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                foreach (var side in new[] { s.Host, s.Guest })
                    foreach (var e in side.Where(e => e.Kind == "wiz" && e.Key == "0")) (e.F[0], e.F[1]) = ("-22.00", "3.00");
                Drop(soon, 50.0, -15.45, 1.6); Drop(late, 50.03, -15.7, 1.6);
                Drop(soon, 50.2, -20.45, 1.6); Drop(late, 50.305, lateX, lateY);
                Drop(soon, 50.385, -24.95, 1.6); Drop(late, 50.4, nextX, 1.6);
                if (frameMs > 0) late.Add(New(50.306, "feel", "-", "hitchMs", Session.N(frameMs)));
                var found = Found(s, "cos").Where(text => text.Contains("WaterDropEmitter")).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }

            static void Drop(List<Ev> side, double at, double x, double y) =>
                side.Add(New(at, "cos", ((int)(at * 1000)).ToString(), "WaterDropEmitter", Session.N(x), Session.N(y), "1.00", "90", "4-4-4-4", "Effect"));
        }

        // cast-back-water-versus 2026-12-30_12-23-42, 17.2 s: the host's ball ended in the hand, the guest's 1.8 units on, each with its ring of drops.
        [Test]
        private static void EachScreensBallHasItsOwnDrops()
        {
            foreach (var (what, blow, ball, ringY, endY, clean) in new[]
            {
                ("as recorded", true, "WaterBall", -20.99, -21.94, true), ("no blow", false, "WaterBall", -20.99, -21.94, false), ("another shot", true, "Fireball", -20.99, -21.94, false),
                ("no ball ended there", true, "WaterBall", -23.99, -21.94, false), ("it had flown far", true, "WaterBall", -29.05, -30.0, false),
            })
            {
                var s = new Session(0);
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                foreach (var (side, end, drop) in new[] { (s.Host, -20.10, -19.15), (s.Guest, endY, ringY) })
                {
                    side.Add(New(50.0, "prj", "901", "w1", ball, "29.00", "-20.10", "4-4-4-3", "Effect"));
                    side.Add(New(50.17, "cos", "3425", "WaterDropEmitter", "29.00", Session.N(drop), "1.00", "90", "4-4-4-4", "Effect"));
                    if (blow) side.Add(New(50.175, "blow", "1", "77", "stuns"));
                    side.Add(New(50.19, "went", "p901", "29.00", Session.N(end)));
                    side.ByTime();
                }
                var found = Found(s, "cos").Where(text => text.Contains("WaterDropEmitter")).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // cast-back-water+fps120 2027-01-02_05-11-21, 12.5 s: the ring is as wide as the ball, and the host's was charged less (0.88, here 0.95). Thrown here 6 ms before its wizard was told of the blow.
        [Test]
        private static void ABallInTheHandThereHasANarrowerRingThanTheOneThrownHere()
        {
            foreach (var (what, wizard, shot, blow, turned, turnedMs, hostY, hostEndY, endY, ring, leftOut, clean) in new[]
            {
                ("as recorded", "w1", "WaterBall", "1", "-90", 29, 1.90, 1.90, 0.06, 0.95, -1, true),
                ("a friend's", "w0", "WaterBall", "1", "-90", 29, 1.90, 1.90, 0.06, 0.95, -1, false),
                ("another shot", "w1", "Fireball", "1", "-90", 29, 1.90, 1.90, 0.06, 0.95, -1, false),
                ("another blow", "w1", "WaterBall", "2", "-90", 29, 1.90, 1.90, 0.06, 0.95, -1, false),
                ("no blow here", "w1", "WaterBall", "", "-90", 29, 1.90, 1.90, 0.06, 0.95, -1, false),
                ("never thrown here", "w1", "WaterBall", "1", "-", 29, 1.90, 1.90, 0.06, 0.95, -1, false),
                ("thrown long before", "w1", "WaterBall", "1", "-90", 400, 1.90, 1.90, 0.06, 0.95, -1, false),
                ("not on the way of the throw", "w1", "WaterBall", "1", "90", 29, 1.90, 1.90, 0.06, 0.95, -1, false),
                ("further than it can have flown", "w1", "WaterBall", "1", "-90", 29, 1.90, 1.90, -1.80, 0.95, -1, false),
                ("it had flown on the host too", "w1", "WaterBall", "1", "-90", 29, 1.90, 2.50, 0.06, 0.95, -1, false),
                ("wider than any ball", "w1", "WaterBall", "1", "-90", 29, 1.90, 1.90, -0.80, 1.60, -1, false),
                ("a drop is missing here", "w1", "WaterBall", "1", "-90", 29, 1.90, 1.90, 0.06, 0.95, 0, false),
            })
            {
                var s = new Session();
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                foreach (var (side, made, drops, end, fromY, toY, wide, number) in new[] { (s.Host, 50.005, 50.090, 50.113, hostY, hostEndY, 0.88, "1"), (s.Guest, 49.964, 50.121, 50.155, 1.90, endY, ring, blow) })
                {
                    side.Add(New(made, "prj", "901", wizard, shot, "-1.00", Session.N(fromY), "4-4-4-3", "Effect"));
                    int n = 0;
                    foreach (var (dx, dy) in new[] { (0.0, 1.0), (0.866, -0.5), (-0.866, -0.5) })
                    {
                        if (side != s.Guest || n != leftOut)
                            side.Add(New(drops, "cos", (3425 + n).ToString(), "WaterDropEmitter", Session.N(-1 + wide * dx), Session.N(toY + wide * dy), "1.00", "90", "4-4-4-4", "Effect"));
                        n++;
                    }
                    if (number != "") side.Add(New(side == s.Guest ? 50.127 : 50.098, "blow", "1", number, "stuns"));
                    side.Add(New(end, "went", "p901", "-1.00", Session.N(toY)));
                }
                s.Host.Add(New(50.029, "turn", "p901", "-", "1.00", "unsent"));
                s.Guest.Add(New(50.121 - turnedMs / 1000.0, "turn", "p901", turned, "1.00"));
                foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
                var found = Found(s, "cos").Where(text => text.Contains("WaterDropEmitter")).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // ground-aims 2026-12-30_06-26-33, 156.4 s: the ice boss's three balls circled on in a guest's frame of 199 ms, and his bombs came to the same places.
        [Test]
        private static void TheIceBosssBallsCircleOnInALongFrame()
        {
            foreach (var (what, frameMs, throws, bombs, bombX, clean) in new[]
            {
                ("as recorded", 199, true, 3, 1.6, true), ("no long frame", 0, true, 3, 1.6, false), ("nobody throws there", 199, false, 3, 1.6, false),
                ("a bomb is missing", 199, true, 2, 1.6, false), ("a bomb comes elsewhere", 199, true, 3, 3.6, false),
            })
            {
                var s = new Session(0);
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                foreach (var (side, at, x, y) in new[] { (s.Host, 50.43, -2.0, 27.49), (s.Guest, 50.539, -1.94, 29.69) })
                {
                    bool here = side == s.Guest;
                    if (throws) side.Add(New(at - 0.5, "atk", "842", "-", "IceBossWaterBomb", "-4.11", "28.38"));
                    side.Add(New(at, "cos", "3425", "WaterDropEmitter", Session.N(x), Session.N(y), "1.00", "90", "4-4-4-4", "Effect"));
                    foreach (var (n, bx, by) in new[] { (0, -1.0, 40.36), (1, here ? bombX : 1.6, 35.86), (2, -3.6, 35.86) })
                        if (!here || n < bombs) side.Add(New(at, "atk", (845 + n).ToString(), "-", "WaterBomb", Session.N(bx), Session.N(by)));
                }
                if (frameMs > 0) s.Guest.Add(New(50.543, "feel", "-", "hitchMs", Session.N(frameMs)));
                foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
                var found = Found(s, "cos").Where(text => text.Contains("WaterDropEmitter")).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // ground-aims 2026-12-31_20-17-21, 621.0 s: the long frame lay in the wind-up, 0.37 s before the throw.
        [Test]
        private static void TheIceBosssBallsAreAheadAfterALongFrameOfHisWindUp()
        {
            foreach (var (what, frameMs, before, x, y, clean) in new[]
            {
                ("as recorded", 120.54, 0.373, 0.03, 31.39, true), ("no long frame", 0, 0.373, 0.03, 31.39, false), ("one that is over as he begins", 120.54, 0.52, 0.03, 31.39, false),
                ("further than they circle in it", 120.54, 0.373, 0.0, 33.0, false), ("a frame too short for that", 60, 0.373, 0.03, 31.39, false),
            })
            {
                var s = new Session(0);
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                foreach (var (side, at, dropX, dropY) in new[] { (s.Host, 50.986, -0.66, 29.91), (s.Guest, 51.050, x, y) })
                {
                    side.Add(New(at - 0.498, "atk", "5412", "-", "IceBossWaterBomb", "-2.77", "30.87"));
                    side.Add(New(at, "cos", "3425", "WaterDropEmitter", Session.N(dropX), Session.N(dropY), "1.00", "90", "4-4-4-4", "Effect"));
                    foreach (var (n, bx, by) in new[] { (0, 4.68, 36.28), (1, 7.28, 31.78), (2, 2.08, 31.78) })
                        side.Add(New(at, "atk", (5415 + n).ToString(), "-", "WaterBomb", Session.N(bx), Session.N(by)));
                }
                if (frameMs > 0) s.Guest.Add(New(51.050 - before, "feel", "-", "hitchMs", Session.N(frameMs)));
                foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
                var found = Found(s, "cos").Where(text => text.Contains("WaterDropEmitter")).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // ground-aims 2026-12-31_22-10-11, 200.6 s: the test put both wizards elsewhere, and 15 ms later a barrage struck both. The guest heard of the blows before it heard of the new places.
        [Test]
        private static void ABlowRightAfterTheTestPutTheWizardsShowsWhereEachStillStands()
        {
            foreach (var (what, says, putMs, number, there, aside, clean) in new[]
            {
                ("as recorded", true, 15, "513", false, 0.0, true), ("the test does not say it", false, 15, "513", false, 0.0, false), ("put long before", true, 400, "513", false, 0.0, false),
                ("another blow on the guest", true, 15, "519", false, 0.0, false), ("the guest's wizard is there already", true, 15, "513", true, 0.0, false), ("a mark beside the guest's wizard", true, 15, "513", false, 3.0, false),
            })
            {
                var s = new Session(0);
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                foreach (var (slot, nr, fromX, fromY, toX, markX, markY, atX, atY) in new[] { ("0", "513", -1.31, 29.82, -1.0, -0.96, 34.06, -1.28, 30.84), ("1", "514", 1.60, 29.67, 1.0, 0.85, 34.72, 1.48, 31.14) })
                {
                    if (says) s.Host.Add(New(50.746 - putMs / 1000.0, "apart", "wizard", slot, "1", Session.N(fromX), Session.N(fromY), Session.N(toX), "34.00"));
                    s.Host.Add(New(50.746, "blow", slot, nr, "stuns"));
                    s.Host.Add(New(50.746, "cos", "400" + slot, "HitSparkEmitter", Session.N(markX), Session.N(markY), "4.00", "90", "3-0-0-4", "Effect"));
                    s.Guest.Add(New(50.756, "blow", slot, nr == "513" ? number : nr, "stuns"));
                    s.Guest.Add(New(50.756, "cos", "401" + slot, "HitSparkEmitter", Session.N(atX + aside), Session.N(atY), "4.00", "90", "3-0-0-4", "Effect"));
                    s.Guest.Add(New(50.757, "wiz", slot, Session.N(there ? toX : fromX), there ? "34.00" : Session.N(slot == "0" ? 29.79 : 30.10), "100", "Hurt", "2", "HurtDown"));
                }
                foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
                var found = Found(s, "cos").Where(text => text.Contains("HitSparkEmitter")).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }
    }
}

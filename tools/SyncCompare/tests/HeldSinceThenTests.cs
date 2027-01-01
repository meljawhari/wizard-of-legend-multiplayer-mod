// HeldSinceThen.cs, and a strike of an enemy that the host's word takes back after a long frame. The numbers are those of attack-meets-3 and -4 of 30 December.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class HeldSinceThenTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static Ev Pic(double ends, string clip, string from, string to, int ms, int real, int whole) =>
            New(ends, "pic", "e900", clip, from, to, ms.ToString(), real.ToString(), "0.00", whole.ToString());

        private static void Boss(List<Ev> side, string prefab, params (double T, string State)[] states)
        {
            side.Add(New(45, "esp", "900", prefab, "100.00", "100.00"));
            foreach (var (t, state) in states) side.Add(New(t, "est", "900", state));
        }

        private static void Check(string what, bool clean, Session s, string kind)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == kind).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
        }

        // 363.9 s: he was hit out of his grab, whose news the test had held back, 366 ms later than on the host.
        [Test]
        private static void APictureAfterAHeldStateBeginsAnewAsLate()
        {
            foreach (var (what, held, grab, hurt, again, clean) in new[]
            {
                ("as recorded", "Grab", 50.366, 51.765, false, true), ("he made that grab before", "Grab", 50.366, 51.765, true, true), ("nothing was held", "", 50.366, 51.765, false, false),
                ("another state was held", "Dash", 50.366, 51.765, false, false), ("only the blow is late", "Grab", 50.02, 51.765, false, false),
            })
            {
                var s = new Session(0);
                foreach (var (side, from, struck) in new[] { (s.Host, 50.0, 51.4), (s.Guest, grab, hurt) })
                {
                    Boss(side, "FinalBoss", (from - 1.5, "Hurt"), (from, "Grab"), (struck, "Hurt"), (struck + 1.55, "Idle"));
                    int first = (int)Math.Round((struck + 0.012 - from + 1.5) * 1000);
                    side.Add(Pic(struck + 0.012, "Hurt", "0.00", "8.80", first - 15, first, 333));
                    side.Add(Pic(struck + 1.565, "Hurt", "0.00", "4.62", 1540, 1553, 333));
                    if (!again) continue;
                    // An earlier round, at the same time on both, in which the picture began again as long after its state.
                    foreach (var (t, state) in new[] { (45.3, "Hurt"), (45.8, "Grab"), (46.0, "Hurt") }) side.Add(New(t, "est", "900", state));
                    side.Add(Pic(46.012, "Hurt", "0.00", "2.10", 700, 700, 333));
                    side.Add(Pic(47.012, "Hurt", "0.00", "3.00", 1000, 1000, 333));
                }
                s.Guest.Add(New(49.97, "apart", "news", "0", "1"));
                if (held != "") s.Guest.Add(New(50.1, "held", "900", held));
                s.Guest.Add(New(50.366, "apart", "news", "0", "0"));
                Check(what, clean, s, "pic");
            }
        }

        // last-shots-2+fps120 2026-12-31_20-20-45, 324.6 s. The copy leapt 403 ms late and was stunned after 627 ms, as it had thrown; the host's leapt for 626 ms and struck.
        [Test]
        private static void AStrikeBehindALeapThatTheTestHeldBack()
        {
            const string Leap = "ThunderLancerThunderJavelin";
            foreach (var (what, held, leaps, stunned, struck, owner, clean) in new[]
            {
                ("as recorded", Leap, 50.403, 51.030, 0.713, "e900", true), ("nothing was held", "", 50.403, 51.030, 0.713, "e900", false), ("another state was held", "Chase", 50.403, 51.030, 0.713, "e900", false),
                ("the copy had time to strike", Leap, 50.403, 51.100, 0.713, "e900", false), ("the host's strike lasted", Leap, 50.403, 51.030, 0.900, "e900", false), ("nobody's", Leap, 50.403, 51.030, 0.713, "-", false),
            })
            {
                var s = new Session(0);
                Boss(s.Host, "ThunderLancer", (49, "Chase"), (50, Leap), (50.626, "Attack"), (50 + struck, "Hurt"), (51.5, "Dead"));
                Boss(s.Guest, "ThunderLancer", (49.03, "Chase"), (leaps, Leap), (stunned, "Hurt"), (51.52, "Dead"));
                if (held != "") s.Guest.Add(New(50.058, "held", "900", held));
                s.Host.Add(New(50.7125, "atk", "210", owner, "ThunderLancerAttack", "99.63", "101.13"));
                Check(what, clean, s, "atk");
            }
        }

        // 233.5 s: the bats had come, and a frame of 87 ms of the host went on into the picture after that.
        [Test]
        private static void APictureThatTheOneBeforeItFlowsInto()
        {
            foreach (var (what, before, end, frame, from, clean) in new[]
            {
                ("as recorded", "BatSpawn", "0.99", 87.23, "0.24", true), ("no long frame", "BatSpawn", "0.99", 17.0, "0.24", false), ("further than that frame", "BatSpawn", "0.99", 87.23, "0.40", false),
                ("the picture before it was broken off", "BatSpawn", "0.60", 87.23, "0.24", false), ("another picture before it", "Taunt", "0.99", 87.23, "0.24", false),
            })
            {
                var s = new Session(0);
                Boss(s.Host, "LightningBoss", (49.55, "Strike"), (51, "Idle"));
                Boss(s.Guest, "LightningBoss", (49.659, "Strike"), (51.02, "Idle"));
                if (frame > 50) s.Host.Add(New(50, "feel", "-", "hitchMs", Session.N(frame)));
                s.Host.Add(Pic(50, before, "0.00", end, 348, 431, 350));
                s.Host.Add(Pic(50.4, "BatIdle", from, "1.33", 383, 400, 350));
                s.Guest.Add(Pic(50.04, "BatSpawn", "0.00", end, 348, 362, 350));
                s.Guest.Add(Pic(50.44, "BatIdle", "0.04", "1.13", 383, 400, 350));
                Check(what, clean, s, "pic");
            }
        }

        // moments-random 2026-12-31_01-53-58, 134.6 s: a water minion's Attack had 35 ms left in a frame of 139 ms of the host.
        [Test]
        private static void AHelpersPictureThatTheOneBeforeItFlowsInto()
        {
            foreach (var (what, end, frame, from, clean) in new[]
            {
                ("as recorded", "0.92", 139.06, "0.23", true), ("no long frame", "0.92", 17.0, "0.23", false), ("further than that frame", "0.92", 139.06, "0.40", false), ("a frame that is too short", "0.92", 60.0, "0.23", false),
            })
            {
                var s = new Session(0);
                // The game writes at the end of the silence, and the row and the picture come 28 ms later, in the same frame.
                s.Host.RemoveAll(e => e.T > Session.T0 + 49842 && e.T < Session.T0 + 50000);
                s.Host.Add(New(49.842, "est", "900", "Idle"));
                s.Host.Add(New(49.972, "est", "900", "Chase"));
                if (frame > 50) s.Host.Add(New(50, "feel", "-", "hitchMs", Session.N(frame)));
                foreach (var (side, late, ended, begins, to, real) in new[] { (s.Host, 0.0, end, from, "1.24", 552), (s.Guest, -0.043, "0.99", "0.03", "1.04", 445) })
                {
                    side.Add(New(50 + late, "pic", "h16403", "Attack", "0.00", ended, "420", real.ToString(), "1.00", "433"));
                    side.Add(New(50.454 + late, "pic", "h16403", "Idle", begins, to, "454", "454", "1.00", "450"));
                }
                Check(what, clean, s, "pic");
            }
        }

        // 372.6 s: his armour goes off and on in one frame of the host.
        [Test]
        private static void ArmourThatIsOffForPartOfAFrame()
        {
            foreach (var (what, effect, x, idle, ready, heard, clean) in new[]
            {
                ("as recorded", "ArmorDissipateEffect", "100.00", 50.0, 50.0, "Ready", true), ("it stayed off", "ArmorDissipateEffect", "100.00", 50.0, 50.6, "Ready", false),
                ("the guest saw him rest", "ArmorDissipateEffect", "100.00", 50.0, 50.0, "Idle", false), ("somebody else's", "ArmorDissipateEffect", "109.00", 50.0, 50.0, "Ready", false),
                ("another effect", "StunEffect", "100.00", 50.0, 50.0, "Ready", false),
            })
            {
                var s = new Session(0);
                Boss(s.Host, "FinalBoss", (49.85, "Dash"), (idle, "Idle"), (ready, "Ready"));
                Boss(s.Guest, "FinalBoss", (50.02, "Dash"), (50.17, heard));
                s.Host.Add(New(49.95, "ene", "900", "100.00", "100.00", "490", "Dash", "2", "DashRight"));
                s.Host.Add(New(idle, "cos", "901", effect, x, "100.00", "2.00", "60", "4-4-2-2", "Trail"));
                Check(what, clean, s, "cos");
            }
        }

        // attack-meets-3, 203.5 s: made at the end of a frame of 115 ms and gone in the next one, "after 0.00 s".
        [Test]
        private static void ATrapThatTheHostsWordTakesBackAfterALongFrame()
        {
            foreach (var (what, word, x, y, made, clean) in new[]
            {
                ("as recorded", "WindArcherWindTrap", "0.80", "-4.23", 49.983, true), ("nothing took it back", "", "0.80", "-4.23", 49.983, false), ("another one", "WindArcherWindTrap", "-0.80", "-4.23", 49.983, false),
                ("it was there for longer", "WindArcherWindTrap", "0.80", "-4.23", 49.8, false),
            })
            {
                var s = new Session(0);
                s.Guest.Add(New(made, "atk", "106", "-", "WindArcherWindTrap", "0.80", "-4.23"));
                s.Guest.Add(New(49.999, "feel", "-", "hitchMs", "114.79"));
                if (word != "") s.Guest.Add(New(50, "gone", "-", "VortexTrap", word, "0.00", "1", x, y));
                Check(what, clean, s, "atk");
            }
        }
    }
}

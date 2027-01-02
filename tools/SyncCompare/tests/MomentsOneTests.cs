// What was left of moments-1 2026-12-30_20-57-11: a shot in a frame of the host that the test had made long, and a dash that ended in a pit.
using System;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class MomentsOneTests
    {
        private const double At = 90;
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static void Check(string what, string kind, bool clean, Session s)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == kind).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
        }

        [Test]
        private static void TheSplashOfAShotThatTheHostsFlewPast()
        {
            foreach (var (what, frame, ends, cast, hostHit, clean) in new[]
            {
                ("as recorded", 275, 0.27, "UseWaterBall", false, true), ("no long frame", 0, 0.27, "UseWaterBall", false, false), ("a frame that was over before", 275, -0.1, "UseWaterBall", false, false),
                ("a frame that began later", 275, 0.6, "UseWaterBall", false, false), ("another cast there", 275, 0.27, "UseFrostFan", false, false), ("the host's struck it", 275, 0.27, "UseWaterBall", true, false),
            })
            {
                var s = new Session();
                s.Host.Add(New(At - 1.06, "atk", "925", "w0", cast, "46.00", "45.00"));
                s.Guest.Add(New(At - 1.06, "atk", "925", "w0", "UseWaterBall", "46.00", "45.00"));
                s.Guest.Add(New(At, "hit", "e777", "10", "0", "w0"));
                s.Guest.Add(New(At, "cos", "91", "WaterHitEffect", "46.00", "50.00", "3.00", "90", "4-4-4-3", "Effect"));
                s.Guest.Add(New(At + 0.001, "went", "a925", "46.00", "49.00"));
                if (hostHit) s.Host.Add(New(At + 0.3, "hit", "e777", "10", "0", "w0"));
                if (frame > 0) s.Host.Add(New(At + ends, "feel", "-", "hitchMs", frame.ToString()));
                Check(what, "cos", clean, s);
            }
        }

        // moments-1 2026-12-31_17-47-50, 312.9 s: the third strike of the same pass, 0.12 s after the flight had ended at the first.
        [Test]
        private static void TheNextStrikeOfAShotThatTheHostsFlewPast()
        {
            foreach (var (what, frame, ends, flightEnded, hostHit, clean) in new[]
            {
                ("as recorded", 259, 0.126, -0.114, false, true), ("no long frame", 0, 0.126, -0.114, false, false), ("the frame was over before", 259, -0.02, -0.114, false, false),
                ("the flight ended long before that frame", 259, 0.126, -0.5, false, false), ("it flew on", 259, 0.126, 0.6, false, false), ("the host's struck it", 259, 0.126, -0.114, true, false),
            })
            {
                var s = new Session();
                s.Host.Add(New(At - 1.14, "atk", "683", "w2", "UseWaterBall", "0.00", "37.90"));
                s.Guest.Add(New(At - 1.14, "atk", "699", "w2", "UseWaterBall", "0.00", "37.90"));
                s.Guest.Add(New(At + flightEnded, "went", "a699", "0.00", "39.15"));
                s.Guest.Add(New(At, "hit", "e777", "10", "0", "w2"));
                s.Guest.Add(New(At, "cos", "91", "WaterHitEffect", "0.00", "40.40", "3.00", "90", "4-4-4-3", "Effect"));
                if (hostHit) s.Host.Add(New(At + 0.13, "hit", "e777", "10", "0", "w2"));
                if (frame > 0) s.Host.Add(New(At + ends, "feel", "-", "hitchMs", frame.ToString()));
                Check(what, "cos", clean, s);
            }
        }

        // moments-1 2026-12-31_21-08-17, 42.8 s, on the screen of the guest whose wizard it was not.
        [Test]
        private static void TheCrackUnderAStompThatWasTakenBack()
        {
            foreach (var (what, x, later, goneAfter, byItself, whose, clean) in new[]
            {
                ("as recorded", "-0.63", 0.0, 0.006, false, "w0", true), ("the stomp stayed", "-0.63", 0.0, 0.0, false, "w0", false), ("it ended by itself", "-0.63", 0.0, 0.006, true, "w0", false),
                ("beside the stomp", "-0.23", 0.0, 0.006, false, "w0", false), ("a third of a second after it", "-0.63", 0.3, 0.006, false, "w0", false), ("another one's was taken back", "-0.63", 0.0, 0.006, false, "w1", false),
            })
            {
                var s = new Session();
                s.Guest.Add(New(At - 0.015, "atk", "925", "w0", "UseDragonStomp", "-0.63", "37.75"));
                s.Guest.Add(New(At - 0.001, "again", "1", "w0", "UseDragonStomp", "-0.63", "39.25", "1"));
                s.Guest.Add(New(At + later, "cos", "91", "FloorCrackEmitter", x, "39.25", "3.00", "90", "4-4-4-4", "Shadow"));
                if (goneAfter > 0) s.Guest.Add(New(At + goneAfter, "gone", whose, "DragonStomp", "UseDragonStomp", "0.01", byItself ? "0" : "1"));
                Check(what, "cos", clean, s);
            }
        }

        // The same run, 325.0 s: the test takes the arcana of an Earth Minion that is falling on its enemy.
        [Test]
        private static void AMinionThatCrumblesInItsFall()
        {
            foreach (var (what, fellThere, fellHere, atY, atX, dies, who, clean) in new[]
            {
                ("as recorded", 0.221, 0.145, "44.08", "-0.78", true, "e777", true), ("the other guest", 0.221, 0.177, "43.57", "-0.78", true, "e777", true),
                ("the lower one fell for less", 0.145, 0.221, "44.08", "-0.78", true, "e777", false), ("it did not die", 0.221, 0.145, "44.08", "-0.78", false, "e777", false),
                ("another one leapt", 0.221, 0.145, "44.08", "-0.78", true, "e778", false), ("above its leap", 0.221, 0.145, "45.60", "-0.78", true, "e777", false),
                ("beside the column", 0.221, 0.145, "44.08", "1.40", true, "e777", false), ("it leapt long before", 0.221, 0.6, "44.08", "-0.78", true, "e777", false),
            })
            {
                var s = new Session();
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                Fall(s.Host, fellThere, "-0.79", "42.05", true, "e777");
                Fall(s.Guest, fellHere, atX, atY, dies, who);
                Check(what, "cos", clean, s);
            }

            static void Fall(System.Collections.Generic.List<Ev> side, double fell, string x, string y, bool dies, string who)
            {
                side.Add(New(At - fell, "cos", "90", "RockFormEffect", "-0.64", "44.04", "1.00", "90", "4-4-4-4", "Effect", who, "0.00", "4.48"));
                side.Add(New(At - 1, "hst", "h777", "Attack"));
                side.Add(New(At, "cos", "91", "RockDebrisEmitter", x, y, "0.70", "-90", "4-4-4-4", "Actor"));
                if (dies) side.Add(New(At + 0.014, "hst", "h777", "Dead"));
            }
        }

        [Test]
        private static void TheDustOfAnOwnDashUntilTheFallWasTold()
        {
            foreach (var (what, hostDashed, told, slot, state, clean) in new[]
            {
                ("as recorded", 0.008, 0.095, "1", "Fall", true), ("the host's dashed for a while", 0.08, 0.095, "1", "Fall", false), ("told much later", 0.008, 0.3, "1", "Fall", false),
                ("a friend's", 0.008, 0.095, "0", "Fall", false), ("it was struck, and did not fall", 0.008, 0.095, "1", "Hurt", false),
            })
            {
                var s = new Session();
                s.Host.Add(New(At, "wst", slot, "VinePullDash", "VinePullDash"));
                s.Host.Add(New(At + hostDashed, "wst", slot, state, "-"));
                s.Guest.Add(New(At - 0.08, "wst", slot, "VinePullDash", "VinePullDash"));
                s.Guest.Add(New(At + hostDashed + told - 0.034, "wst", slot, "PlayerSlide", "-"));
                s.Guest.Add(New(At + hostDashed + told - 0.02, "cos", "91", "DustEmitter", "46.00", "50.00", "-", "-", "-", "-"));
                s.Guest.Add(New(At + hostDashed + told, "wst", slot, state, "-"));
                Check(what, "cos", clean, s);
            }
        }

        // dash-ball 2027-01-02_00-27-58, 17.0 s: a line with 200 ms, and the own dash was over before the word of the fall.
        [Test]
        private static void TheOwnBallThatWasLetGoBeforeTheWord()
        {
            foreach (var (what, hostDashed, told, slot, cast, ends, toldOf, off, letGoMs, clean) in new[]
            {
                ("as recorded", 0.015, 0.14, "1", "WaterDash", "Fall", "Fall", 5.06, 1, true), ("ice", 0.018, 0.14, "1", "WaterDash", "Frozen", "Frozen", 5.06, 1, true),
                ("at 120 pictures the call took most of one", 0.022, 0.1, "1", "WaterDash", "Fall", "Fall", 2.82, 6, true), ("all in one millisecond on the host", 0.001, 0.14, "1", "WaterDash", "Fall", "Fall", 5.06, 1, true), ("it came pictures after the dash", 0.015, 0.14, "1", "WaterDash", "Fall", "Fall", 5.06, 60, false),
                ("the host's dashed as long", 0.14, 0.14, "1", "WaterDash", "Fall", "Fall", 5.06, 1, false), ("told much later", 0.015, 0.4, "1", "WaterDash", "Fall", "Fall", 5.06, 1, false),
                ("a friend's", 0.015, 0.14, "0", "WaterDash", "Fall", "Fall", 5.06, 1, false), ("nothing was told", 0.015, 0.14, "1", "WaterDash", "Fall", "Idle", 5.06, 1, false),
                ("another dash", 0.015, 0.14, "1", "FireDash", "Fall", "Fall", 5.06, 1, false), ("its own end on the host", 0.015, 0.14, "1", "WaterDash", "PlayerSlide", "Fall", 5.06, 1, false),
                ("further than a dash goes", 0.015, 0.14, "1", "WaterDash", "Fall", "Fall", 8.0, 1, false),
            })
            {
                var s = new Session();
                const double Began = -0.14; // on its own screen
                if (letGoMs == 6) foreach (var side in new[] { s.Host, s.Guest }) foreach (var picture in side.Where(e => e.Kind == "feel" && e.F[0] == "frameMs")) picture.F = new[] { "frameMs", "9.05" };
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "wst" && e.Key == slot && Math.Abs(e.T - Session.T0 - At * 1000) <= 1000);
                s.Host.Add(New(At, "wst", slot, cast, cast));
                s.Host.Add(New(At + 0.001, "atk", "921", "w" + slot, cast, "46.00", "50.00"));
                s.Host.Add(New(At + hostDashed, "wst", slot, ends, "-"));
                s.Host.Add(New(At + hostDashed + 0.001, "atk", "922", "w" + slot, cast, "46.00", "50.00"));
                s.Guest.Add(New(At + Began, "wst", slot, cast, cast));
                s.Guest.Add(New(At + Began + 0.001, "atk", "921", "w" + slot, cast, "46.00", "50.00"));
                s.Guest.Add(New(At + Began + 0.14, "wst", slot, "PlayerSlide", "-"));
                s.Guest.Add(New(At + Began + 0.14 + letGoMs / 1000.0, "atk", "922", "w" + slot, cast, Session.N(46 + off), "50.00"));
                s.Guest.Add(New(At + hostDashed + told, "wst", slot, toldOf, "-"));
                Check(what, "atk", clean, s);
            }
        }

        // moments-2 2027-01-01_01-30-41, 213.0 s: the own lunge was over and slid for 32 ms until the blow; the host's was struck 16 ms before its lunge would have been over.
        [Test]
        private static void TheDustOfAnOwnSlideBeforeTheBlow()
        {
            foreach (var (what, struckAfter, slot, ends, cast, off, hostSlid, clean) in new[]
            {
                ("as recorded", 0.350, "1", "Hurt", "FreezingLunge", 0.0, false, true), ("the host's had run longer than that", 0.450, "1", "Hurt", "FreezingLunge", 0.0, false, false),
                ("a friend's", 0.350, "0", "Hurt", "FreezingLunge", 0.0, false, false), ("no blow ended the slide", 0.350, "1", "Idle", "FreezingLunge", 0.0, false, false),
                ("another cast there", 0.350, "1", "Hurt", "UseFrostFan", 0.0, false, false), ("far from the wizard", 0.350, "1", "Hurt", "FreezingLunge", 3.0, false, false),
                ("the host's slid too, without dust", 0.350, "1", "Hurt", "FreezingLunge", 0.0, true, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "wiz" && e.Key == slot && Math.Abs(e.T - Session.T0 - At * 1000) <= 2000);
                    for (double t = -1.95; t < 2; t += 0.1) side.Add(New(At + t, "wiz", slot, "0.00", "43.57", "500", "Idle", "0", "IdleUp"));
                }
                s.Host.Add(New(At, "wst", slot, cast, cast));
                if (hostSlid) s.Host.Add(New(At + struckAfter - 0.02, "wst", slot, "PlayerSlide", "-"));
                s.Host.Add(New(At + struckAfter, "wst", slot, ends, "-"));
                s.Guest.Add(New(At - 0.039, "wst", slot, "FreezingLunge", "FreezingLunge"));
                s.Guest.Add(New(At + 0.327, "wst", slot, "PlayerSlide", "-"));
                s.Guest.Add(New(At + 0.342, "cos", "91", "DustEmitter", "0.00", Session.N(43.57 + off), "-", "-", "-", "-"));
                s.Guest.Add(New(At + 0.359, "wst", slot, ends, "-"));
                Check(what, "cos", clean, s);
            }
        }

        // moments-random-fight 2026-12-31_02-17-51, 134.8 s: the portal of a Chaos Dash that its player began 19 ms before the news of the death.
        [Test]
        private static void ThePortalOfAnOwnDashUntilTheDeathWasTold()
        {
            foreach (var (what, dashedMs, hostDashed, slot, ends, off, clean) in new[]
            {
                ("as recorded", 19, false, "1", "Dead", 0.5, true), ("the host's dashed too", 19, true, "1", "Dead", 0.5, false), ("it dashed for longer", 250, false, "1", "Dead", 0.5, false),
                ("a friend's", 19, false, "0", "Dead", 0.5, false), ("it was struck, and did not die", 19, false, "1", "Hurt", 0.5, false), ("far from the wizard", 19, false, "1", "Dead", 9, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "wiz" && e.Key == slot && e.T >= Session.T0 + At * 1000 - 2000 && e.T <= Session.T0 + At * 1000 + 2000);
                    for (double t = -1.95; t < 2; t += 0.1) side.Add(New(At + t, "wiz", slot, "-1.48", "39.44", "0", "Dead", "1", "DeadDown"));
                    side.Add(New(At, "wst", slot, ends, "-"));
                    if (side == s.Guest || hostDashed) side.Add(New(At - dashedMs / 1000.0, "wst", slot, "ChaosDash", "ChaosDash"));
                }
                double shown = At - dashedMs / 1000.0 + 0.001;
                Ev Effect(string name) => New(shown, "cos", "2658", name, "-1.48", Session.N(39.44 + off), "1.00", "151", "4-4-4-4", "Actor");
                var portal = new Session();
                portal.Host.Clear();
                portal.Host.AddRange(s.Host);
                portal.Guest.Clear();
                portal.Guest.AddRange(s.Guest);
                s.Guest.Add(Effect("DashDust"));
                Check(what + ", its particles", "cos", clean, s);
                portal.Guest.Add(Effect("ChaosPortal"));
                Check(what + ", a portal that stays", "cos", false, portal);
                portal.Guest.Add(New(At, "wipe", "w1", "ChaosPortal", "-1.48", Session.N(39.44 + off), Session.N(At - shown)));
                Check(what + ", a portal that went with the word", "cos", true, portal);
            }
        }

        [Test]
        private static void ALeapUntilTheDeathInTheHostsLongFrameWasTold()
        {
            foreach (var (what, lived, frame, told, further, lies, state, clean) in new[]
            {
                ("as recorded, and further than there", 0.005, 200, 0.182, 5.0, 0.0, "UseFlameLeap", true), ("the host's leapt for a while", 0.12, 200, 0.182, 5.0, 0.0, "UseFlameLeap", false),
                ("no long frame", 0.005, 0, 0.182, 5.0, 0.0, "UseFlameLeap", false), ("told much later than that frame", 0.005, 200, 0.45, 5.0, 0.0, "UseFlameLeap", false),
                ("further than a leap", 0.005, 200, 0.182, 14.0, 0.0, "UseFlameLeap", false), ("it lies elsewhere", 0.005, 200, 0.182, 5.0, 2.6, "UseFlameLeap", false),
                ("another cast there", 0.005, 200, 0.182, 5.0, 0.0, "UseWaterBall", false),
            })
                foreach (string slot in new[] { "1", "2" }) // its own player's screen, and a friend's
                {
                    var s = new Session();
                    foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Key == slot && e.Kind is ("wiz" or "wst")); // those that every session has
                    double died = At + lived, heard = died + told;
                    s.Host.Add(New(At, "wst", slot, state, state));
                    s.Host.Add(New(died, "wst", slot, "Dead", "-"));
                    if (frame > 0) s.Host.Add(New(died + 0.2, "feel", "-", "hitchMs", frame + ".00"));
                    s.Guest.Add(New(At - 0.03, "wst", slot, "UseFlameLeap", "UseFlameLeap"));
                    s.Guest.Add(New(heard, "wst", slot, "Dead", "-"));
                    for (double t = At - 3; t < At + 3; t += 0.05)
                    {
                        s.Host.Add(New(t, "wiz", slot, "0.00", "38.00", t < died ? "500" : "0", t < At ? "Idle" : t < died ? state : "Dead", "1", "JumpUp"));
                        double y = t < At ? 0 : t < heard ? further * (t - At) / (heard - At) : lies;
                        s.Guest.Add(New(t, "wiz", slot, "0.00", Session.N(38 + y), t < heard ? "500" : "0", t < At - 0.03 ? "Idle" : t < heard ? "UseFlameLeap" : "Dead", "1", "JumpUp"));
                    }
                    Check(what + ", slot " + slot, "wiz", clean, s);
                }
        }
    }
}

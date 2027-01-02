using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // The rules of ShortSteps.cs: each case as it was recorded on 29 and 30 December 2026, and beside it those that stay faults.
    internal static class ShortStepsTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };
        private static Ev Long(double end, double ms) => New(end, "feel", "-", ms > 50 ? "hitchMs" : "slowMs", Session.N(ms));

        private static void Check(string what, bool clean, Session s, string rule, string kind)
        {
            foreach (var list in new[] { s.Host, s.Guest })
            {
                var sorted = list.OrderBy(e => e.T).ToList();
                list.Clear();
                list.AddRange(sorted);
            }
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == kind).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: {rule} counted, of {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
        }

        private static void Steps(List<Ev> side, string slot, params (double At, string State)[] states)
        {
            side.RemoveAll(e => e.Kind == "wst" && e.Key == slot && e.T >= Session.T0 + 49000 && e.T < Session.T0 + 52000);
            foreach (var (at, state) in states) side.Add(New(at, "wst", slot, state, "-"));
        }

        private static void Enemy(List<Ev> side, params (double At, string State)[] states)
        {
            side.Add(New(48, "esp", "900", "Ghoul", "1.00", "2.00"));
            side.Add(New(48.5, "est", "900", "Stand"));
            foreach (var (at, state) in states) side.Add(New(at, "est", "900", state));
            for (double t = 48.1; t < 56; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", states.LastOrDefault(x => x.At <= t).State ?? "Stand"));
        }

        // playthrough 2026-12-29_20-57-30, 364.6 s
        [Test]
        private static void ARunThatTheGuestLeftOutBehindItsLongFrame()
        {
            foreach (var (what, frame, next, clean) in new[]
            {
                ("as recorded", 107.0, 50.634, true), ("no long frame", 20.0, 50.634, false), ("a frame that explains half of it", 55.0, 50.634, false), ("the next cast is late as well", 107.0, 50.78, false),
            })
            {
                var s = new Session();
                Steps(s.Host, "0", (50, "ShootFireArc"), (50.489, "Run"), (50.604, "WindSlashBasic"), (51.4, "Idle"));
                Steps(s.Guest, "0", (50.128, "ShootFireArc"), (next, "WindSlashBasic"), (51.42, "Idle"));
                s.Guest.Add(Long(50.126, frame));
                s.Guest.Add(Long(50.241, 36.75));
                Check(what, clean, s, "BehindByItsLongFrames", "wst");
            }
        }

        // clear-view-versus-4p 2027-01-02_02-21-00, 72.1 s
        [Test]
        private static void AFireBeamWhosePictureBeganOnceMoreOnTheCopy()
        {
            foreach (var (what, began, round, clip, length, next, clean) in new[]
            {
                ("as recorded", 50.553, 88, "PBAoEDown", 358, 50.910, true), ("its picture was not played again", 50.553, 0, "PBAoEDown", 358, 50.910, false),
                ("another picture", 50.553, 88, "GroundSlamDown", 358, 50.910, false), ("more than a round later", 50.653, 88, "PBAoEDown", 358, 51.010, false),
                ("a longer one", 50.479, 88, "PBAoEDown", 432, 50.910, false), ("the next cast is late as well", 50.553, 88, "PBAoEDown", 448, 51.000, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "pic" && e.Key == "w0");
                Steps(s.Host, "0", (50, "UseFireBeam"), (50.842, "Idle"), (50.906, "WindSlashBasic"), (51.4, "Idle"));
                Steps(s.Guest, "0", (50.002, "UseFireBeam"), (next, "WindSlashBasic"), (51.41, "Idle"));
                Round(s.Host, 50.479, 93, "PBAoEDown");
                Round(s.Host, 50.843, 364, "PBAoEDown");
                if (round > 0) Round(s.Guest, began, round, clip);
                Round(s.Guest, began + length / 1000.0, length, clip);
                Check(what, clean, s, "PassedOver", "wst");
            }

            static void Round(List<Ev> side, double ended, int ms, string clip) => side.Add(New(ended, "pic", "w0", clip, "0.30", "1.00", ms.ToString(), ms.ToString(), "0.00", "500"));
        }

        // at-rest-1 2026-12-30_21-53-36, 20.2 s: the host's game stood still in the frame in which its dash began.
        [Test]
        private static void ADashThatBeganInAStandOfItsOwnScreen()
        {
            foreach (bool onHost in new[] { true, false })
                foreach (var (what, ended, frame, there, step, own, clean) in new[]
                {
                    ("as recorded", 50.632, 602.0, 50.626, "ChaosCloneDash", true, true), ("no stand", 50.632, 20.0, 50.626, "ChaosCloneDash", true, false),
                    ("the stand was over before it began", 49.9, 602.0, 50.626, "ChaosCloneDash", true, false), ("the stand began after it", 50.8, 602.0, 50.626, "ChaosCloneDash", true, false),
                    ("later than the stand explains", 50.632, 602.0, 51.15, "ChaosCloneDash", true, false), ("a stun", 50.632, 602.0, 50.626, "Frozen", true, false),
                    ("a cast of the other player's wizard", 50.632, 602.0, 50.626, "ChaosCloneDash", false, false),
                })
                {
                    var s = new Session();
                    // The wizard of the screen whose word was late: the host's, or the guest's own.
                    string slot = onHost == own ? "0" : "1";
                    Steps(onHost ? s.Host : s.Guest, slot, (50, step), (51.6, "Idle"));
                    Steps(onHost ? s.Guest : s.Host, slot, (there, step), (51.62, "Idle"));
                    (onHost ? s.Host : s.Guest).Add(Long(ended, frame));
                    Check($"{what}, {(onHost ? "host" : "guest")}", clean, s, "BegunInAStand", "wst");
                }
        }

        // attack-meets-1 2026-12-31_02-33-36, 20.5 s: the host's game stood still before it could tell of the state.
        [Test]
        private static void AStateOfAnEnemyToldAfterAStandOfTheHost()
        {
            foreach (var (what, frame, ended, at, state, before, clean) in new[]
            {
                ("as recorded", 517.9, 50.544, 50.552, "Idle", "Attack", true), ("a blow", 517.9, 50.544, 50.552, "Hurt", "Attack", true),
                ("no long frame", 20.0, 50.544, 50.552, "Idle", "Attack", false), ("later than the next message", 517.9, 50.544, 50.64, "Idle", "Attack", false),
                ("the frame was over before it", 517.9, 49.95, 50.552, "Idle", "Attack", false), ("the frame began after it", 400.0, 50.544, 50.552, "Idle", "Attack", false),
                ("the guest's came before the frame was over", 700.0, 50.7, 50.552, "Idle", "Attack", false),
                ("another state on the guest", 517.9, 50.544, 50.552, "Chase", "Attack", false), ("something else before it on the guest", 517.9, 50.544, 50.552, "Idle", "Dash", false),
            })
            {
                var s = new Session();
                Enemy(s.Host, (49, "Attack"), (50, state == "Hurt" ? "Hurt" : "Idle"), (50.72, "Attack"));
                Enemy(s.Guest, (49.02, before), (at, state), (50.74, "Attack"));
                s.Host.Add(Long(ended, frame));
                Check(what, clean, s, "ToldAfterAStand", "est");
            }
        }

        // The same run, 65.1 s: here the host's was late.
        [Test]
        private static void AStandThatTheHostLeftOutBehindItsLongFrame()
        {
            foreach (var (what, frame, step, then, clean) in new[]
            {
                ("as recorded", 163, "Idle", "Run", true), ("no long frame", 20, "Idle", "Run", false), ("it ran, which only the host can have told", 163, "Run", "Idle", false),
            })
            {
                var s = new Session();
                Steps(s.Guest, "0", (50, "WindSlashBasic"), (50.437, step), (50.499, then), (50.625, step), (50.706, "ShootFireArc"), (51.4, "Idle"));
                Steps(s.Host, "0", (50.122, "WindSlashBasic"), (50.516, then), (50.613, step), (50.68, "ShootFireArc"), (51.4, "Idle"));
                s.Host.Add(Long(50.124, frame));
                Check(what, clean, s, "BehindByItsLongFrames", "wst");
            }
        }

        // playthrough-air 2026-12-29_21-23-36, 222.2 s: the guest showed the chase for one picture.
        [Test]
        private static void AnEnemysChaseWasOverAsTheGuestsLongFramesEnded()
        {
            foreach (var (what, state, frame, clean) in new[] { ("as recorded", "Chase", 153, true), ("no long frame", "Chase", 20, false), ("an attack", "Attack", 153, false) })
            {
                var s = new Session();
                Enemy(s.Host, (50, "Hurt"), (50.289, state), (50.521, "Surround"), (51.2, "Idle"));
                Enemy(s.Guest, (50.028, "Hurt"), (50.555, state), (50.581, "Surround"), (51.24, "Idle"));
                s.Guest.Add(Long(50.048, 30));
                s.Guest.Add(Long(50.231, 57));
                s.Guest.Add(Long(50.554, frame));
                Check(what, clean, s, "BehindByItsLongFrames", "est");
            }
        }

        // soak-versus-4p 2026-12-30_08-25-10, 1490.1 and 332.9 s
        [Test]
        private static void AFriendFreeForAMomentBetweenTwoBlows()
        {
            foreach (var (what, rule, free, frame, blow, clean) in new[]
            {
                ("one picture", "FreeBetweenTwoSendingsOfAWizard", 15, 17, 7, true), ("one that stood a little longer", "FreeBetweenTwoSendingsOfAWizard", 21, 17, 9, true),
                ("that long, but the pictures were short ones", "FreeBetweenTwoSendingsOfAWizard", 21, 8, 9, false), ("longer than one picture", "FreeBetweenTwoSendingsOfAWizard", 27, 17, 9, false),
                ("the next blow came late", "FreeBetweenTwoSendingsOfAWizard", 21, 17, 140, false), ("it cast", "FreeBetweenTwoSendingsOfAWizard", 21, 17, 9, false), ("two pictures", "FreeBetweenTwoSendingsOfAWizard", 34, 17, 7, false),
                ("in long frames", "FreeBetweenLongFrames", 87, 55, 4, true), ("in usual frames", "FreeBetweenLongFrames", 87, 17, 4, false), ("longer than those", "FreeBetweenLongFrames", 160, 55, 4, false),
                ("the blow before in time", "FreeBetweenLongFrames", 86, 55, 4, false),
            })
            {
                var s = new Session();
                double again = 50.217 + free / 1000.0;
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T > Session.T0 + 49000 && e.T < Session.T0 + 52000);
                for (double t = 49.05; t < 52; t += 0.1) { s.Host.Add(New(t, "feel", "-", "frameMs", frame == 8 ? "8.35" : "16.70")); s.Guest.Add(New(t, "feel", "-", "frameMs", "16.70")); }
                Steps(s.Host, "0", (50, "Hurt"), (50.217, what == "it cast" ? "ShockTouchBasic" : "Idle"), (again, "Hurt"), (50.6, "Idle"));
                Steps(s.Guest, "0", (free > 86 ? 50.026 : 49.997, "Hurt"), (again + blow / 1000.0, "Hurt"), (50.61, "Idle"));
                if (free > 50) s.Guest.Add(Long(50.252, 34));
                if (frame > 50) s.Guest.Add(Long(again + 0.031, frame));
                Check(what, clean, s, rule, "wst");
            }
        }

        // versus-match-chaos 2027-01-01_06-04-21, 104.9 s
        [Test]
        private static void AFriendFreeForTwoPicturesOfWhichOneIsTheSending()
        {
            foreach (var (what, free, then, picture, blow, clean) in new[]
            {
                ("as recorded", 33, "Run", "17.20", -4, true), ("it cast", 33, "ShockTouchBasic", "17.20", -4, false), ("three pictures", 50, "Run", "17.20", -4, false), ("one frame too long", 36, "Run", "17.20", -4, false),
                ("the guest drew twice as often", 33, "Run", "8.35", -4, false), ("the next blow came later", 33, "Run", "17.20", 12, false),
            })
            {
                var s = new Session();
                double again = 50.215 + free / 1000.0;
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T > Session.T0 + 49000 && e.T < Session.T0 + 52000);
                for (double t = 49.05; t < 52; t += 0.1) { s.Host.Add(New(t, "feel", "-", "frameMs", "17.10")); s.Guest.Add(New(t, "feel", "-", "frameMs", picture)); }
                Steps(s.Host, "0", (50, "Hurt"), (50.215, "Idle"), (50.232, then), (again, "Hurt"), (50.6, "Idle"));
                Steps(s.Guest, "0", (49.996, "Hurt"), (again + blow / 1000.0, "Hurt"), (50.61, "Idle"));
                Check(what, clean, s, "FreeForOnePictureAfterTheSending", "wst");
            }
        }

        // versus-match-air 2027-01-02_13-26-46, 314.7 s: the host's picture after that came 18 ms later, and the word with it.
        [Test]
        private static void TheWordLeftWithTheHostsNextPicture()
        {
            foreach (var (what, next, state, blow, clean) in new[]
            {
                ("as recorded", 18, "Idle", -3, true), ("the next picture 17 ms later", 17, "Idle", -3, false), ("no picture recorded there", 0, "Idle", -3, false), ("too close to the blow", 27, "Idle", -3, false),
                ("the next blow came later", 18, "Idle", -1, false), ("it cast", 18, "ShockTouchBasic", -3, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.T > Session.T0 + 50200 && e.T < Session.T0 + 50260 || e.Kind == "feel" && e.F[0] == "frameMs" && e.T > Session.T0 + 49000 && e.T < Session.T0 + 52000);
                for (double t = 49.05; t < 52; t += 0.1) foreach (var side in new[] { s.Host, s.Guest }) if (Math.Abs(t - 50.25) > 0.02) side.Add(New(t, "feel", "-", "frameMs", "17.20"));
                if (next > 0) s.Host.Add(New(50.215 + next / 1000.0, "stick", "3", "0.52", "0.86", "17899"));
                Steps(s.Host, "0", (50, "Hurt"), (50.215, state), (50.247, "Hurt"), (50.6, "Idle"));
                Steps(s.Guest, "0", (49.994, "Hurt"), (50.247 + blow / 1000.0, "Hurt"), (50.61, "Idle"));
                Check(what, clean, s, "FreeForOnePictureAfterTheSending", "wst");
            }
        }

        // versus-match-chaos 2027-01-01_07-46-41, 58.9 s
        [Test]
        private static void TheSignOfAStunThatWasOverAsTheNextBlowCame()
        {
            foreach (var (what, free, next, hostFree, x, clean) in new[]
            {
                ("as recorded", 2, "Dead", false, 40.0, true), ("a blow that does not kill", 2, "Hurt", false, 40.0, true), ("free for a picture", 17, "Dead", false, 40.0, false),
                ("nothing struck it", 2, "Run", false, 40.0, false), ("the host's was free too", 2, "Dead", true, 40.0, false), ("over somebody else", 2, "Dead", false, 44.0, false),
            })
            foreach (string kind in new[] { "cos", "snd" })
            {
                var s = new Session();
                const double Over = 50.478;
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind is "feel" or "wiz" && e.T > Session.T0 + 49900 && e.T < Session.T0 + 51000);
                for (double t = 49.95; t < 51; t += 1 / 60.0) { s.Host.Add(New(t, "feel", "-", "frameMs", "16.70")); s.Guest.Add(New(t, "feel", "-", "frameMs", "16.70")); }
                if (hostFree) Steps(s.Host, "1", (50, "Hurt"), (50.46, "Idle"), (50.482, next));
                else Steps(s.Host, "1", (50, "Hurt"), (50.482, next));
                Steps(s.Guest, "1", (50, "Hurt"), (Over, "Idle"), (Over + free / 1000.0, next));
                s.Guest.Add(New(Over, "wiz", "1", "40.00", "20.00", "50", "Idle", "2", "HurtDown"));
                s.Guest.Add(kind == "cos" ? New(Over, "cos", "9001", "StunRecoverEmote", Session.N(x), "22.50", "4.00", "90", "4-4-4-4", "Effect")
                    : New(Over, "snd", "9002", "StunRecover", Session.N(x), "22.50", "1", "0", "0", "-1.00", "1.00"));
                Check($"{what}, {kind}", clean, s, "StunOverAsTheNextBlowCame", kind);
            }
        }

        // versus-match-air 2026-12-29_20-36-03, 234.9 s: the guest is slot 1.
        [Test]
        private static void TheHostsCopyRanUntilThePressCame()
        {
            foreach (var (what, slot, run, cast, clean) in new[]
            {
                ("as recorded", "1", 58, "ShockTouchBasic", true), ("a friend's", "0", 58, "ShockTouchBasic", false), ("far longer than a trip", "1", 320, "ShockTouchBasic", false), ("another cast", "1", 58, "UseEarthAxe", false),
            })
            {
                var s = new Session();
                Steps(s.Host, slot, (50, "Hurt"), (50.22, "Idle"), (50.236, "Run"), (50.236 + run / 1000.0, cast), (50.9, "Idle"));
                Steps(s.Guest, slot, (50.004, "Hurt"), (50.219, "Idle"), (50.235, "ShockTouchBasic"), (50.9, "Idle"));
                Check(what, clean, s, "RanUntilThePressCame", "wst");
            }
        }

        // The same run, 235.1 s: the third stroke of that series, which the blow kept from the host's.
        [Test]
        private static void TheBlowComesBeforeTheLastStrokeOfASeriesThatBeganLate()
        {
            foreach (var (what, slot, second, blow, clean) in new[]
            {
                ("as recorded", "1", 50.352, 50.456, true), ("a friend's", "0", 50.352, 50.456, false), ("later than the first stroke was", "1", 50.38, 50.456, false), ("the host had time for it", "1", 50.352, 50.56, false),
            })
            {
                var s = new Session { TripMs = 7 };
                Steps(s.Host, slot, (50, "Hurt"), (50.179, "Idle"), (50.195, "Run"), (50.253, "ShockTouchBasic"), (second, "ShockTouchBasic"), (blow, "Hurt"), (50.9, "Idle"));
                Steps(s.Guest, slot, (49.999, "Hurt"), (50.178, "Idle"), (50.194, "ShockTouchBasic"), (50.292, "ShockTouchBasic"), (50.398, "ShockTouchBasic"), (blow + 0.005, "Hurt"), (50.9, "Idle"));
                Check(what, clean, s, "CutOffByABlow", "wst");
            }
        }

        // versus-match 2026-12-31_21-37-36, 167.9 to 169.3 s, as recorded: the guest's own wizard among the blows of three others. state: what the host's did for 49 ms before the second blow; the guest's stood for 59 ms.
        [Test]
        private static void AStandNearTheLimitThatTheSameBlowEnded()
        {
            foreach (var (what, state, clean) in new[] { ("as recorded", "Idle", true), ("the host did something else there", "WindSlashBasic", false) })
            {
                var s = new Session { TripMs = 7 };
                Steps(s.Host, "1", (49.968, "Hurt"), (50.000, "Idle"), (50.010, "Run"), (50.167, state), (50.216, "Hurt"), (50.251, "Idle"), (50.261, "Run"), (50.408, "Idle"), (50.540, "Run"), (50.557, "Hurt"), (50.585, "Idle"), (50.594, "Run"), (50.650, "Idle"), (50.676, "Hurt"), (50.711, "Idle"), (50.728, "Run"), (50.919, "Hurt"), (50.952, "Idle"), (50.960, "Run"), (50.994, "UseEarthAxe"), (51.278, "Run"), (51.294, "ShockTouchBasic"), (51.327, "Hurt"), (51.361, "Idle"));
                Steps(s.Guest, "1", (49.970, "Hurt"), (50.003, "Idle"), (50.012, "Run"), (50.159, "Idle"), (50.218, "Hurt"), (50.249, "Idle"), (50.258, "Run"), (50.399, "Idle"), (50.530, "Run"), (50.557, "Hurt"), (50.590, "Idle"), (50.599, "Run"), (50.640, "Idle"), (50.684, "Hurt"), (50.725, "Idle"), (50.733, "Run"), (50.924, "Hurt"), (50.956, "Idle"), (50.964, "Run"), (50.973, "UseEarthAxe"), (51.261, "Run"), (51.277, "ShockTouchBasic"), (51.327, "Hurt"), (51.368, "Idle"));
                Check(what, clean, s, "EndedByTheSameBlow", "wst");
            }
        }

        // last-shots-2 2026-12-31_23-14-15, 417.7 to 418.3 s, as recorded: the guest's game had one frame of 126 ms, in which the host's wizards stood and were struck again.
        [Test]
        private static void AStandAndItsBlowWithinOneLongFrameOfTheGuest()
        {
            foreach (var (what, slot, stood, blow, ended, frame, clean) in new[]
            {
                ("as recorded, a friend", "0", 50.020, 50.061, 50.138, 125.78, true), ("as recorded, the own wizard", "1", 50.027, 50.077, 50.138, 125.78, true),
                ("the guest had a picture of it", "0", 50.020, 50.061, 50.138, 90.0, false), ("no long frame, and long enough to be seen", "0", 49.980, 50.090, 50.138, 17.0, false),
                ("the frame began long after it", "0", 49.980, 50.090, 50.138, 70.0, false),
            })
            {
                var s = new Session { TripMs = 7 };
                double d = slot == "0" ? 0 : 0.008;
                Steps(s.Host, slot, (49.812 + d, "Hurt"), (49.887 + d, "Idle"), (49.945 + d, "Hurt"), (stood, "Idle"), (blow, "Hurt"), (50.202, "Idle"), (50.202, "Hurt"), (50.276, "Idle"), (50.317 + d, "Hurt"), (50.391 + d, "Idle"));
                Steps(s.Guest, slot, (49.813 + d, "Hurt"), (49.886 + d, "Idle"), (49.945 + d, "Hurt"), (50.139, "Hurt"), (50.208, "Hurt"), (50.284, "Idle"), (50.319 + d, "Hurt"), (50.398 + d, "Idle"));
                if (frame > 50) s.Guest.Add(Long(ended, frame));
                Check(what, clean, s, "StoodWithinThatLongFrame", "wst");
            }
        }

        // versus-match-chaos 2026-12-30_00-37-58, 95.3 s
        [Test]
        private static void ARunForWhichTheHostHadNoFrame()
        {
            foreach (var (what, slot, frame, clean) in new[] { ("as recorded", "1", 80.8, true), ("a friend's", "0", 80.8, false), ("the host had frames enough", "1", 17.0, false) })
            {
                var s = new Session { TripMs = 7 };
                Steps(s.Host, slot, (50, "Hurt"), (50.263, "Idle"), (50.343, "Hurt"), (50.9, "Idle"));
                Steps(s.Guest, slot, (49.998, "Hurt"), (50.212, "Idle"), (50.228, "Run"), (50.347, "Hurt"), (50.9, "Idle"));
                s.Host.Add(Long(50.266, 66.4));
                if (frame > 50) s.Host.Add(Long(50.355, frame));
                Check(what, clean, s, "CutOffByABlow", "wst");
            }
        }

        // versus-match-chaos 2026-12-30_00-37-58, 113.2 s: a friend's run came 206 ms later on the host, all of them in one frame, and was the first state after a pause.
        [Test]
        private static void ARunThatALongFrameHeldUpHasItsPartner()
        {
            foreach (var (what, frame, clean) in new[] { ("as recorded", 242.0, true), ("no long frame", 17.0, false) })
            {
                var s = new Session();
                Steps(s.Host, "0", (50, "Idle"), (50.240, "Run"), (50.256, "Idle"), (50.384, "Run"), (50.479, "Hurt"), (50.713, "Idle"), (50.758, "AirSpinBasic"), (50.900, "Hurt"), (51.223, "Hurt"), (51.693, "Idle"));
                Steps(s.Guest, "0", (50.018, "Idle"), (50.034, "Run"), (50.282, "Idle"), (50.365, "Run"), (50.482, "Hurt"), (50.714, "Idle"), (50.796, "AirSpinBasic"), (50.914, "Hurt"), (51.227, "Hurt"), (51.708, "Idle"));
                if (frame > 50) s.Host.Add(Long(50.241, frame));
                s.Host.Add(Long(50.385, 69));
                s.Host.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // The same run, 113.1 and 113.3 s.
        [Test]
        private static void ASeriesOfStrokesIsPairedInItsOrder()
        {
            foreach (var (what, slot, frames, lastMs, clean) in new[]
                { ("as recorded", "1", true, 20, true), ("a friend's", "0", true, 20, false), ("no long frames", "1", false, 20, false), ("the host's had the time for its last", "1", true, 210, false) })
            {
                var s = new Session { TripMs = 7 };
                double blow = 50.791 + lastMs / 1000.0;
                Steps(s.Host, slot, (50.1, "Idle"), (50.340, "ShockTouchBasic"), (50.513, "ShockTouchBasic"), (50.646, "ShockTouchBasic"), (50.791, "ShockTouchBasic"), (blow, "Hurt"), (51.2, "Idle"));
                Steps(s.Guest, slot, (49.984, "Idle"), (50.001, "ShockTouchBasic"), (50.102, "ShockTouchBasic"), (50.200, "ShockTouchBasic"), (50.300, "ShockTouchBasic"), (blow - 0.03, "Idle"), (blow + 0.001, "Hurt"), (51.2, "Idle"));
                s.Guest.Add(New(50.498, "atk", "9001", "w" + slot, "LightningBurstBasic", "22.70", "-26.35"));
                if (frames) s.Host.AddRange(new[] { Long(50.113, 84), Long(50.341, 242), Long(50.485, 69) });
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind is "wst" or "atk").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                T.Check(!clean || c.Excused.Any(e => e.Rule == "LastOfASeriesThatTheBlowMet") && c.Excused.Any(e => e.Rule == "SeriesInOrder"), $"{what}: counted");
            }
        }

        // soak-versus-4p 2026-12-30_08-25-10, 115.2 s
        [Test]
        private static void ThreePicturesOfStepsBeforeACastAreOneGlimpse()
        {
            foreach (var (what, changes, cast, clean) in new[] { ("as recorded", 3, "FlameStrikeBasic", true), ("it goes on", 6, "FlameStrikeBasic", false), ("before another cast", 3, "UseEarthAxe", false) })
            {
                var s = new Session();
                var host = new List<(double, string)> { (50, "Hurt") };
                for (int i = 0; i < changes; i++) host.Add((50.4 + i * 0.017 - (changes - 3) * 0.017, i % 2 == 0 ? "Idle" : "Run"));
                host.AddRange(new[] { (50.451, cast), (50.69, "Idle"), (50.707, "Run"), (51, "Idle") });
                Steps(s.Host, "0", host.ToArray());
                Steps(s.Guest, "0", (50.007, "Hurt"), (50.402, "Idle"), (50.453, "FlameStrikeBasic"), (50.7, "Idle"), (50.717, "Run"), (51.01, "Idle"));
                Check(what, clean, s, "OneGlimpseOfSteps", "wst");
            }
        }

        // versus-match-chaos 2026-12-30_00-37-58, 143.6 s
        [Test]
        private static void AChaseThatStopsForOnePictureAgainAndAgain()
        {
            foreach (var (what, stop, ms, guest, clean) in new[]
            {
                ("as recorded", "Surround", 17, "Chase", true), ("two pictures each", "Surround", 40, "Chase", false), ("the guest's strikes", "Surround", 17, "Attack", false),
                ("it strikes", "Attack", 17, "Chase", false),
            })
            {
                var s = new Session();
                var host = new List<(double, string)> { (50, "Chase") };
                for (int i = 0; i < 5; i++) host.AddRange(new[] { (50.2 + i * 0.13, stop), (50.2 + i * 0.13 + ms / 1000.0, "Chase") });
                host.Add((51.4, "Idle"));
                Enemy(s.Host, host.ToArray());
                Enemy(s.Guest, (50.03, guest), (51.43, "Idle"));
                Check(what, clean, s, "ChaseStoppedForOnePicture", "est");
            }
        }

        // soak-coop-3p 2026-12-30_08-35-52, 723.6 s: every other picture, and one Surround among them.
        [Test]
        private static void ABurstOfGoBackWithOnePictureOfSurround()
        {
            foreach (var (what, among, ends, clean) in new[] { ("as recorded", "Surround", "Chase", true), ("an attack among them", "Attack", "Chase", false), ("the guest ends elsewhere", "Surround", "GoBack", false) })
            {
                var s = new Session();
                var host = new List<(double, string)> { (50, "Chase") };
                for (int i = 0; i < 20; i++) host.Add((50.2 + i * 0.0165, i == 5 ? among : i % 2 == 0 ? "Chase" : "GoBack"));
                host.Insert(1, (50.1835, "GoBack"));
                host.Add((50.53, "Chase"));
                host.Add((51.6, "Idle"));
                Enemy(s.Host, host.ToArray());
                Enemy(s.Guest, (50.03, "Chase"), (50.25, "GoBack"), (50.35, "Chase"), (50.45, "GoBack"), (50.56, ends), (51.63, "Idle"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "est").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                T.Check(!clean || c.Warnings.Any(w => w.Contains("changed between Chase and GoBack")), $"{what}: told as a warning");
            }
        }

        // playthrough-loop 2026-12-29_21-47-35, 886.2 s
        [Test]
        private static void ABlowThatThrewItIntoAPitBeforeTheNextMessage()
        {
            foreach (var (what, falls, there, clean) in new[] { ("as recorded", 0.233, "Fall", true), ("it fell later", 0.35, "Fall", false), ("the guest's did not fall", 0.233, "Chase", false) })
            {
                var s = new Session();
                Enemy(s.Host, (50, "Hurt"), (50.099, "Hurt"), (50.199, "Hurt"), (50 + falls, "Fall"), (50.7, "Dead"));
                Enemy(s.Guest, (50.151, "Hurt"), (50 + falls + 0.085, there), (50.73, "Dead"));
                Check(what, clean, s, "FellBeforeTheNextSending", "est");
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // AsTheWordCame.cs: each moment as moments-random-versus 2026-12-30_13-37-56 or moments-random 2026-12-30_13-45-18 recorded it, and beside it those that stay differences.
    internal static class AsTheWordCameTests
    {
        private const string Own = "1", Friend = "0", Wave = "SummonIceWave", Dash = "LightningDash", Spark = "LightningHitEffect", Smoke = "SmokeEmitter";

        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + (long)Math.Round(ms), Kind = kind, Key = key, F = f };

        // Nothing else happens to this wizard, and nothing slows the time down.
        private static Session Quiet(string slot)
        {
            var s = new Session();
            foreach (var side in new[] { s.Host, s.Guest })
                side.RemoveAll(e => (e.Kind == "slow" || e.Kind is "wst" or "wiz" && e.Key == slot || e.Kind is "pic" or "move" && e.Key == "w" + slot || e.Kind == "prj" && e.F[0] == "w" + slot)
                    && Math.Abs(e.T - Session.T0 - 50500) < 2500);
            return s;
        }

        private static void Steps(List<Ev> side, string slot, params (double At, string State)[] states)
        {
            foreach (var (at, state) in states)
                side.Add(state.EndsWith('!') ? New(at, "wst", slot, state[..^1], state[..^1], "signature") : New(at, "wst", slot, state, "-"));
        }

        private static void Check(string what, bool clean, Session s, string rule, string kind, string says)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == kind && m.Text.Contains(says)).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            if (clean) T.Check(c.Excused.Any(e => e.Rule == rule), $"{what}: {rule} counted, of {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
        }

        [Test]
        private static void ACopyStandsUntilTheWordOfASignatureOutOfAStun()
        {
            foreach (var (what, slot, before, cast, at, frame, clean) in new[]
            {
                ("as recorded", Friend, "Hurt", Wave + "!", 174, 82, true), ("no long frame", Friend, "Hurt", Wave + "!", 230, 0, false), ("longer than frame and word", Friend, "Hurt", Wave + "!", 330, 82, false),
                ("no signature", Friend, "Hurt", Wave, 174, 82, false), ("the host's ran before it", Friend, "Run", Wave + "!", 174, 82, false), ("the own wizard", Own, "Hurt", Wave + "!", 174, 82, false),
            })
            {
                var s = Quiet(slot);
                Steps(s.Host, slot, (0, before), (65, cast), (1000, "Idle"));
                Steps(s.Guest, slot, (18, "Hurt"), (97, "Idle"), (at, cast), (1040, "Idle"));
                if (frame > 0) s.Guest.Add(New(at, "feel", "-", "hitchMs", frame + ".00"));
                Check(what, clean, s, "StoodBeforeTheWordOfASignature", "wst", "wizard in slot " + slot);
            }
        }

        [Test]
        private static void ABlowThatTheSignatureHidIsShownByTheCopies()
        {
            foreach (var (what, blowAt, castAt, clean) in new[] { ("as recorded", 207, 247, true), ("the host had time to draw it", 170, 247, false), ("shown after the cast too", 207, 225, false) })
            {
                var s = Quiet(Friend);
                Steps(s.Host, Friend, (27, "Hurt"), (64, "Hurt"), (blowAt, "Hurt"), (208, Wave + "!"), (1000, "Idle"));
                Steps(s.Guest, Friend, (62, "Hurt"), (91, "Hurt"), (178, "Hurt"), (211, "Hurt"), (castAt - 18, "Idle"), (castAt, Wave + "!"), (1040, "Idle"));
                foreach (var (side, ended, lasted, clip) in new[]
                {
                    (s.Host, 196, 128, "HurtRight"), (s.Host, 210, 14, "HurtDown"), (s.Guest, 217, 124, "HurtRight"), (s.Guest, 250, 33, "HurtUp"),
                }) side.Add(New(ended, "pic", "w0", clip, "0.00", "0.10", lasted.ToString(), lasted.ToString(), "0.00", "250"));
                Check(what, clean, s, "ShowsABlowThatTheSignatureHid", "pic", "to another side");
            }
        }

        [Test]
        private static void ASlideThatASlowMotionMetEndsLater()
        {
            foreach (var (what, slow, after, ends, clean) in new[]
            {
                ("as recorded", 241, "Idle", 740, true), ("no slow motion", -1, "Idle", 740, false), ("both slowed down together", 276, "Idle", 740, false), ("it went on to something else", 241, "Fall", 740, false),
            })
            {
                var s = Quiet(Friend);
                Steps(s.Host, Friend, (-45, "PlayerSlide"), (206, "Run"), (623, "Idle"));
                Steps(s.Guest, Friend, (0, "PlayerSlide"), (ends, after));
                if (slow >= 0)
                {
                    foreach (var (side, from) in new[] { (s.Host, 277), (s.Guest, slow) })
                    {
                        side.Add(New(from, "slow", "-", "1"));
                        side.Add(New(1804, "slow", "-", "0"));
                    }
                }
                Check(what, clean, s, "SlidOnInSlowMotion", "wst", "host entered Run");
            }
        }

        private static Ev Place(double ms, string slot, double x, double y, string state) => New(ms, "wiz", slot, Session.N(x), Session.N(y), "100", state, "1");

        [Test]
        private static void TheOwnWizardIsThereAtOnceOnTheFlightBack()
        {
            foreach (var (what, slot, x, state, clean) in new[]
            {
                ("as recorded", Own, 11.03, "TeleToLoc", true), ("a friend's", Friend, 11.03, "TeleToLoc", false), ("not where the host's comes to", Own, 7.0, "TeleToLoc", false), ("no flight here", Own, 11.03, "Fall", false),
            })
            {
                var s = Quiet(slot);
                Steps(s.Host, slot, (-900, "Fall"), (0, "TeleToLoc"), (911, "Idle"));
                if (state == "Fall") Steps(s.Guest, slot, (-880, "Fall"), (894, "Idle"));
                else Steps(s.Guest, slot, (-880, "Fall"), (-17, "TeleToLoc"), (894, "Idle"));
                for (int t = -900; t < 0; t += 100) { s.Host.Add(Place(t, slot, 27.7, -25.9, "Fall")); s.Guest.Add(Place(t - 17, slot, 27.7, -25.9, "Fall")); }
                foreach (var (t, at) in new[] { (17, 19.33), (50, 18.46), (132, 16.83), (249, 14.79), (397, 13.08), (514, 11.95), (629, 11.13), (746, 11.0), (862, 11.0) }) s.Host.Add(Place(t, slot, at, -22 - (at - 11) * 0.234, "TeleToLoc"));
                for (int t = 17; t < 890; t += 100) s.Guest.Add(Place(t, slot, x, -22, state));
                foreach (var side in new[] { s.Host, s.Guest }) for (int t = 950; t < 2900; t += 100) side.Add(Place(t, slot, 11, -22, "Idle"));
                Check(what, clean, s, "AheadOnTheFlightBack", "wiz", "from where the host had it");
            }
        }

        [Test]
        private static void MissilesOfAWizardOnItsFlightBackLieAFrameApart()
        {
            foreach (var (what, state, dx, dy, clean) in new[]
            {
                ("as recorded", "TeleToLoc", 0.54, -1.57, true), ("no flight", "Run", 0.54, -1.57, false), ("further than a frame", "TeleToLoc", 1.2, -3.5, false), ("beside the way", "TeleToLoc", 1.7, 0, false),
            })
            {
                var s = Quiet(Friend);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    Steps(side, Friend, (-117, state), (100, "Idle"));
                    foreach (var (t, x, y) in side == s.Host ? new[] { (-116, 26.25, -23.40), (-83, 24.89, -19.46), (-47, 23.64, -15.86), (-16, 23.11, -14.31), (84, 23.0, -14.0) }
                        : new[] { (-121, 26.25, -23.40), (-84, 24.89, -19.46), (-55, 24.42, -18.10), (-37, 23.21, -14.62), (67, 23.0, -14.0) }) side.Add(state == "Run" ? Place(t, Friend, 23, -14, state) : Place(t, Friend, x, y, state));
                    for (int t = 101; t < 2900; t += 100) side.Add(Place(t, Friend, 23, -14, "Idle"));
                }
                foreach (var (x, y) in new[] { (23.21, -13.77), (25.63, -14.77) })
                {
                    s.Host.Add(New(0, "cos", "6165", Smoke, Session.N(x), Session.N(y), "1.00", "90", "0-0-0-1", "Trail"));
                    s.Guest.Add(New(-6, "cos", "6131", Smoke, Session.N(x + dx), Session.N(y + dy), "1.00", "90", "0-0-0-1", "Trail"));
                }
                WithLayers(s);
                Check(what, clean, s, "HasItsPartnerAlongAFlightBack", "cos", Smoke);
            }
        }

        [Test]
        private static void ALineOfADashThatAPitEndedIsLongerOnTheOwnScreen()
        {
            foreach (var (what, falls, y, sparkAt, clean) in new[]
            {
                ("as recorded", 116, -25.12, 995, true), ("the same dash", 6, -25.12, 995, false), ("further than it dashed", 60, -29.0, 995, false), ("another line's sparks", 116, -25.12, 1200, false),
            })
            {
                var s = Quiet(Own);
                Steps(s.Host, Own, (0, Dash), (5, "Fall"), (2500, "Idle"));
                Steps(s.Guest, Own, (0, Dash), (falls, "Fall"), (2500, "Idle"));
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(4, "prj", "117", "w1", "ShockLine", "26.17", "-22.35", "4-4-4-4", "Effect"));
                foreach (double x in new[] { 25.67, 26.67 }) s.Host.Add(New(995, "cos", "1078", Spark, Session.N(x), "-22.35", "2.00", "90", "4-4-4-4", "Effect"));
                foreach (double x in new[] { 25.20, 27.13 }) s.Guest.Add(New(sparkAt, "cos", "1078", Spark, Session.N(x), Session.N(y), "2.00", "90", "4-4-4-4", "Effect"));
                WithLayers(s);
                Check(what, clean, s, "SparksOfADashThatAPitEnded", "cos", Spark);
            }
        }

        [Test]
        private static void ArrowsThatHadShotOffBreakWhereTheyHadGotTo()
        {
            foreach (var (what, state, thing, there, x, y, clean) in new[]
            {
                ("as recorded", "Hurt", "MultiShotArrow", "1", 2.79, -1.15, true), ("further than they flew", "Hurt", "MultiShotArrow", "1", 4.6, -3.2, false),
                ("the host's was not hit", "Idle", "MultiShotArrow", "1", 2.79, -1.15, false), ("another thing", "Hurt", "AirWave", "1", 2.79, -1.15, false), ("not there any more", "Hurt", "MultiShotArrow", "0", 2.79, -1.15, false),
            })
            {
                const string Puff = "WindWallHitEffect";
                var s = Quiet(Own);
                Steps(s.Host, Own, (-130, "MultiShot"), (0, state), (900, "Idle"));
                Steps(s.Guest, Own, (-164, "MultiShot"), (41, state), (900, "Idle"));
                s.Host.Add(New(3, "cos", "8", Puff, "1.49", "0.57", "3.00", "-53", "4-4-4-2", "Effect"));
                s.Guest.Add(New(42, "gone", "w1", thing, "-", "0.17", there));
                s.Guest.Add(New(42, "wipe", "w1", "WindTrail", "0.98", "1.23", "0.05"));
                s.Guest.Add(New(42, "cos", "9", Puff, Session.N(x), Session.N(y), "3.00", "-53", "4-4-4-2", "Effect"));
                WithLayers(s);
                Check(what, clean, s, "ArrowsThatBrokeAsTheWordCame", "cos", Puff);
            }
        }

        // moments-random-fight 2026-12-31_15-42-47, 154.5 s, the outermost arrow; and 2026-12-29_18-57-21, 143.7 s, with the long frame before the flight.
        [Test]
        private static void ArrowsBreakNearerIfALongFrameLayInTheirFlight()
        {
            foreach (var (what, frame, ended, thing, way, x, y, lived, clean) in new[]
            {
                ("as recorded", 154.0, 250, "MultiShotArrow", -57, -1.48, 37.90, 277, true), ("the frame before the flight", 102.0, 1, "MultiShotArrow", -57, 2.40, 31.94, 281, true),
                ("no long frame", 0.0, 250, "MultiShotArrow", -57, -1.48, 37.90, 277, false), ("too short a frame", 60.0, 250, "MultiShotArrow", -57, -1.48, 37.90, 277, false),
                ("a frame long before", 154.0, -400, "MultiShotArrow", -57, -1.48, 37.90, 277, false), ("another way", 154.0, 250, "MultiShotArrow", -45, -0.90, 38.37, 277, false),
                ("not on its line", 154.0, 250, "MultiShotArrow", -57, -2.90, 37.90, 277, false), ("it lived for less", 154.0, 250, "MultiShotArrow", -57, -1.48, 37.90, 200, false),
                ("another thing", 154.0, 250, "AirWave", -57, -1.48, 37.90, 277, false),
            })
            {
                const string Puff = "WindWallHitEffect";
                var s = Quiet(Own);
                foreach (var (side, began, number, name, angle) in new[] { (s.Host, -86, "357", "MultiShotArrow", -57), (s.Guest, 0, "360", thing, way) })
                {
                    side.Add(New(began, "prj", number, "e900", name, "-3.36", "40.81", "4-4-4-2", "Effect"));
                    side.Add(New(began + 33, "turn", "p" + number, Session.N(angle), "1.00"));
                }
                if (frame > 0) s.Guest.Add(New(ended, "feel", "-", "hitchMs", Session.N(frame)));
                s.Host.Add(New(196, "cos", "8", Puff, "0.60", "34.68", "3.00", "-57", "4-4-4-2", "Effect"));
                s.Guest.Add(New(lived, "cos", "9", Puff, Session.N(x), Session.N(y), "3.00", way.ToString(), "4-4-4-2", "Effect"));
                WithLayers(s);
                Check(what, clean, s, "ArrowsWhoseFlightHadALongFrame", "cos", Puff);
            }
        }

        [Test]
        private static void TheLevelOfAThrowThatWasTakenBackStaysUntilTheNextCast()
        {
            foreach (var (what, back, hostThrew, again, read, clean) in new[]
            {
                ("as recorded", "Boulder", false, 0, 62, true), ("read before the word", "Boulder", false, 0, -20, true), ("read later, in versus", "Boulder", false, 0, 205, true), ("long after it", "Boulder", false, 0, 400, false), ("before it threw", "Boulder", false, 0, -60, false), ("nothing was taken back", "Fireball", false, 0, 62, false),
                ("the host's had thrown too", "Boulder", true, 0, 62, false), ("and through the next cast", "Boulder", false, 900, 62, false),
            })
            {
                const string Rock = "UseThrowBoulder", Level = "s.UseThrowBoulder.level";
                var s = Quiet(Own);
                Steps(s.Host, Own, (-145, Rock), (0, "Hurt"), (700, "Idle"));
                Steps(s.Guest, Own, (-211, Rock), (48, "Hurt"), (700, "Idle"));
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    double began = side == s.Host ? -135 : -190;
                    side.Add(New(began, "atk", "1", "w1", Rock, "0.00", "0.00"));
                    side.Add(New(began, "num", "w1", Level, "1.00"));
                    if (side == s.Guest || hostThrew) side.Add(New(-44, "atk", "2", "w1", Rock, "0.00", "1.00"));
                    if (again == 0) continue;
                    Steps(side, Own, (again, Rock), (again + 400, "Idle"));
                }
                s.Guest.Add(New(28, "back", "w1", back, "0.23", "there"));
                s.Guest.Add(New(read, "num", "w1", Level, "2.00"));
                WithLayers(s);
                Check(what, clean, s, "LevelOfAThrowThatWasTakenBack", "num", Level);
            }
        }

        // The places of effects are compared only if every one of a recording has all its fields (Places.cs).
        private static void WithLayers(Session s)
        {
            foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Effect" }).ToArray();
        }
    }
}

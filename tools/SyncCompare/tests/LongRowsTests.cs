using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // Rows of playthrough and playthrough-hard 2026-12-30_14-26-02 that were no fault of the mod, for which a rule was there and did not take them: each as recorded, and what must still be told.
    internal static class LongRowsTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };
        private static Ev Long(double end, double ms) => New(end, "feel", "-", "hitchMs", Session.N(ms));
        private static Ev Picture(double end, string who, string clip, string from, string to, int ms, int clock, int whole) =>
            New(end, "pic", who, clip, from, to, ms.ToString(), clock.ToString(), "0.00", whole.ToString());

        private static void Check(string what, bool clean, Session s, string kind, string says)
        {
            s.Host.ByTime();
            s.Guest.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches
                .Where(m => m.Kind == kind && m.Text.Contains(says)).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
        }

        // Something in each frame but the long ones, as in a real recording: where nothing was written, a long frame was.
        private static void Drawn(List<Ev> side, params (double End, double Ms)[] frames)
        {
            side.RemoveAll(e => e.T > Session.T0 + 49500 && e.T < Session.T0 + 50500 && frames.Any(f => e.T < Session.T0 + (long)Math.Round(f.End * 1000) && e.T > Session.T0 + (long)Math.Round(f.End * 1000 - f.Ms)));
            for (double t = 49.5; t < 50.5; t += 0.01)
                if (!frames.Any(f => t < f.End && t > f.End - f.Ms / 1000)) side.Add(New(t, "stick", "3", "0.00", "0.00", "1"));
            foreach (var (end, ms) in frames) side.Add(Long(end, ms));
        }

        private static Session Without(string kind, string key)
        {
            var s = new Session(0);
            foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == kind && e.Key == key || e.Kind == "pic" && e.Key == "w" + key);
            return s;
        }

        private static void Enemy(List<Ev> side, string prefab, params (double At, string State)[] states)
        {
            side.Add(New(48, "esp", "900", prefab, "1.00", "2.00"));
            side.Add(New(48.1, "est", "900", "Stand"));
            foreach (var (at, state) in states) side.Add(New(at, "est", "900", state));
            for (double t = 48.1; t < 54; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", states.LastOrDefault(x => x.At <= t).State ?? "Stand"));
        }

        // playthrough, 779.8 s: the word that a friend's swing goes another way came after its stroke had begun, and the host's began late by a long frame, with the word.
        [Test]
        private static void AStrokeSeenFromAnotherSideOnceItsWayIsKnown()
        {
            foreach (var (what, frame, first, firstTo, then, struck, cast, hostFrom, clean) in new[]
            {
                ("as recorded", 192, "ForehandUp", "0.46", "0.30", true, false, "0.15", true), ("it goes on where it was", 192, "ForehandUp", "0.32", "0.30", false, false, "0.15", true),
                ("no long frame", 20, "ForehandUp", "0.46", "0.30", true, false, "0.15", false), ("later than that frame was long", 110, "ForehandUp", "0.46", "0.30", true, false, "0.15", false),
                ("from the same side", 192, "ForehandRight", "0.46", "0.30", true, false, "0.15", false), ("set on", 192, "ForehandUp", "0.22", "0.30", true, false, "0.15", false),
                ("put back without a strike", 192, "ForehandUp", "0.46", "0.30", false, false, "0.15", false), ("another swing", 192, "ForehandUp", "0.46", "0.30", true, true, "0.15", false),
                ("the host's began elsewhere", 192, "ForehandUp", "0.46", "0.30", true, false, "0.02", false),
            })
            {
                const string Swing = "WindSlashBasic";
                var s = Without("wst", "0");
                foreach (var side in new[] { s.Host, s.Guest })
                    for (int i = 0; i < 8; i++) side.Add(Picture(44 + i * 0.6, "w0", "ForehandRight", "0.00", "1.00", 500, 500, 500));
                foreach (double at in new[] { 49.2, 49.4, 49.804 }) s.Host.Add(New(at, "wst", "0", Swing, Swing));
                foreach (double at in new[] { 49.231, 49.436, 49.637 }) s.Guest.Add(New(at, "wst", "0", Swing, Swing));
                if (cast) s.Guest.Add(New(49.79, "wst", "0", Swing, Swing));
                s.Host.Add(New(50.256, "wst", "0", "Idle", "-"));
                s.Guest.Add(New(50.253, "wst", "0", "Idle", "-"));
                s.Host.Add(Picture(49.806, "w0", "BackhandRight", "0.15", "0.84", 347, 403, 500));
                s.Host.Add(Picture(50.260, "w0", "ForehandRight", hostFrom, "1.02", 436, 454, 500));
                s.Guest.Add(Picture(49.641, "w0", "BackhandRight", "0.15", "0.52", 184, 203, 500));
                s.Guest.Add(Picture(49.812, "w0", first, "0.15", firstTo, 156, 171, 500));
                s.Guest.Add(Picture(50.254, "w0", "ForehandRight", then, "1.10", 399, 442, 500));
                if (struck) s.Guest.Add(New(49.809, "atk", "990", "w0", Swing, "1.00", "2.00"));
                s.Host.Add(Long(49.8, frame));
                Check(what, clean, s, "pic", "the picture Forehand began at");
            }
        }

        // playthrough, 530.0 s: a portal took two wizards along, and the guest had two long frames one after the other.
        [Test]
        private static void APictureThatTwoLongFramesHeldUp()
        {
            foreach (var (what, one, two, clean) in new[] { ("as recorded", 147.66, 143.51, true), ("the first alone", 147.66, 20, false), ("the second alone, and shorter", 20, 120, false), ("none", 20, 20, false) })
            {
                var s = Without("wst", "0");
                s.Host.Add(New(49.74, "wst", "0", "TeleToLoc", "-"));
                s.Host.Add(New(49.875, "wst", "0", "Idle", "-"));
                s.Guest.Add(New(49.793, "wst", "0", "TeleToLoc", "-"));
                s.Guest.Add(New(50.06, "wst", "0", "Idle", "-"));
                s.Host.Add(Picture(49.757, "w0", "IdleRight", "0.00", "17.90", 298, 386, 17));
                s.Host.Add(Picture(49.877, "w0", "HurtRight", "0.00", "0.52", 131, 120, 250));
                s.Guest.Add(Picture(50.015, "w0", "IdleRight", "0.00", "23.65", 394, 642, 17));
                s.Guest.Add(Picture(50.107, "w0", "HurtRight", "0.00", "0.00", 0, 92, 250));
                s.Guest.Add(Long(50.014, one));
                s.Guest.Add(Long(50.097, two));
                s.Guest.Add(Long(50.186, 112));
                Check(what, clean, s, "pic", "the picture Hurt began");
            }
        }

        // playthrough-hard, 157.5 s: killed as its wind-up ended. "It went -0.13 times through in a second".
        [Test]
        private static void APictureHeldUntilItsHealthWasGoneDidNotGoBackwards()
        {
            foreach (var (what, to, clean) in new[] { ("as recorded", "0.06", true), ("no further than since then", "0.12", true), ("it had gone on long before", "0.75", false), ("it did go backwards", "-0.40", false) })
            {
                var s = new Session(0);
                Enemy(s.Host, "EarthZoneEnemy", (49.44, "Attack"), (50.115, "Dead"));
                Enemy(s.Guest, "EarthZoneEnemy", (49.506, "Attack"), (50.144, "Dead"));
                s.Host.Add(New(50.073, "hp", "e900", "0"));
                s.Guest.Add(New(50.077, "hp", "e900", "0"));
                s.Host.Add(Picture(50.14, "e900", "Attack", "0.00", "0.00", 615, 696, 517));
                s.Guest.Add(Picture(50.145, "e900", "Attack", "0.00", to, 618, 621, 517));
                Check(what, clean, s, "pic", "times through in a second");
            }
        }

        // playthrough-hard, 183.6 s: a super coffin died on the host as it was about to get up, and its copy got up before the news.
        [Test]
        private static void TheArmourOfOneWhoseCopyWasFurther()
        {
            foreach (var (what, died, state, clip, game, x, clean) in new[]
            {
                ("as recorded", 50.611, "SuperCoffinJumpAttack", "Land", 553, "1.00", true), ("the host's had lain there for longer", 50.611, "SuperCoffinJumpAttack", "Land", 605, "1.00", false),
                ("the host's lived on", 52.9, "SuperCoffinJumpAttack", "Land", 553, "1.00", false), ("the host's did something else", 50.611, "SuperCoffinAttack", "Land", 553, "1.00", false),
                ("another picture there", 50.611, "SuperCoffinJumpAttack", "Fall", 553, "1.00", false), ("another place", 50.611, "SuperCoffinJumpAttack", "Land", 553, "9.00", false),
            })
            {
                var s = new Session(0);
                Enemy(s.Host, "SuperCoffin", (48.931, state), (died, "Dead"));
                Enemy(s.Guest, "SuperCoffin", (49.003, "SuperCoffinJumpAttack"), (50.693, "Dead"));
                s.Host.Add(Picture(50.629, "e900", clip, "0.00", "33.18", game, 605, 17));
                s.Guest.Add(Picture(50.694, "e900", "Land", "0.00", "37.65", 628, 628, 17));
                s.Guest.Add(New(50.629, "cos", "3015", "ArmorDissipateEffect", x, "2.00", "2.00", "60", "4-4-2-2", "Trail"));
                Check(what, clean, s, "cos", "ArmorDissipateEffect");
            }
        }

        // rooms-air-2 2026-12-31_16-09-27, 229.1 s
        [Test]
        private static void AMageThatIsDeadHoldsItsVolleyUntilTheHostsWord()
        {
            foreach (var (what, gone, health, held, to, ends, attack, clean) in new[]
            {
                ("as recorded", 50.025, "0", 975, "0.00", "Dead", "WindMageMultiShot", true), ("the news came later", 50.075, "0", 975, "0.00", "Dead", "WindMageMultiShot", false),
                ("it was only hurt", 50.025, "20", 975, "0.00", "Dead", "WindMageMultiShot", false), ("held for a little longer than since the news", 50.055, "0", 975, "0.00", "Dead", "WindMageMultiShot", false),
                ("it was hit and lived", 50.025, "0", 975, "0.00", "Hurt", "WindMageMultiShot", false), ("no volley", 50.025, "0", 975, "0.00", "Dead", "WindMageBlast", false),
            })
            {
                var s = new Session(0);
                Enemy(s.Host, "WindMage", (49.067, attack), (50.037, "Dead"));
                Enemy(s.Guest, "WindMage", (49.128, attack), (50.114, ends));
                s.Host.Add(New(50.023, "hp", "e900", "0"));
                s.Guest.Add(New(gone, "hp", "e900", health));
                s.Host.Add(Picture(50.042, "e900", "PBAoE", "0.00", "1.07", 943, 973, 500));
                s.Guest.Add(Picture(50.115, "e900", "PBAoE", "0.00", to, held, held + 2, 500));
                Check(what, clean, s, "pic", "times through in a second");
            }
        }

        // playthrough-fire 2026-12-30_14-35-48, 434.8 s: something that the guest alone showed, and 0.8 s later the enemy beside it was struck and died. That it had been struck before too excuses nothing.
        [Test]
        private static void AnEarlierPictureOfTheSameNameSaysNothing()
        {
            foreach (double at in new[] { 49.9, 50.3 })
            {
                var s = new Session(0);
                Enemy(s.Host, "FlameRogue", (49.7, "Hurt"), (50.1, "Attack"), (50.5, "Hurt"), (50.53, "Dead"));
                Enemy(s.Guest, "FlameRogue", (49.7, "Hurt"), (50.1, "Attack"), (50.52, "Hurt"), (50.56, "Dead"));
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(Picture(50.102, "e900", "HurtRight", "0.00", "1.60", 400, 400, 250));
                    side.Add(Picture(50.502, "e900", "AttackRight", "0.00", "0.53", 400, 400, 750));
                    side.Add(Picture(50.562, "e900", "HurtRight", "0.00", "0.20", 50, 50, 250));
                }
                s.Guest.Add(New(at, "cos", "3015", "WindBallSmallEffect", "1.00", "2.00", "2.00", "60", "4-4-2-2", "Trail"));
                Check($"at {at}", false, s, "cos", "WindBallSmallEffect");
            }
        }

        // playthrough, 959.4 s: the last boss's seven, 1.5 s on their way.
        [Test]
        private static void FlashesOnTheWayOfTheLastBossesShots()
        {
            foreach (var (what, shot, turn, x, y, clean) in new[]
            {
                ("as recorded", "ChaosEraser", "-141", -19.31, 118.68, true), ("another shot", "Test", "-141", -19.31, 118.68, false), ("they fly another way", "ChaosEraser", "-120", -19.31, 118.68, false),
                ("no way is known", "ChaosEraser", "-", -19.31, 118.68, false), ("between two of them", "ChaosEraser", "-141", -18.92, 118.19, false), ("behind them", "ChaosEraser", "-141", 20.0, 152.4, false),
                ("further than they can be", "ChaosEraser", "-141", -57.0, 88.7, false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "cos");
                    Enemy(side, "FinalBoss", (48.2, "FinalBossSuperEraser"));
                    for (int i = 0; i < 7; i++)
                    {
                        string id = (901 + i).ToString();
                        side.Add(New(48.525, "prj", id, "e900", shot, Session.N(3.22 + 0.778 * i), Session.N(146.58 - 0.977 * i), "4-4-4-4", "Effect"));
                        side.Add(New(48.55, "turn", "p" + id, turn, "1.25"));
                    }
                }
                s.Host.Add(New(50.004, "cos", "910", "ChaosLightningBurst", "-26.78", "114.66", "2.00", "90", "4-4-4-2", "Effect"));
                s.Guest.Add(New(50.02, "cos", "910", "ChaosLightningBurst", Session.N(x), Session.N(y), "2.00", "90", "4-4-4-2", "Effect"));
                Check(what, clean, s, "cos", "ChaosLightningBurst");
            }
        }

        // attack-meets-4 2027-01-01_12-10-08, 186.6 s, as recorded, 100 units further down: two of the seven had taken a wizard on the host before the guest's boss sent his out. So the guest's two
        // took theirs at once, and the first of those that they sent on came 22 ms after the row.
        [Test]
        private static void OneSentOnIsNoneOfTheRow()
        {
            foreach (var (what, x, y, clean) in new[] { ("as recorded", 6.92, 42.50, true), ("between two lanes", 7.52, 42.70, false), ("beside the row", 12.0, 44.2, false) })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool here = side == s.Guest;
                    double at = here ? 49.240 : 48.947;
                    side.RemoveAll(e => e.Kind == "cos");
                    Enemy(side, "FinalBoss", (48.2, "FinalBossSuperEraser"));
                    void Shot(string id, double when, double fromX, double fromY)
                    {
                        side.Add(New(when, "prj", id, "e900", "ChaosEraser", Session.N(fromX), Session.N(fromY), "4-4-4-4", "Effect"));
                        side.Add(New(when + 0.032, "turn", "p" + id, "-71", "1.25"));
                    }
                    int n = 0;
                    foreach (var (fromX, fromY) in new[] { (0.33, 54.29), (1.52, 54.69), (-0.86, 53.89), (2.70, 55.09), (-2.04, 53.50), (3.89, 55.48), (-3.23, 53.10) }) Shot((952 + n++).ToString(), at, fromX, fromY);
                    Shot("959", at + (here ? 0.022 : 0.165), 1.06, 52.11);
                    Shot("960", at + (here ? 0.053 : 0.230), 2.92, 50.49);
                }
                s.Host.Add(New(50.055, "cos", "990", "ChaosLightningBurst", "14.01", "25.30", "2.00", "90", "4-4-4-2", "Effect"));
                s.Guest.Add(New(49.768, "cos", "990", "ChaosLightningBurst", Session.N(x), Session.N(y), "2.00", "90", "4-4-4-2", "Effect"));
                Check(what, clean, s, "cos", "ChaosLightningBurst");
            }
        }

        // playthrough-air 2026-12-30_15-03-18, 898.9 s: a big ghoul draws back and strikes, and the first of the two pictures lay in the host's long frame. In playthrough-loop 14-56-02, 1582.0 s, the
        // frames were of 94 and 86 ms, shorter than that picture: that stays red.
        [Test]
        private static void TheHostSkippedTheFirstOfTwoPictures()
        {
            foreach (var (what, frame, ends, prefab, clean) in new[]
            {
                ("as recorded", 182.0, 50.0, "GhoulLarge", true), ("shorter than that picture", 94.0, 50.0, "GhoulLarge", false), ("long before", 182.0, 49.8, "GhoulLarge", false), ("another enemy", 182.0, 50.0, "Ghoul", false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) Enemy(side, prefab, (49.4, "Attack"));
                s.Host.Add(Picture(50.248, "e900", "AttackRight1", "0.55", "0.93", 208, 228, 500));
                s.Guest.Add(Picture(50.285, "e900", "AttackRight1", "0.33", "0.90", 311, 328, 500));
                s.Host.Add(Long(ends, frame));
                Check(what, clean, s, "pic", "the picture AttackRight1 began at");
            }
        }

        // playthrough-lightning 2026-12-30_15-21-53, 756.9 s: three small blobs came beside a frame of 65 ms, and the next one took 126.
        [Test]
        private static void AnEnemyFirstSeenAfterTwoLongFrames()
        {
            foreach (var (what, before, frame, clean) in new[] { ("as recorded", 65, 126, true), ("no long frame before it", 20, 126, false), ("no long frame after it", 65, 20, false), ("shorter than it had gone on", 100, 70, false) })
            {
                var s = new Session(0);
                Enemy(s.Host, "BlobMini", (49.80, "Hurt"));
                Enemy(s.Guest, "BlobMini", (49.83, "Hurt"));
                s.Host.Add(Picture(50.303, "e900", "Hurt", "0.36", "1.11", 264, 303, 350));
                s.Guest.Add(Picture(50.356, "e900", "Hurt", "0.00", "1.30", 456, 481, 350));
                Drawn(s.Host, (50.0 - frame / 1000.0, before), (50.0, frame));
                Check(what, clean, s, "pic", "the picture Hurt began at");
            }
        }

        // attack-meets-3 2026-12-30_18-53-53, 105.3 s: so many small blobs came at once that the game wrote on for 16 ms after the silence of that frame, and they were drawn in the next one.
        [Test]
        private static void AnEnemyFirstSeenInTheFrameAfterOneThatWroteOn()
        {
            foreach (var (what, frame, tail, seen, clean) in new[]
            {
                ("as recorded", 120.18, true, 50.0, true), ("a frame too short for it", 60, true, 50.0, false), ("nothing written on", 120.18, false, 50.0, false), ("seen a frame later still", 120.18, true, 50.03, false)
            })
            {
                var s = new Session(0);
                Enemy(s.Host, "BlobMini", (49.866, "Hurt"));
                Enemy(s.Guest, "BlobMini", (50.054, "Hurt"));
                s.Host.Add(Picture(seen + 0.249, "e900", "Hurt", "0.34", "1.04", 243, 249, 350));
                s.Guest.Add(Picture(50.324, "e900", "Hurt", "0.00", "0.66", 232, 245, 350));
                s.Host.RemoveAll(e => e.T > Session.T0 + 49500 && e.T < Session.T0 + 50500 && e.Key != "900" && e.Key != "e900");
                s.Host.RemoveAll(e => e.Kind == "ene" && e.T > Session.T0 + 49869 && e.T < Session.T0 + 49999);
                for (double t = 49.5; t < 50.5; t += 0.01)
                    if (t < 49.866 || t > 50.0) s.Host.Add(New(t, "stick", "3", "0.00", "0.00", "1"));
                foreach (double t in new[] { 49.869, 49.961 }) s.Host.Add(New(t, "stick", "3", "0.00", "0.00", "1"));
                if (tail) foreach (double t in new[] { 49.964, 49.970, 49.976, 49.977 }) s.Host.Add(New(t, "stick", "3", "0.00", "0.00", "1"));
                s.Host.Add(Long(49.999, frame));
                Check(what, clean, s, "pic", "the picture Hurt began at");
            }
        }

        // attack-meets-3 2027-01-01_06-28-06, 104.9 s: the computer stood still for 107 ms while the host made 22 small blobs in one frame. Those made after the halt were as far on as those before it.
        [Test]
        private static void AnEnemyMadeAfterTheHaltOfALongFrame()
        {
            foreach (var (what, frame, made, from, before, clean) in new[]
            {
                ("before the halt", 139.06, 49.889, "0.40", false, true), ("as recorded, right after it", 139.06, 50.001, "0.40", false, true), ("the last one of that frame", 139.06, 50.006, "0.40", false, true),
                ("a frame too short for it", 60, 50.006, "0.40", false, false), ("made in a later frame", 139.06, 50.036, "0.40", false, false), ("further on than the frame was long", 139.06, 50.006, "0.75", false, false),
                ("its picture was seen before", 139.06, 50.006, "0.40", true, false),
            })
            {
                var s = new Session(0);
                Enemy(s.Host, "BlobMini", (made, "Hurt"));
                Enemy(s.Guest, "BlobMini", (49.91, "Hurt"));
                if (before) s.Host.Add(Picture(49.85, "e900", "Idle", "0.00", "0.50", 250, 250, 500));
                s.Host.Add(Picture(50.189, "e900", "Hurt", from, "1.00", from == "0.40" ? 140 : 58, 147, 233));
                s.Guest.Add(Picture(50.135, "e900", "Hurt", "0.00", "0.80", 186, 195, 233));
                s.Host.RemoveAll(e => e.T > Session.T0 + 49500 && e.T < Session.T0 + 50500 && e.Key != "900" && e.Key != "e900");
                s.Host.RemoveAll(e => e.Kind == "ene" && e.T > Session.T0 + 49893 && e.T < Session.T0 + 50000);
                for (double t = 49.5; t < 50.5; t += 0.01)
                    if (t < 49.88 || t > 50.03) s.Host.Add(New(t, "stick", "3", "0.00", "0.00", "1"));
                foreach (double t in new[] { 49.889, 49.893, 50.0, 50.003, 50.007, 50.012 }) s.Host.Add(New(t, "stick", "3", "0.00", "0.00", "1"));
                s.Host.Add(Long(50.042, frame));
                s.Host.Add(New(50.059, "feel", "-", "slowMs", "30.37")); // the next one, in which they were drawn
                Check(what, clean, s, "pic", "the picture Hurt began at");
            }
        }

        // attack-meets-3 2026-12-31_18-47-59, 105.1 and 105.5 s: 24 small blobs were made stunned in one long frame on both screens, and the guest drew them first as that stun was over.
        [Test]
        private static void AnEnemyFirstDrawnAsTheStateItWasMadeWithWasOver()
        {
            foreach (var (what, hostFrame, guestFrame, over, drawn, stunClean, pictureClean) in new[]
            {
                ("as recorded", 164.85, 221.3, 50.422, 14, true, true), ("no long frame on the guest", 164.85, 20, 50.422, 14, false, true), ("no long frame on the host", 20, 221.3, 50.422, 14, false, false),
                ("the stun ended 121 ms after the host's", 164.85, 221.3, 50.49, 14, true, true), ("drawn for longer after it", 164.85, 221.3, 50.422, 60, true, false),
            })
            {
                var s = new Session(0);
                foreach (var (side, made, ends) in new[] { (s.Host, 50.0, 50.369), (s.Guest, 50.383, over) })
                {
                    side.Add(New(made, "esp", "900", "BlobMini", "1.00", "2.00"));
                    side.Add(New(made, "est", "900", "Hurt"));
                    side.Add(New(ends, "est", "900", "Idle"));
                    for (double t = made + 0.05; t < 56; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", t < ends ? "Hurt" : "Idle"));
                }
                s.Host.Add(Picture(50.371, "e900", "Hurt", "0.47", "1.03", 195, 199, 350));
                s.Guest.Add(Picture(50.423 + drawn / 1000.0, "e900", "Hurt", "0.00", "0.00", drawn == 14 ? 0 : drawn, drawn, 350));
                s.Host.Add(Long(50.171, hostFrame));
                s.Guest.Add(Long(50.421, guestFrame));
                Check(what + ", its stun", stunClean, s, "est", "host entered Hurt");
                Check(what + ", its picture", pictureClean, s, "pic", "the picture Hurt began at");
            }
        }

        // The same run, 757.2 s: a friend's copy ran 105 ms sooner than the host's wizard, and all of its stop of 67 ms lay in one frame.
        [Test]
        private static void AStopThatLayInOneFrameOfACopyThatWasAhead()
        {
            foreach (var (what, ends, frame, runs, clean) in new[]
            {
                ("as recorded", 50.069, 114, 49.9, true), ("a shorter frame", 50.069, 50, 49.9, false), ("that frame was over before", 49.99, 114, 49.9, false), ("it did not run ahead", 50.069, 114, 50.09, false),
            })
            {
                var s = Without("wst", "0");
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(49.4, "wst", "0", "Idle", "-"));
                foreach (var (at, state) in new[] { (50.005, "Run"), (50.073, "Idle"), (50.14, "Run"), (50.449, "Idle") }) s.Host.Add(New(at, "wst", "0", state, "-"));
                s.Guest.Add(New(runs, "wst", "0", "Run", "-"));
                s.Guest.Add(New(50.473, "wst", "0", "Idle", "-"));
                Drawn(s.Guest, (ends, frame));
                Check(what, clean, s, "wst", "wizard in slot 0");
            }
        }

        // The same run, 805.3 s: "guest never did", though it chased for 38 ms, 0.36 s late. It stays red, and says what was seen.
        [Test]
        private static void AStateThatWasThereForAGlimpseIsNotToldAsNever()
        {
            foreach (var (shown, says) in new[] { (true, "guest did so 0.4 s later and for 38 ms only"), (false, "guest never did within") })
            {
                var s = new Session(0);
                Enemy(s.Host, "Rogue", (49.6, "Chase"), (49.774, "Attack"), (49.957, "Hurt"));
                Enemy(s.Guest, "Rogue", shown ? new[] { (49.956, "Chase"), (49.994, "Attack"), (50.022, "Hurt") } : new[] { (49.774, "Attack"), (50.022, "Hurt") });
                Check($"shown: {shown}", false, s, "est", says);
            }
        }

        // The same run, 833.4 s: an earth mage's room was struck down 58 ms after its rock had come on the host, and the copies' health was gone before they had come to it.
        [Test]
        private static void WhatAnEnemyDidInItsLastMomentBeforeItsCopyCameToIt()
        {
            foreach (var (what, gone, state, died, place, struck, clean) in new[]
            {
                ("as recorded", 50.055, "EarthMageShootRock", 50.06, "1.00", false, true), ("the copy lived for longer", 50.10, "EarthMageShootRock", 50.06, "1.00", false, false), ("the copy did something else", 50.055, "Chase", 50.06, "1.00", false, false),
                ("the host's lived on", 50.055, "EarthMageShootRock", 50.4, "1.00", false, false), ("it struck somebody", 50.055, "EarthMageShootRock", 50.06, "1.00", true, false), ("another place", 50.055, "EarthMageShootRock", 50.06, "1.50", false, false),
            })
            {
                var s = new Session(0);
                Enemy(s.Host, "EarthMage", (49.841, "EarthMageShootRock"), (died, "Dead"));
                Enemy(s.Guest, "EarthMage", (49.927, state), (50.112, "Dead"));
                s.Host.Add(New(died - 0.017, "hp", "e900", "0"));
                s.Guest.Add(New(gone, "hp", "e900", "0"));
                s.Host.Add(New(50.002, "atk", "990", "e900", "EarthMageShootRock", "1.00", "2.00"));
                s.Host.Add(New(50.003, "prj", "991", "e900", "Boulder", place, "2.00", "4-4-4-4", "Actor"));
                s.Host.Add(New(50.002, "cos", "3015", "FloorCrackEmitter", place, "2.00", "3.00", "90", "4-4-4-4", "Shadow"));
                s.Host.Add(New(50.002, "snd", "3016", "EarthCrumble", place, "2.00", "1", "0", "0", "-1.00", "1.00"));
                if (struck) s.Host.Add(New(50.03, "hit", "w0", "8", "0", "e900"));
                // A sound that far beside it is taken with an attack that is left out (OfAnAttackOfOneScreen).
                foreach (var (kind, says) in new[] { ("atk", "EarthMageShootRock"), ("prj", "Boulder"), ("cos", "FloorCrackEmitter"), ("snd", "EarthCrumble") })
                    Check($"{what}, {kind}", clean || (kind is "atk" or "snd") && place != "1.00", s, kind, says);
            }
        }

        // last-shots-2 2026-12-30_19-57-39, 31.1 s: a familiar's fireball came in the host's last moment, and its copy, whose health was gone before, still threw it.
        [Test]
        private static void WhatAnEnemyDidInItsLastMomentAndItsCopyDidLate()
        {
            foreach (var (what, balls, clean) in new[] { ("as recorded", 1, true), ("the copy threw nothing", 0, true), ("the copy threw one too many", 2, false) })
            {
                var s = new Session(0);
                Enemy(s.Host, "OrbShootFamiliar", (49.436, "Attack"), (49.947, "Dead"));
                Enemy(s.Guest, "OrbShootFamiliar", (49.481, "Attack"), (50.061, "Dead"));
                s.Host.Add(New(49.936, "hp", "e900", "0"));
                s.Guest.Add(New(49.945, "hp", "e900", "0"));
                s.Host.Add(New(49.931, "atk", "990", "e900", "OrbShootFamiliarAttack", "0.00", "5.00"));
                s.Host.Add(New(49.931, "prj", "990", "e900", "EnemyFireball", "0.00", "5.00", "4-4-4-4", "Actor"));
                for (int i = 0; i < balls; i++)
                {
                    s.Guest.Add(New(50.011 + 0.02 * i, "atk", "99" + (3 + i), "e900", "OrbShootFamiliarAttack", "0.00", "5.00"));
                    s.Guest.Add(New(50.011 + 0.02 * i, "prj", "99" + (3 + i), "e900", "EnemyFireball", "0.00", "5.00", "4-4-4-4", "Actor"));
                }
                Check(what, clean, s, "prj", "EnemyFireball");
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // The rules of LongRuns2.cs: each case as playthrough-fire 2026-12-28_18-25-11 or -hard 18-30-35 recorded it, and beside it those that stay faults.
    internal static class LongRun2Tests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };
        private static Ev Long(double end, int ms) => New(end, "feel", "-", "hitchMs", ms + ".00");

        private static void Check(string what, bool clean, Session s, string rule, string kind, string says = "")
        {
            foreach (var list in new[] { s.Host, s.Guest })
            {
                var sorted = list.OrderBy(e => e.T).ToList();
                list.Clear();
                list.AddRange(sorted);
            }
            var rules = Rules.Load();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), rules);
            var found = c.Mismatches.Where(m => m.Kind == kind && m.Text.Contains(says)).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: {rule} counted, of {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
        }

        private static void Enemy(List<Ev> side, string prefab, params (double At, string State)[] states)
        {
            side.Add(New(48, "esp", "900", prefab, "1.00", "2.00"));
            side.Add(New(48.5, "est", "900", "Stand"));
            foreach (var (at, state) in states) side.Add(New(at, "est", "900", state));
            for (double t = 48.1; t < 56; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", states.LastOrDefault(x => x.At <= t).State ?? "Stand"));
        }

        private static void Steps(List<Ev> side, string slot, params (double At, string State)[] states)
        {
            side.RemoveAll(e => e.Kind == "wst" && e.Key == slot && e.T >= Session.T0 + 49000 && e.T < Session.T0 + 52000);
            foreach (var (at, state) in states) side.Add(New(at, "wst", slot, state, "-"));
        }

        [Test]
        private static void ThePillarsLastBlowBeforeTheNewsOfTheDeath()
        {
            foreach (var (what, died, heard, clean) in new[] { ("as recorded", 51.70, 51.83, true), ("the host's lived on", 52.3, 52.4, false), ("heard before", 51.70, 51.75, false), ("long dead", 51.4, 51.83, false) })
            {
                const string Cluster = "FinalBossSuperCluster";
                var s = new Session();
                Enemy(s.Host, "FinalBoss", (50, Cluster), (died, "Dead"));
                Enemy(s.Guest, "FinalBoss", (50.1, Cluster), (heard, "Dead"));
                s.Host.Add(New(51.4 > died ? 51.3 : 51.35, "atk", "1", "-", Cluster, "1.00", "2.00"));
                s.Guest.Add(New(51.45, "atk", "1", "-", Cluster, "1.00", "2.00"));
                s.Guest.Add(New(51.78, "atk", "2", "-", Cluster, "1.50", "5.00"));
                Check(what, clean, s, "StruckOnceMoreBeforeTheNews", "atk");
            }
        }

        // boss-sync-last3 2026-12-30_19-52-16, 20.4 s, by its own numbers from his attack on.
        [Test]
        private static void TheBeamsLastBlowBeforeTheNewsOfTheDeath()
        {
            foreach (var (what, lastBlow, gone, alsoThere, touched, clean) in new[]
            {
                ("as recorded", 51.326, 51.253, false, 50.847, true), ("the host's was over before he fell", 51.326, 51.150, false, 50.847, false),
                ("the host's had touched long before, so its blow was due", 51.326, 51.253, false, 50.713, false), ("after the news of the death", 51.420, 51.253, false, 50.847, false),
                ("a third blow of the same beam", 51.326, 51.253, true, 50.847, false)
            })
            {
                const string Beam = "FinalBossSuperBeam";
                var s = new Session();
                Enemy(s.Host, "FinalBoss", (50, Beam), (50.877, "Dash"), (51.052, "FinalBossSuperLunge"), (51.219, "Dead"));
                Enemy(s.Guest, "FinalBoss", (50.143, Beam), (51.022, "Dash"), (51.206, "FinalBossSuperLunge"), (51.381, "Dead"));
                s.Host.Add(New(50.712, "atk", "162", "-", Beam, "-3.56", "2.95"));
                if (alsoThere) s.Host.Add(New(51.180, "atk", "163", "-", Beam, "-3.56", "2.95"));
                s.Host.Add(New(gone, "went", "a162", "-3.56", "2.95"));
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(touched + (side == s.Host ? 0 : 0.01), "hit", "w0", "5", "0", "-"));
                s.Guest.Add(New(50.859, "atk", "158", "-", Beam, "-3.55", "2.95"));
                if (alsoThere) s.Guest.Add(New(51.250, "atk", "160", "-", Beam, "-3.55", "2.95"));
                s.Guest.Add(New(lastBlow, "atk", "163", "-", Beam, "-3.55", "2.95"));
                Check(what, clean, s, "StruckOnceMoreBeforeTheNews", "atk");
            }
        }

        [Test]
        private static void ASoundOfTheLastFramesOfAnAttack()
        {
            foreach (var (what, onHost, there, here, at, clean) in new[]
            {
                ("the archer's", false, 0.252, 0.264, 0.260, true), ("the boss's swing", true, 0.315, 0.281, 0.284, true),
                ("no archer has that sound", false, 0.252, 0.264, 0.260, false), ("the host's lasted as long", false, 0.264, 0.264, 0.260, false), ("in the middle of it", false, 0.252, 0.400, 0.260, false)
            })
            {
                var s = new Session();
                Enemy(s.Host, "Archer", (50, "Attack"), (50 + there, "Hurt"), (50.8, "Stand"), (54, "Attack"), (54.8, "Stand"));
                Enemy(s.Guest, "Archer", (50.05, "Attack"), (50.05 + here, "Hurt"), (50.85, "Stand"), (54.02, "Attack"), (54.82, "Stand"));
                if (!what.StartsWith("no archer")) foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(54.3, "snd", "99998", "ArcherAttackWindup", "1.00", "2.00", "1", "0", "0"));
                (onHost ? s.Host : s.Guest).Add(New((onHost ? 50 : 50.05) + at, "snd", "99999", "ArcherAttackWindup", "1.00", "2.00", "1", "0", "0"));
                Check(what, clean, s, "DueAsItsAttackEnded", "snd");
            }
        }

        // playthrough-rush 2026-12-29_01-46-54, 318.2 s: the news of the boss's standing took 86 ms, that of the blow 6.
        [Test]
        private static void ASwingDueInTheFrameOfTheBlow()
        {
            foreach (var (what, began, lasted, next, sounds, clean) in new[]
            {
                ("as recorded", 0.086, 0.283, "Hurt", 0.282, true), ("it stood on there", 0.086, 0.383, "Hurt", 0.282, false), ("two frames after it was due", 0.046, 0.318, "Hurt", 0.282, false),
                ("no blow", 0.086, 0.283, "Ready", 0.282, false), ("as long as the host's", 0.0, 0.364, "Hurt", 0.350, false)
            })
            {
                var s = new Session();
                Enemy(s.Host, "AirBoss", (50, "Idle"), (50.364, next), (51.5, "Stand"));
                Enemy(s.Guest, "AirBoss", (50 + began, "Idle"), (50 + began + lasted, next), (51.5, "Stand"));
                s.Host.Add(New(50 + sounds, "snd", "99999", "HeavySwing", "1.50", "5.59", "1", "0", "0"));
                Check(what, clean, s, "DueAsItsAttackEnded", "snd");
            }
        }

        [Test]
        private static void TheTornadoThatLivedAFrameLess()
        {
            foreach (var (what, lived, clean) in new[] { ("as recorded", 0.022, true), ("as long as the host's", 0.045, false) })
            {
                const string Dash = "AirBossTornadoDash";
                var s = new Session();
                Enemy(s.Host, "AirBoss", (48.6, Dash), (49.1, "Stand"), (53, Dash), (53.346, "Dead"));
                Enemy(s.Guest, "AirBoss", (48.62, Dash), (49.12, "Stand"), (53.08, Dash), (53.431, "Dead"));
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(48.7, "snd", "99998", "TornadoLoop", "1.00", "3.25", "1", "0", "0"));
                s.Host.Add(New(53.315, "atk", "1", "-", Dash, "1.00", "3.25"));
                s.Guest.Add(New(53.431 - lived, "atk", "1", "-", Dash, "1.00", "3.25"));
                s.Host.Add(New(53.3455, "snd", "99999", "TornadoLoop", "1.00", "3.25", "1", "0", "0"));
                Check(what, clean, s, "DueAsItsAttackEnded", "snd");
            }
        }

        [Test]
        private static void ThePortalInALongFrame()
        {
            foreach (var (what, frame, portal, clean) in new[] { ("as recorded", 195, true, true), ("no long frame", 60, true, false), ("no portal there", 195, false, false) })
            {
                var s = new Session();
                s.Host.Add(New(50, "cos", "1", "TeleportEffect", "0.00", "38.00"));
                if (portal) s.Guest.Add(New(50.06, "cos", "1", "TeleportEffect", "0.00", "38.00"));
                s.Host.Add(New(50.193, "snd", "99999", "ExitPortal", "0.00", "0.00", "0", "0", "0"));
                s.Host.Add(Long(50.195, frame));
                Check(what, clean, s, "OfAPortalInALongFrame", "snd");
            }
        }

        [Test]
        private static void ThePortalThatACopyHadLeft()
        {
            foreach (var (what, frame, farthest, own, heard, clean) in new[]
            {
                ("as recorded", 94, 23.37, 22.85, true, true), ("no long frame", 40, 23.37, 22.85, true, false), ("the copy was never further out", 94, 23.12, 22.85, true, false),
                ("the host's wizard was out there too", 94, 23.37, 23.30, true, false), ("the first time that it shines", 94, 23.37, 22.85, false, false), ("the copy went far away", 94, 25.00, 22.85, true, false)
            })
            {
                static string At(double y) => y.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                    if (heard) side.Add(New(46, "snd", "1286", "PortalShine", "0.00", "22.00", "1", "1", "0"));
                s.Guest.Add(Long(49.35, frame));
                foreach (var (t, copy) in new[] { (49.3, 21.14), (49.43, farthest), (49.66, Math.Min(farthest, 23.23)), (49.78, Math.Min(farthest, 23.16)), (49.88, 23.10), (49.99, 23.04) })
                {
                    s.Guest.Add(New(t, "wiz", "3", "0.00", At(copy), "500", "UseEarthAxeBasic", "0", "ForehandUp"));
                    s.Host.Add(New(t + 0.01, "wiz", "3", "0.00", At(t < 49.4 ? 21.14 : own), "500", "UseEarthAxeBasic", "0", "ForehandUp"));
                }
                s.Guest.Add(New(49.86, "snd", "1314", "PortalShine", "0.00", "22.00", "1", "1", "0"));
                Check(what, clean, s, "OfAPortalItsCopyHadLeft", "snd");
            }
        }

        [Test]
        private static void TwoBlowsAtOneCrate()
        {
            foreach (var (what, breaks, blow, clean) in new[] { ("as recorded", 50.0, "ImpactAir", true), ("the host's stands", 0, "ImpactAir", false), ("another sound for the same blow", 50.0, "", false) })
            {
                var s = new Session();
                s.Host.Add(New(50, "snd", "99990", "ImpactAir", "216.00", "-279.00", "1", "0", "0"));
                if (breaks > 0) s.Host.Add(New(breaks, "cos", "1", "WoodBreakEffect", "216.00", "-279.00"));
                s.Guest.Add(New(50.014, "snd", "99990", "ImpactFire", "216.00", "-279.00", "1", "0", "0"));
                if (blow != "") s.Guest.Add(New(50.015, "snd", "99991", blow, "216.00", "-279.00", "1", "0", "0"));
                s.Guest.Add(New(50.016, "cos", "1", "WoodBreakEffect", "216.00", "-279.00"));
                Check(what, clean, s, "OnWhatAnotherBlowBrokeOnTheHost", "snd");
            }
        }

        // Fire on the left and earth on the right for the guest, earth on the left and ice on the right for the host.
        [Test]
        private static void TheWeaponsLeftOverBreakIcicles()
        {
            foreach (var (what, weapons, breaks, struck, clean) in new[]
            {
                ("as recorded", 3, true, true, true), ("only two let go", 2, true, true, false), ("the guest's icicles stand", 3, false, true, false), ("nothing struck them on the guest", 3, true, false, false)
            })
            {
                var s = new Session();
                foreach (var (side, late) in new[] { (s.Host, 0.05), (s.Guest, 0.0) })
                    for (int i = 0; i < weapons; i++) side.Add(New(49.7 + late, "atk", (700 + i).ToString(), "w1", "UseChaosWeapons", $"{i}.00", "3.40"));
                void Blow(System.Collections.Generic.List<Ev> side, double t, string sound, string x)
                {
                    bool guest = side == s.Guest;
                    if (!guest || struck) side.Add(New(t, "snd", "99990", sound, x, "20.75", "1", "0", "0"));
                    if (!guest || breaks) side.Add(New(t + 0.001, "cos", "99990", "IcicleBreakEffect", x, "20.40", "1.00", "90", "4-4-4-4", "Actor"));
                }
                Blow(s.Guest, 50.05, "ImpactFire", "-2.00");
                Blow(s.Guest, 50.1, "ImpactEarth", "2.00");
                Blow(s.Host, 50.11, "ImpactIce", "2.00");
                Blow(s.Host, 50.14, "ImpactEarth", "-2.00");
                Check(what, clean, s, "OnWhatOneOfTheWeaponsBroke", "snd");
            }
        }

        // spells-chaos 2026-12-31_00-37-43, 56.2 s: the icicle at -7, 29, by its own numbers from the host's lightning blow on.
        [Test]
        private static void OneMoreBlowBeforeTheShockBreaksIt()
        {
            foreach (var (what, struckHere, struckThere, hostBroke, hostsOther, guestBroke, clean) in new[]
            {
                ("as recorded", true, true, 0.015, "", 0.020, true), ("the guest's stands", true, true, 0.015, "", 0.0, false), ("the host's stands", true, true, 0.0, "", 0.020, false),
                ("no lightning on the guest", false, true, 0.015, "", 0.020, false), ("no lightning on the host", true, false, 0.015, "", 0.020, false),
                ("the host's broke of another blow", true, true, 0.015, "ImpactChaos", 0.020, false), ("the host's broke later than a shock takes", true, true, 0.080, "", 0.085, false),
                ("the guest's broke before the blow", true, true, 0.015, "", 0.010, false)
            })
            {
                var s = new Session();
                if (struckThere) s.Host.Add(New(50, "cos", "99990", "LightningHitEffect", "-7.00", "29.75", "2.00", "90", "4-4-4-4", "Effect"));
                if (hostsOther != "") s.Host.Add(New(50.014, "snd", "99990", hostsOther, "-7.00", "29.75", "1", "0", "0"));
                if (hostsOther != "") s.Guest.Add(New(50.014, "snd", "99990", hostsOther, "-7.00", "29.75", "1", "0", "0"));
                if (hostBroke > 0) s.Host.Add(New(50 + hostBroke, "hid", "-", "IcicleBreakEffect", "-7.00", "29.40"));
                if (struckHere) s.Guest.Add(New(49.983, "cos", "99990", "LightningHitEffect", "-7.00", "29.75", "2.00", "90", "4-4-4-4", "Effect"));
                s.Guest.Add(New(50.018, "snd", "99991", "ImpactIce", "-7.00", "29.75", "1", "0", "0"));
                if (guestBroke > 0) s.Guest.Add(New(50 + guestBroke, "hid", "-", "IcicleBreakEffect", "-7.00", "29.40"));
                Check(what, clean, s, "StruckOnceMoreBeforeItsShock", "snd");
            }
        }

        // at-rest-8-versus 2026-12-31_00-34-13, 63.5 s, by its own numbers.
        [Test]
        private static void OneMoreBlowBeforeTheShockBreaksTheCandelabrum()
        {
            foreach (var (what, debrisAt, clean) in new[] { ("as recorded", "-11.70", true), ("another thing broke on the guest", "-12.60", false) })
            {
                var s = new Session();
                s.Host.Add(New(50, "cos", "99990", "LightningHitEffect", "9.00", "-12.25", "2.00", "90", "4-4-4-4", "Effect"));
                s.Host.Add(New(50.017, "cos", "99991", "MetalDebrisEmitter", "9.00", "-11.70", "1.00", "90", "2-2-2-4", "Actor"));
                s.Guest.Add(New(49.974, "cos", "99990", "LightningHitEffect", "9.00", "-12.25", "2.00", "90", "4-4-4-4", "Effect"));
                s.Guest.Add(New(49.989, "snd", "99991", "ImpactAir", "9.00", "-12.25", "1", "0", "0"));
                s.Guest.Add(New(49.992, "cos", "99991", "MetalDebrisEmitter", "9.00", debrisAt, "1.00", "90", "2-2-2-4", "Actor"));
                Check(what, clean, s, "StruckOnceMoreBeforeItsShock", "snd");
            }
        }

        [Test]
        private static void ACopyThatRanOnWhileTheHostStoodStill()
        {
            foreach (var (what, frame, x, y, clean) in new[]
            {
                ("as recorded", 148, 0.1, -4.2, true), ("no long frame", 60, 0.1, -4.2, false), ("further than the frame", 148, 0.1, -5.2, false), ("aside of the way", 148, 1.7, -3.9, false)
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(48, "esp", "900", "Ghoul", "0.00", "2.00"));
                    side.Add(New(48.1, "est", "900", "Chase"));
                    for (double t = 48.2; t < 49.95; t += 0.1) side.Add(New(t, "ene", "900", "0.00", "0.00", "90", "Chase", "3", "Run"));
                }
                s.Host.Add(New(50, "ene", "900", "0.00", "0.00", "90", "Chase", "3", "Run"));
                s.Host.Add(New(50.16, "ene", "900", "0.00", "-2.10", "90", "Chase", "3", "Run"));
                s.Host.Add(Long(50.44, frame));
                s.Guest.Add(New(50.42, "ene", "900", x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), y.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), "90", "Chase", "1", "Run"));
                foreach (var side in new[] { s.Host, s.Guest })
                    for (double t = 50.45; t < 52; t += 0.1) side.Add(New(t, "ene", "900", "1.30", "-1.10", "90", "Chase", "1", "Run"));
                Check(what, clean, s, "RanOnThroughALongFrame", "ene");
            }
        }

        [Test]
        private static void StepsBetweenCastsOfAnOverloadedGame()
        {
            foreach (var (what, frames, run, clean) in new[] { ("as recorded", 6, 0.232, true), ("one long frame", 1, 0.232, false), ("a long run", 6, 0.4, false) })
            {
                var s = new Session();
                Steps(s.Host, "0", (50, "WindSlashBasic"), (50.4, "Run"), (50.4 + run, "Idle"), (50.5 + run, "ShootFireArc"), (51.4, "Idle"));
                Steps(s.Guest, "0", (50.02, "WindSlashBasic"), (50.38 + run, "Idle"), (50.55 + run, "ShootFireArc"), (51.42, "Idle"));
                for (int i = 0; i < frames; i++) s.Guest.Add(Long(50.1 + i * 0.13, 100));
                Check(what, clean, s, "BetweenCastsInManyLongFrames", "wst");
            }
        }

        [Test]
        private static void AStepBeforeWhichTheOtherScreensCastWasLate()
        {
            foreach (var (what, frame, step, clean) in new[] { ("as recorded", 103, 0.052, true), ("no long frame", 20, 0.052, false), ("longer than it was late", 103, 0.14, false) })
            {
                var s = new Session();
                Steps(s.Guest, "1", (50, "ShootFireArc"), (50.6, "Run"), (50.6 + step, "AirSpinBasic"), (51.4, "Idle"));
                Steps(s.Host, "1", (50.1, "ShootFireArc"), (50.612 + step, "AirSpinBasic"), (51.412, "Idle"));
                s.Host.Add(Long(50.095, frame));
                Check(what, clean, s, "MadeUpForALateCast", "wst");
            }
        }

        // swing-turn 2026-12-30_10-39-03: the host's game stood still for 507 ms, and went on a press behind.
        [Test]
        private static void ADelayCarriedFromCastToCast()
        {
            foreach (var (what, frame, step, stood, later, clean) in new[]
            {
                ("as recorded", 507, 0.075, 0.0, 0.115, true), ("no long frame", 20, 0.075, 0.0, 0.115, false), ("longer than it was late", 507, 0.16, 0.0, 0.115, false),
                ("the host's had stood in between", 507, 0.075, 0.06, 0.115, false), ("the delay grew again", 507, 0.075, 0.0, 0.4, false)
            })
            {
                var s = new Session();
                Steps(s.Guest, "1", (49.2, "UseMortalCoil"), (49.925, "UseShockDragon"), (50.174, "UseMortalCoil"), (51.086, "UseShockDragon"), (51.819 - step, "Idle"), (51.819, "UseMortalCoil"));
                var host = new List<(double, string)> { (49.7, "UseMortalCoil"), (50.207, "UseShockDragon"), (50.455, "UseMortalCoil"), (51.086 + later, "UseShockDragon"), (51.846, "UseMortalCoil") };
                if (stood > 0) host.Insert(3, (51.086 + later - stood, "Run"));
                Steps(s.Host, "1", host.ToArray());
                s.Host.Add(Long(49.71, frame));
                Check(what, clean, s, "MadeUpForACarriedDelay", "wst");
            }
        }

        // soak-versus-4p 2026-12-29_22-02-09, 778.9, 1236.7 and 1830.5 s: the host's wizard flinched anew at a blow, and the guest had a long frame.
        // moments-random-versus 2026-12-30_23-32-58, 78.1 s: a blow in every frame.
        [Test]
        private static void AFlinchInALongFrameIsSeenLateOrNotAtAll()
        {
            foreach (var (what, blowThere, frame, pictures, clean) in new[]
            {
                ("the blow came late", 50.377, 683, "late", true), ("late without a long frame", 50.377, 20, "late", false), ("another blow", -1, 683, "late", false),
                ("only the picture came late", 49.991, 397, "late", true), ("later than that frame", 49.500, 397, "late", false),
                ("two blows in one frame", 50.016, 286, "unseen", true), ("a blow in every frame", 50.016, 20, "unseen", true), ("the picture really went on", 50.016, 286, "on", false), ("it went on, no long frame", 50.016, 20, "on", false),
                ("not told of the blow", -1, 20, "unseen", false),
                ("the next blows came at once", 50.377, 683, "glimpses", true), ("the next blows, no long frame", 50.377, 20, "glimpses", false)
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "pic" && e.Key == "w1" && e.T >= Session.T0 + 48500 && e.T < Session.T0 + 51500);
                void Flinch(List<Ev> on, double end, string rounds, int ms, int real) => on.Add(New(end, "pic", "w1", "HurtRight", "0.00", rounds, ms.ToString(), real.ToString(), "1.00", "250"));
                Flinch(s.Host, 50.000, "1.90", 480, 500);
                Flinch(s.Host, 50.700, "2.80", 700, 700);
                s.Host.Add(New(50.000, "blow", "1", "77", "stuns"));
                if (pictures == "late")
                {
                    Flinch(s.Guest, 50.380, "1.90", 480, 880);
                    Flinch(s.Guest, 50.780, "1.60", 400, 400);
                }
                else if (pictures == "glimpses")
                {
                    Flinch(s.Guest, 49.622, "1.00", 122, 122);
                    Flinch(s.Guest, 50.380, "0.17", 42, 758);
                    for (int i = 1; i <= 4; i++) Flinch(s.Guest, 50.380 + 0.074 * i, "0.30", 74, 74);
                }
                else Flinch(s.Guest, 50.700, pictures == "on" ? "4.80" : "2.60", 1200, 1200);
                s.Guest.Add(New(blowThere < 0 ? 50.377 : blowThere, "blow", "1", blowThere < 0 ? "78" : "77", "stuns"));
                s.Guest.Add(Long(pictures is "late" or "glimpses" ? 50.392 : 50.033, frame));
                if (pictures == "glimpses") s.Guest.Add(Long(50.422, Math.Min(frame, 84))); // the next one was long too, and so the first counts as over at 50.338
                Check(what, clean, s, "FlinchedAtTheSameBlow", "pic", "began again");
            }
        }

        // swing-turn 2026-12-30_10-39-03, 119.8 and 120.3 s: the second of two swings to one side, and the next one to the other.
        [Test]
        private static void SwingsWhileTheHostStoodStillAndAfterIt()
        {
            foreach (var (what, slot, frame, side, clean) in new[]
            {
                ("as recorded", "1", 507, "Down", true), ("no long frame", "1", 20, "Down", false), ("the host's never swung to that side", "1", 507, "Up", false),
                ("a second swing in the frame", "0", 507, "", true), ("a second swing, no long frame", "0", 20, "", false)
            })
            {
                var s = new Session();
                Steps(s.Guest, slot, (49.2, "UseMortalCoil"), (49.925, "UseShockDragon"), (50.174, "UseMortalCoil"));
                Steps(s.Host, slot, (49.725, "UseMortalCoil"), (50.207, "UseShockDragon"), (50.455, "UseMortalCoil"));
                s.Host.Add(Long(49.738, frame));
                void Swings(List<Ev> on, params (double End, string Clip, double From, double To, int Ms, int Real)[] all)
                {
                    on.RemoveAll(e => e.Kind == "pic" && e.Key == "w" + slot && e.T >= Session.T0 + 48500 && e.T < Session.T0 + 51000);
                    foreach (var p in all)
                        on.Add(New(p.End, "pic", "w" + slot, p.Clip, p.From.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), p.To.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), p.Ms.ToString(), p.Real.ToString(), "0.00", p.Clip.StartsWith("Idle") ? "17" : "500"));
                }
                if (slot == "1")
                {
                    Swings(s.Guest, (48.938, "BackhandDown", 0.30, 1.03, 365, 381), (48.954, "IdleDown", 0.00, 0.00, 0, 16), (49.270, "ForehandUp", 0.10, 0.60, 248, 316), (49.469, "ForehandUp", 0.10, 0.55, 233, 199), (49.847, "BackhandUp", 0.30, 1.02, 359, 378), (49.928, "IdleUp", 0.00, 3.93, 66, 81), (50.194, "ForehandDown", 0.10, 0.60, 248, 266), (50.441, "ForehandDown", 0.10, 0.53, 233, 247));
                    Swings(s.Host, (48.970, "BackhandDown", 0.30, 1.03, 364, 381), (48.986, "IdleDown", 0.00, 0.00, 0, 16), (49.745, "ForehandUp", 0.10, 1.22, 562, 759), (49.993, "ForehandUp", 0.10, 0.53, 232, 248), (50.210, "BackhandUp", 0.30, 0.70, 200, 217), (50.474, "Forehand" + side, 0.10, 0.60, 248, 264));
                    Check(what, clean, s, "SwungLaterByACarriedDelay", "pic", "to another side");
                }
                else
                {
                    Swings(s.Guest, (48.970, "BackhandDown", 0.30, 1.03, 365, 381), (48.987, "IdleDown", 0.00, 0.00, 0, 17), (49.436, "ForehandUp", 0.10, 0.89, 394, 449), (49.651, "ForehandUp", 0.10, 0.53, 199, 215), (50.027, "BackhandUp", 0.30, 1.02, 359, 376));
                    Swings(s.Host, (48.953, "BackhandDown", 0.30, 1.03, 364, 381), (48.970, "IdleDown", 0.00, 0.00, 0, 16), (49.739, "ForehandUp", 0.10, 0.60, 249, 770), (49.862, "ForehandUp", 0.30, 0.54, 119, 123), (50.243, "BackhandUp", 0.30, 1.03, 364, 381));
                    Check(what, clean, s, "BeganAgainAfterTheHostStoodStill", "pic", "began again");
                }
            }
        }

        // moments-random-fight 2026-12-31_01-03-25, 182.7 s.
        [Test]
        private static void ARowOfCastsThatCameLaterByALongFrameOfTheHost()
        {
            foreach (var (what, frame, late, last, blow, clean) in new[]
            {
                ("as recorded", 106, 0.127, "UseWhirlingAxe", "Hurt", true), ("no long frame", 20, 0.127, "UseWhirlingAxe", "Hurt", false), ("later than that frame took", 60, 0.127, "UseWhirlingAxe", "Hurt", false),
                ("the guest's lasted as long", 106, 0.100, "UseWhirlingAxe", "Hurt", false), ("another cast", 106, 0.127, "UseWindSlam", "Hurt", false), ("no blow ended it", 106, 0.127, "UseWhirlingAxe", "Dash", false)
            })
            {
                var s = new Session();
                Steps(s.Host, "0", (49.0, "Idle"), (50, "UseRockThrowBasic"), (50.193, "UseWindSeekers"), (50.574, "UseWhirlingAxe"), (51.021, "Idle"), (51.139, blow), (51.435, "Idle"));
                Steps(s.Guest, "0", (49.0, "Idle"), (50 + late, "UseRockThrowBasic"), (50.193 + late, "UseWindSeekers"), (50.574 + late, last), (51.143, blow), (51.441, "Idle"));
                s.Host.Add(Long(50.119, frame));
                s.Host.ByTime();
                Check(what, clean, s, "StoodAfterARowThatALongFrameHeldUp", "wst");
            }
        }

        [Test]
        private static void AStepOfWhichNoGlimpseWasLeft()
        {
            foreach (var (what, step, next, clean) in new[] { ("as recorded", 0.052, 0.032, true), ("a longer one", 0.090, 0.032, false), ("the guest's cast came later", 0.052, 0.070, false) })
            {
                var s = new Session();
                Steps(s.Host, "0", (50, "ShootFireArc"), (50.6, "Idle"), (50.6 + step, "AirSpinBasic"), (51.4, "Idle"));
                Steps(s.Guest, "0", (50, "ShootFireArc"), (50.6 + next, "AirSpinBasic"), (51.42, "Idle"));
                Check(what, clean, s, "LessThanAGlimpseLeft", "wst");
            }
        }

        private static Ev Picture(double end, string clip, string from, string to, int ms, int whole) =>
            New(end, "pic", "e900", clip, from, to, ms.ToString(), ms.ToString(), "0.00", whole.ToString());

        // moments-random 2026-12-31_00-53-32, 140.5 s.
        [Test]
        private static void AFlinchBegunAnewUnseenIsNotASlowOne()
        {
            foreach (var (what, onHost, onGuest, rounds, clean) in new[]
            {
                ("as recorded", 50.174, 50.176, "0.20", true), ("the host's was not struck again", -1, 50.176, "0.20", false), ("struck again too early for it", 50.060, 50.062, "0.20", false),
                ("the guest knows of no such blow", 50.174, -1, "0.20", false), ("it did not go on after the blow", 50.174, 50.176, "0.02", false)
            })
            {
                var s = new Session();
                (double, string)[] States(double from, double again) => again < 0 ? new[] { (from, "Hurt"), (50.6, "Stand") } : new[] { (from, "Hurt"), (again, "Hurt"), (50.6, "Stand") };
                Enemy(s.Host, "WindKnight", States(50.0, onHost));
                Enemy(s.Guest, "WindKnight", States(50.002, onGuest));
                s.Host.Add(Picture(50.243, "Hurt", "0.00", rounds, 243, 250));
                s.Guest.Add(Picture(50.232, "Hurt", "0.00", "0.86", 230, 250));
                Check(what, clean, s, "StruckAgainUnseen", "pic");
            }
        }

        [Test]
        private static void AKnightStruckAgainAndAgainInLongFrames()
        {
            foreach (var (what, struck, frame, clean) in new[] { ("as recorded", true, 113, true), ("no long frame", true, 20, false), ("the host's was not struck again", false, 113, false) })
            {
                var s = new Session();
                Enemy(s.Host, "WindKnight", struck ? new[] { (50, "Hurt"), (50.4, "Hurt"), (50.8, "Stand") } : new[] { (50.0, "Hurt"), (50.8, "Stand") });
                Enemy(s.Guest, "WindKnight", (50.02, "Hurt"), (50.42, "Hurt"), (50.82, "Stand"));
                s.Host.Add(Picture(50.8, "Hurt", "0.00", "1.04", 800, 250));
                s.Guest.Add(Picture(50.42, "Hurt", "0.00", "1.60", 400, 250));
                s.Guest.Add(Picture(50.82, "Hurt", "0.00", "1.60", 400, 250));
                s.Host.Add(Long(50.43, frame));
                Check(what, clean, s, "FlinchedAnewInLongFrames", "pic");
            }
        }

        [Test]
        private static void TheGhoulsSecondStrokeInAnOverloadedGame()
        {
            // Not at 50 s: the session's slow motion is there, and that may put a picture off as well.
            foreach (var (what, frame, late, clean) in new[] { ("as recorded", 212, 0.381, true), ("no long frame", 20, 0.381, false), ("later than that", 212, 0.6, false) })
            {
                var s = new Session();
                Enemy(s.Host, "GhoulLarge", (52.5, "Attack"));
                Enemy(s.Guest, "GhoulLarge", (52.52, "Attack"));
                foreach (var (side, later, longest) in new[] { (s.Host, 0.0, 0), (s.Guest, late, frame) })
                {
                    side.Add(Picture(53.7 + later, "AttackRight2", "0.33", "0.66", 170, 500));
                    side.Add(Picture(55.3, "AttackRight2", "0.55", "3.77", (int)(1600 - later * 1000), 500));
                    side.Add(New(53.8, "feel", "-", "frameMs", longest + ".00"));
                }
                Check(what, clean, s, "PutOnLateInLongFrames", "pic");
            }
        }

        [Test]
        private static void TheScytheWhoseWindUpFellIntoOneFrame()
        {
            foreach (var (what, state, ms, clean) in new[] { ("as recorded", "FinalBossSuperScythe", 331, true), ("another attack", "FinalBossSuperBeam", 331, false), ("shorter", "FinalBossSuperScythe", 270, false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) Enemy(side, "FinalBoss", (49.5, state), (50.4, "Stand"));
                s.Host.Add(Picture(50.4, "ForehandDown", "0.50", "0.90", 337, 500));
                s.Guest.Add(Picture(50.4, "ForehandDown", "0.00", "0.93", ms, 500));
                Check(what, clean, s, "PutOnByTheScythe", "pic");
            }
        }

        // moments-random 2026-12-30_20-39-04, 317.4 s: thrown at 316.7 from (-0.05, 32.2).
        [Test]
        private static void TheLeavesOfABolas()
        {
            foreach (var (what, thrown, frame, over, x, y, struck, onHost, clean) in new[]
            {
                ("as recorded", "PoisonBolasProjectile", 187, 50.017, 3.73, 44.57, false, true, true), ("a frame at the end of its flight", "PoisonBolasProjectile", 72, 49.755, 3.73, 44.57, false, true, true),
                ("no long frame", "PoisonBolasProjectile", 0, 50.017, 3.73, 44.57, false, true, false), ("in the middle of its flight", "PoisonBolasProjectile", 72, 49.5, 3.73, 44.57, false, true, false),
                ("on the screen where it flew less far", "PoisonBolasProjectile", 187, 50.017, 3.73, 44.57, false, false, false), ("further than that frame explains", "PoisonBolasProjectile", 40, 50.017, 3.1, 42.5, false, true, false),
                ("beside its way", "PoisonBolasProjectile", 187, 50.017, 6.6, 46.0, false, true, false), ("it had struck somebody", "PoisonBolasProjectile", 187, 50.017, 3.73, 44.57, true, true, false),
                ("no bolas", "EarthBoomerang", 187, 50.017, 3.73, 44.57, false, true, false),
            })
            {
                var s = new Session();
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "wiz" && e.Key == "2");
                    side.Add(New(49.6, "wiz", "2", "-0.28", "31.44", "300", "UsePoisonBolas", "0", "ForehandUp"));
                    side.Add(New(48.35, "prj", "946", "w2", thrown, "1.72", "36.96", "4-4-4-4", "Effect"));
                    if (struck) side.Add(New(49.8, "hit", "e16390", "30", "0", "w2"));
                }
                if (frame > 0) (onHost ? s.Host : s.Guest).Add(Long(over, frame));
                string N(double at) => at.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                s.Host.Add(New(50, "cos", "901", "FallingLeafBurstEmitter", "4.41", "46.66", "1.00", "-90", "2-3-2-4", "OverlayDoodad"));
                s.Guest.Add(New(49.92, "cos", "901", "FallingLeafBurstEmitter", N(x), N(y), "1.00", "-90", "2-3-2-4", "OverlayDoodad"));
                Check(what, clean, s, "LeavesOfABolasWhoseTimeWasUpInALongFrame", "cos");
            }
        }

        // spells-earth+fps120 2026-12-31_21-10-11, 232.5 s: one of six thrown at 231.6 from (-6.25, 38.9), moved to this session's time.
        [Test]
        private static void ABolasAtAWallAsItsTimeRanOut()
        {
            foreach (var (what, thrown, crack, x, y, late, there, onHost, who, clean) in new[]
            {
                ("as recorded", "PoisonBolasProjectile", true, 16.60, 28.72, 0.0, false, false, false, true), ("stopped on the host", "PoisonBolasProjectile", true, 16.60, 28.72, 0.0, false, true, false, true),
                ("no crack where it stopped", "PoisonBolasProjectile", false, 16.60, 28.72, 0.0, false, false, false, false), ("beside its way", "PoisonBolasProjectile", true, 15.60, 33.5, 0.0, false, false, false, false),
                ("further than it flies in that time", "PoisonBolasProjectile", true, 20.60, 26.94, 0.0, false, false, false, false), ("its time was not up yet", "PoisonBolasProjectile", true, 16.60, 28.72, 0.15, false, false, false, false),
                ("it cracked there on both", "PoisonBolasProjectile", true, 16.60, 28.72, 0.0, true, false, false, false), ("somebody stands there", "PoisonBolasProjectile", true, 16.60, 28.72, 0.0, false, false, true, false),
                ("no bolas", "EarthBoomerang", true, 16.60, 28.72, 0.0, false, false, false, false),
            })
            {
                var s = new Session();
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(48.89, "prj", "946", "w2", thrown, "-6.25", "38.90", "4-4-4-4", "Effect"));
                var (stopped, flew) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                string N(double at) => at.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                if (crack) stopped.Add(New(49.773, "snd", "902", "VineWhip", "10.94", "31.25", "1", "0", "0", "-1.00"));
                if (there) flew.Add(New(49.76, "snd", "902", "VineWhip", "10.94", "31.25", "1", "0", "0", "-1.00"));
                if (who) stopped.Add(New(49.7, "ene", "16390", "10.90", "31.00", "140", "Hurt", "1", "Hurt"));
                stopped.Add(New(50.023, "cos", "901", "FallingLeafBurstEmitter", "10.94", "31.25", "1.00", "-90", "2-3-2-4", "OverlayDoodad"));
                flew.Add(New(49.99 + late, "cos", "901", "FallingLeafBurstEmitter", N(x), N(y), "1.00", "-90", "2-3-2-4", "OverlayDoodad"));
                Check(what, clean, s, "LeavesOfABolasAtAWallAsItsTimeRanOut", "cos");
            }
        }

        // tutorial-path-3p 2026-12-29_16-18-09, 29.6 s.
        [Test]
        private static void TheMuseumsBlastEndsInALongFrame()
        {
            foreach (var (what, scene, frame, over, far, clean) in new[]
            {
                ("as recorded", "Tutorial", 409, 50.001, 0.0, true), ("no long frame", "Tutorial", 0, 50.001, 0.0, false), ("a short one", "Tutorial", 60, 50.001, 0.0, false),
                ("one long over", "Tutorial", 409, 49.5, 0.0, false), ("on a floor", "Floor1", 409, 50.001, 0.0, false), ("one puff farther out", "Tutorial", 409, 50.001, 0.3, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(45, "scene", "-", scene));
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                if (frame > 0) s.Host.Add(Long(over, frame));
                void Puff(List<Ev> side, double t, string id, double x, double y) => side.Add(New(t, "cos", id, "SmokeEmitter",
                    x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), y.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), "2.00", "90", "0-0-0-1", "Trail"));
                Puff(s.Host, 50, "901", 82.21, -22.12);
                Puff(s.Host, 50, "902", 82.10, -24.35 - far);
                Puff(s.Host, 50, "903", 83.93, -23.55);
                Puff(s.Guest, 50.009, "901", 83.10, -21.52);
                Puff(s.Guest, 50.009, "902", 83.79, -23.65);
                Puff(s.Guest, 50.009, "903", 85.21, -22.25);
                Check(what, clean, s, "EndOfTheMuseumsBlastInALongFrame", "cos");
            }
        }

        // boss-sync-last3 2026-12-30_06-42-33, second recording, 18.6 s: the end of a dash between two samples of the host
        [Test]
        private static void TheEndOfABossesDashLiesBetweenTwoSamples()
        {
            foreach (var (what, x, y, state, picture, clean) in new[]
            {
                ("as in the run", 12.69, 154.16, "Dash", "DashRight", true), ("beside that way", 12.69, 156.2, "Dash", "DashRight", false), ("beyond its end", 15.5, 152.4, "Dash", "DashRight", false),
                ("it does not dash here", 12.69, 154.16, "Idle", "DashRight", false), ("the host's did not go on dashing", 12.69, 154.16, "Dash", "SlideRight", false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(48, "esp", "900", "FinalBoss", "8.24", "157.00"));
                    for (double t = 48.1; t < 50; t += 0.1) side.Add(New(t, "ene", "900", "8.24", "157.00", "222", "Idle", "0", "ForehandUp"));
                }
                s.Host.Add(New(50.001, "ene", "900", "8.24", "157.00", "222", "Idle", "0", "ForehandUp"));
                s.Host.Add(New(50.001, "est", "900", "Dash"));
                s.Host.Add(New(50.053, "ene", "900", "10.26", "155.71", "222", "Dash", "1", "DashRight"));
                s.Host.Add(New(50.136, "pic", "e900", picture, "0.00", "6.99", "117", "133", "0.00", "17"));
                s.Host.Add(New(50.169, "ene", "900", "11.61", "152.61", "222", "Dash", "1", "SlideRight"));
                s.Guest.Add(New(50.021, "ene", "900", "8.24", "157.00", "222", "Idle", "0", "ForehandUp"));
                s.Guest.Add(New(50.021, "est", "900", "Dash"));
                s.Guest.Add(New(50.137, "ene", "900", Session.N(x), Session.N(y), "222", state, "1", "DashRight"));
                s.Guest.Add(New(50.187, "ene", "900", "11.61", "152.60", "222", "Dash", "1", "SlideRight"));
                foreach (var side in new[] { s.Host, s.Guest })
                    for (double t = 50.3; t < 51; t += 0.1) side.Add(New(t, "ene", "900", "11.61", "152.61", "222", "Dash", "1", "SlideRight"));
                Check(what, clean, s, "OnTheHostsDashBetweenTwoSamples", "ene");
            }
        }

        // stun-edge 2026-12-30_07-33-57, 41.5 s
        [Test]
        private static void TheWavesOfADashWhosePressTheTestHeld()
        {
            // wave, ms: when the second one came after the dash; gone, ms: when the channel went; let: when the press was let go, 0 = it was never held
            foreach (var (what, effect, attack, wave, gone, let, blow, taken, clean) in new[]
            {
                ("as in the run", "AirWaveShockwave", "Dash", 116, 118, 92, 92, "1", true), ("nobody held the press", "AirWaveShockwave", "Dash", 116, 118, 0, 92, "1", false),
                ("after the channel was gone", "AirWaveShockwave", "Dash", 160, 118, 92, 92, "1", false), ("the channel went late", "AirWaveShockwave", "Dash", 116, 330, 92, 92, "1", false),
                ("it had ended by itself", "AirWaveShockwave", "Dash", 116, 118, 92, 92, "0", false), ("no blow as the press was let go", "AirWaveShockwave", "Dash", 116, 118, 92, 150, "1", false),
                ("something else", "RockBurst", "Dash", 116, 118, 92, 92, "1", false), ("of another dash", "AirWaveShockwave", "WaterDash", 116, 118, 92, 92, "1", false),
                ("the word 63 ms after the blow, with a frame of 36 ms (13-29-57, 43.4 s)", "AirWaveShockwave", "Dash", 122, 140, 77, 77, "1", true), ("the same without one", "AirWaveShockwave", "Dash", 122, 140, 77, 77, "1", false),
            })
            {
                var s = new Session(0);
                if (let > 0)
                {
                    s.Host.Add(New(49.985, "apart", "press", "1", "1"));
                    s.Host.Add(New(50 + let / 1000.0, "apart", "press", "1", "0"));
                }
                s.Host.Add(New(50 + blow / 1000.0, "wst", "1", "Hurt", "-"));
                s.Guest.Add(New(50.008 + blow / 1000.0, "wst", "1", "Hurt", "-"));
                s.Guest.Add(New(50, "atk", "900", "w1", attack, "1.00", "2.00"));
                if (let == 77) s.TripMs = 10;
                if (what.StartsWith("the word 63")) s.Guest.Add(New(50.12, "feel", "-", "frameMs", "35.50"));
                s.Guest.Add(New(50 + wave / 1000.0, "cos", "901", effect, "3.00", "2.00"));
                s.Guest.Add(New(50 + gone / 1000.0, "gone", "w1", "AirChannel", "Dash", Session.N(gone / 1000.0), taken));
                Check(what, clean, s, "WaveOfTheHeldDash", "cos");
            }
        }

        // stun-edge 2026-12-30_13-29-57, 43.5 s: the dash that the host refused had gone through a dummy on the guest; the host's spark is that of its own blow
        [Test]
        private static void TheSparkOfAHeldDashIsNoPartner()
        {
            foreach (var (what, x, here, there, taken, by, clean) in new[]
            {
                ("as in the run", 3.40, true, false, "1", "w1", true), ("the host had that blow too", 3.40, true, true, "1", "w1", false),
                ("nobody was struck", 3.40, false, false, "1", "w1", false), ("the one struck stood elsewhere", 6.90, true, false, "1", "w1", false),
                ("the dash ended by itself", 3.40, true, false, "0", "w1", false), ("another one's blow", 3.40, true, false, "1", "w0", false),
            })
            {
                var s = new Session(0) { TripMs = 10 };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    foreach (var e in side.Where(e => e.Kind == "cos").ToList()) side[side.IndexOf(e)] = New((e.T - Session.T0) / 1000.0, "cos", e.Key, e.F[0], e.F[1], e.F[2], "4.00", "90", "3-0-0-4", "Effect");
                    side.Add(New(48, "esp", "900", "Dummy", Session.N(x), "3.00"));
                    for (double t = 48.1; t < 52; t += 0.1) side.Add(New(t, "ene", "900", Session.N(x), "3.00", "500", "Idle", "0", "IdleDown"));
                }
                s.Host.Add(New(50, "cos", "901", "HitSparkEmitter", "1.69", "1.71", "4.00", "90", "3-0-0-4", "Effect"));
                s.Guest.Add(New(50.045, "cos", "901", "HitSparkEmitter", "3.40", "3.08", "4.00", "90", "4-4-4-4", "Effect"));
                if (here) s.Guest.Add(New(50.045, "hit", "e900", "5", "0", by));
                if (there) s.Host.Add(New(50.01, "hit", "e900", "5", "0", by));
                s.Host.Add(New(49.884, "apart", "press", "1", "1"));
                s.Host.Add(New(50, "apart", "press", "1", "0"));
                s.Host.Add(New(50, "wst", "1", "Hurt", "-"));
                s.Guest.Add(New(49.923, "atk", "902", "w1", "Dash", "1.31", "1.90"));
                s.Guest.Add(New(50.063, "gone", "w1", "AirChannel", "Dash", "0.14", taken));
                s.Guest.Add(New(50.046, "feel", "-", "frameMs", "35.50"));
                Check(what, clean, s, "SparkOfTheHeldDash", "cos", "HitSparkEmitter");
            }
        }

        // playthrough-earth 2026-12-29_20-50-34, 420.4 s
        [Test]
        private static void ADeadBodyIsOnTheWayWhereTheHostsSlid()
        {
            foreach (var (what, x, y, state, dies, restX, clean) in new[]
            {
                ("as in the run", 191.58, -282.86, "Dead", true, 188.29, true), ("beside that way", 191.58, -275.0, "Dead", true, 188.29, false), ("beyond its end", 186.0, -290.3, "Dead", true, 188.29, false),
                ("it lives here", 191.58, -282.86, "Hurt", true, 188.29, false), ("it lives on the host", 191.58, -282.86, "Dead", false, 188.29, false), ("the host's went elsewhere", 191.58, -282.86, "Dead", true, 201.0, false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(48, "esp", "900", "Knight", "194.46", "-279.04"));
                    for (double at = 48.1; at < 50.2; at += 0.1) side.Add(New(at, "ene", "900", "194.46", "-279.04", "0", at < 49.9 ? "Idle" : "Fall", "1", "Hurt"));
                }
                if (dies) s.Host.Add(New(50.184, "edie", "900"));
                s.Host.Add(New(50.775, "rest", "900", Session.N(restX), "-287.23"));
                s.Guest.Add(New(50.281, "ene", "900", Session.N(x), Session.N(y), "0", state, "1", "Hurt"));
                Check(what, clean, s, "OnTheWayOfTheHostsBody", "ene");
            }
        }
    }
}

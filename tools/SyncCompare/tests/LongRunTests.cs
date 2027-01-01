using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // What the long playthroughs of 2026-12-28 (version 636) showed and is no fault of the mod: each case as recorded, and beside it those that stay faults.
    internal static class LongRunTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static void Both(Session s, Action<List<Ev>> add)
        {
            add(s.Host);
            add(s.Guest);
        }

        // Of this kind nothing may be left, and the rule must have been counted, if clean; and the other way round.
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
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: {rule} counted");
        }

        private static void Enemy(List<Ev> side, params (double At, string State)[] states)
        {
            side.Add(New(48, "esp", "900", "FireBoss", "1.00", "2.00"));
            side.Add(New(48.5, "est", "900", "Stand"));
            foreach (var (at, state) in states) side.Add(New(at, "est", "900", state));
            for (double t = 48.1; t < 52; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", states.LastOrDefault(x => x.At <= t).State ?? "Stand"));
        }

        private static Ev Sound(double t, string name, string x = "3.00", string y = "2.00") => New(t, "snd", "900", name, x, y, "1", "0", "0");

        // moments-random-versus 2026-12-30_20-41-03, 192.3 s: the host's wizard began to fall 33 ms before it froze, the guest's copy was still rising.
        [Test]
        private static void ALeapThatFrozeWhileItsCopyWasStillRising()
        {
            foreach (var (what, up, falls, hostIce, ice, ended, before, name, clean) in new[]
            {
                ("as recorded", 50.042, 50.065, 50.098, 50.108, "Frozen", "UseWindSlam", "Player1", true),
                ("it rose for long enough", 49.99, 50.065, 50.098, 50.108, "Frozen", "UseWindSlam", "Player1", false),
                ("the copy was never struck", 50.042, 50.065, 50.098, 50.108, "Idle", "UseWindSlam", "Player1", false),
                ("struck much later here", 50.042, 50.065, 50.098, 50.5, "Frozen", "UseWindSlam", "Player1", false),
                ("another cast here", 50.042, 50.065, 50.098, 50.108, "Frozen", "UseWaterSlam", "Player1", false),
                ("no leap of a wizard", 50.042, 50.065, 50.098, 50.108, "Frozen", "UseWindSlam", "EarthDrill", false),
            })
            {
                var s = new Session();
                Both(s, side => side.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T >= Session.T0 + 49000 && e.T <= Session.T0 + 53000));
                s.Host.Add(New(49.5, "wst", "1", "UseWindSlam", "UseWindSlam"));
                s.Guest.Add(New(49.51, "wst", "1", before, before));
                foreach (var (side, at) in new[] { (s.Host, 50.0), (s.Guest, up) })
                {
                    side.Add(New(at, "atk", "900", "-", "Player1", "5.00", "6.00"));
                    side.Add(New(at, "snd", "901", "StandardJump", "5.00", "6.00", "1", "0", "0"));
                }
                s.Host.Add(New(falls, "atk", "902", "-", name, "9.00", "6.00"));
                s.Host.Add(New(hostIce, "wst", "1", "Frozen", "-"));
                s.Guest.Add(New(ice, "wst", "1", ended, "-"));
                Both(s, side => side.Add(New(51.5, "wst", "1", "Idle", "-")));
                Check(what, clean, s, "FallOfALeapThatTheBlowMetRising", "atk");
            }
        }

        // earth, 562.0 s
        [Test]
        private static void AnExplosionThatWasDueAsItsMakerDied()
        {
            foreach (var (what, hostDies, sounds, dies, x, clean) in new[]
            {
                ("as recorded", 50.877, 50.937, 50.938, "9.00", true), ("the host's was due long before", 51.1, 50.937, 50.938, "9.00", false),
                ("the guest's boss lives on", 50.877, 50.937, 51.1, "9.00", false), ("not where the mark was", 50.877, 50.937, 50.938, "14.00", false),
            })
            {
                var s = new Session();
                Enemy(s.Host, (49.9, "Vacuum"), (hostDies, "Dead"));
                Enemy(s.Guest, (49.96, "Vacuum"), (dies, "Dead"));
                s.Host.Add(New(50, "atk", "9", "-", "Vacuum", "9.00", "2.00"));
                s.Guest.Add(New(50.062, "atk", "9", "-", "Vacuum", "9.00", "2.00"));
                Both(s, side => side.Add(Sound(45, "Explosion")));
                s.Guest.Add(Sound(sounds, "Explosion", x));
                Check(what, clean, s, "DueAsItsMakerDied", "snd");
            }
        }

        // moments-random 2026-12-29_15-24-56, 105.7 s: the relic of an air familiar was taken away as it was about to shoot.
        [Test]
        private static void AShotOfAFamiliarThatWentWithItsRelic()
        {
            foreach (var (what, hostGoes, shot, goes, x, clean) in new[]
            {
                ("as recorded", 50.381, 50.444, 50.462, "3.00", true), ("the host's should have shot long before", 50.43, 50.4, 50.462, "3.00", false),
                ("the host's went long before", 50.2, 50.444, 50.462, "3.00", false), ("the copy stays", 50.381, 50.444, 51.5, "3.00", false),
                ("not where it aimed", 50.381, 50.444, 50.462, "9.00", false),
            })
            {
                var s = new Session();
                foreach (var (side, aims, dead) in new[] { (s.Host, 50.0, hostGoes), (s.Guest, 50.08, goes) })
                {
                    side.Add(New(45, "snd", "800", "ChargedArrowShoot", "3.00", "2.00", "1", "0", "0"));
                    side.Add(New(aims - 0.03, "hst", "h950", "Attack"));
                    side.Add(New(aims, "warn", "60", "e950", "AimLine", "3.00", "2.00"));
                    side.Add(New(dead, "hst", "h950", "Dead"));
                }
                s.Guest.Add(Sound(shot, "ChargedArrowShoot", x));
                Check(what, clean, s, "ShotAsItsFamiliarWent", "snd");
            }
        }

        // moments-random-fight 2026-12-30_09-12-03, 175.9 s: the last bit of an archer's picture in a slow motion that began on both screens together.
        [Test]
        private static void TheRestOfAPictureInSlowMotion()
        {
            foreach (var (what, slow, began, ends, clean) in new[]
            {
                ("as recorded, a little longer", 49.966, 49.815, 50.75, true), ("no slow motion", 0, 49.815, 50.75, false), ("nothing of it was left", 50.03, 49.815, 50.8, false),
                ("the copy began it with the host's", 49.966, 49.724, 50.75, false), ("for longer than what was left of it", 49.966, 49.776, 50.95, false),
            })
            {
                var s = new Session();
                foreach (var (side, from, to, slows) in new[] { (s.Host, 49.724, 49.925, slow - 0.006), (s.Guest, began, ends, slow) })
                {
                    side.Add(New(47, "esp", "900", "FlameArcher", "1.00", "2.00"));
                    side.Add(New(48, "est", "900", "Attack"));
                    for (double t = 48.1; t < 54; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", "Attack", "2", t < from ? "AttackWindUp" : t < to ? "AttackRelease" : "Idle"));
                    side.Add(New(to, "pic", "e900", "AttackRelease", "0.00", "1.00", "184", ((to - from) * 1000).ToString("0", System.Globalization.CultureInfo.InvariantCulture), "1.00", "183"));
                    if (slow == 0) continue;
                    side.RemoveAll(e => e.Kind == "slow");
                    side.Add(New(slows, "slow", "-", "1"));
                    side.Add(New(slows + 1.2, "slow", "-", "0"));
                }
                Check(what, clean, s, "StillBeforeItInSlowMotion", "ene");
            }
        }

        // last-shots-2 2027-01-01_08-07-16, 534.0 s: the host's clone stood for the first picture of its life, and the guest's for 0.4 s, as a step kept the news from it.
        [Test]
        private static void ANewbornThatWasNotDrawnYet()
        {
            foreach (var (what, secondAt, runsAt, later, clean) in new[]
            {
                ("as recorded", 50.016, 50.02, "-", true), ("it had no picture for longer", 50.1, 50.15, "-", false), ("it was there long before", 50.016, 50.02, "old", false),
                ("it was drawn in another picture in that state", 50.1, 50.15, "ThrowRight", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    double runs = host ? runsAt : 50.42;
                    side.Add(New(later == "old" ? 48 : 50, "esp", "900", "Rogue", "1.00", "2.00"));
                    side.Add(New(50, "est", "900", "Idle"));
                    side.Add(New(runs, "est", "900", "Chase"));
                    foreach (double t in host ? new[] { 50, secondAt } : new[] { 50.03, 50.15, 50.26, 50.38, 50.41 })
                        side.Add(New(t, "ene", "900", "1.00", "2.00", "5", "Idle", "3", !host ? "Idle" : t > 50 && later == "ThrowRight" ? later : "-"));
                    for (double t = runs + 0.1; t < 54; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "5", "Chase", "3", "RunRight"));
                }
                Check(what, clean, s, "NotDrawnYetOnTheHost", "ene");
            }
        }

        // fault-dropout-8s-on-death-rejoin 2026-12-29_16-41-25, 52.6 s: a boss landed on the host just before the last wizard's death slowed the time down, and on the guest in it.
        [Test]
        private static void ALandingInSlowMotion()
        {
            foreach (var (what, slow, landsAt, after, clean) in new[]
            {
                ("as recorded", true, 51.519, "Landing", true), ("no slow motion", false, 51.519, "Landing", false), ("long after it", true, 52.9, "Landing", false),
                ("it never lands", true, 51.519, "Stand", false),
            })
            {
                var s = new Session();
                foreach (var (side, lands, then, from) in new[] { (s.Host, 50.394, "Landing", 50.414), (s.Guest, landsAt, after, 50.457) })
                {
                    side.Add(New(48, "esp", "900", "EarthBoss", "1.00", "2.00"));
                    side.Add(New(49, "est", "900", "Leap"));
                    for (double t = 49.1; t < 54; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", "Leap", "2", t < lands ? "Falling" : then));
                    side.Add(New(49, "sign", "e900", "Layer.Actor", "0.00"));
                    if (then == "Landing") side.Add(New(lands + 0.2, "sign", "e900", "Layer.Actor", "1.00"));
                    if (!slow) continue;
                    side.RemoveAll(e => e.Kind == "slow");
                    side.Add(New(from, "slow", "-", "1"));
                    side.Add(New(from + 1.46, "slow", "-", "0"));
                }
                Check(what, clean, s, "StillBeforeItInSlowMotion", "ene");
                Check(what, clean, s, "SignInSlowMotion", "sign");
            }
        }

        // earth, 731.2 s
        [Test]
        private static void ChargesThatWentOnWhileTheHostStoodStill()
        {
            foreach (var (what, frame, there, clean) in new[] { ("as recorded", 1731, "8", true), ("no long frame", 17, "8", false), ("another number after it", 1731, "7", false) })
            {
                var s = new Session();
                Both(s, side => side.Add(New(48, "chg", "1", "Arc", "7")));
                s.Guest.Add(New(50, "chg", "1", "Arc", "8"));
                s.Host.Add(New(51.65, "chg", "1", "Arc", there));
                s.Host.Add(New(51.65, "feel", "-", "frameMs", frame.ToString()));
                Check(what, clean, s, "CameAfterALongFrame", "chg");
            }
        }

        // moments-3 2026-12-29_11-49-36, 301.0 s: the host stood still from 0.11 s after the friend's screen showed it until 1.6 s after that.
        [Test]
        private static void WhatLiesOnABodyIsReadAfterAStandstill()
        {
            foreach (var (what, seen, frame, read, clean) in new[]
            {
                ("as recorded", 50.0, 1507, 51.62, true), ("no long frame", 50.0, 17, 51.62, false), ("the host had two looks before it", 49.6, 1507, 51.62, false),
                ("not with its first look", 50.0, 1507, 51.9, false), ("never", 50.0, 1507, 0.0, false),
            })
                foreach (bool onGuest in new[] { true, false })
                {
                    var s = new Session();
                    var (first, late) = onGuest ? (s.Guest, s.Host) : (s.Host, s.Guest);
                    Both(s, side => side.Add(New(40, "sign", "w1", "BabylonScalesDotEffect", "0.00")));
                    first.Add(New(seen, "sign", "w1", "BabylonScalesDotEffect", "1.00"));
                    if (read > 0) late.Add(New(read, "sign", "w1", "BabylonScalesDotEffect", "1.00"));
                    late.Add(New(51.615, "feel", "-", "hitchMs", frame.ToString()));
                    late.Add(New(51.615, "feel", "-", "frameMs", frame.ToString()));
                    s.Host.ByTime();
                    s.Guest.ByTime();
                    Check(what + (onGuest ? ", the host" : ", a guest"), clean, s, "ReadAfterItStoodStill", "sign");
                }
        }

        // rush, 392.3 s
        [Test]
        private static void TheShortLastStepOfAStream()
        {
            foreach (var (what, x, y, guestHasTheLast, before, clean) in new[]
            {
                ("as recorded", "7.77", "34.55", true, 14, true), ("alone", "7.77", "34.55", true, 0, true), ("a whole step", "8.69", "33.27", true, 14, false),
                ("sideways", "7.81", "34.79", true, 0, false), ("the one before is missing too", "7.77", "34.55", false, 0, false),
            })
            {
                var s = new Session();
                Both(s, side =>
                {
                    double late = side == s.Host ? 0 : 0.126;
                    for (int i = 1; i <= before; i++) side.Add(New(50 - i * 0.082 + late, "atk", "9", "-", "Drum", "1.50", "47.50"));
                    side.Add(New(50 + late, "atk", "9", "-", "Drum", "5.63", "37.54"));
                    side.Add(New(50.082 + late, "atk", "9", "-", "Drum", "6.65", "36.12"));
                    if (side == s.Host || guestHasTheLast) side.Add(New(50.164 + late, "atk", "9", "-", "Drum", "7.67", "34.69"));
                });
                s.Host.Add(New(50.231, "atk", "9", "-", "Drum", x, y));
                var c = clean;
                Check(what, c, s, "ShortLastStep", "atk");
            }
        }

        // playthrough 2026-12-28_18-04-39, 374.2 s
        [Test]
        private static void OfBarrelsThatGoOffTogetherItSaysHowFarTheyAre()
        {
            var s = new Session();
            Both(s, side =>
            {
                double[] at = side == s.Host ? new[] { 0.0, 2.0, 4.0, 6.0 } : new[] { 7.8, 5.8, 3.8, 1.8 };
                for (int i = 0; i < 4; i++) side.Add(New(50 + i * 0.002, "atk", "9", "-", "HazardExplosiveBarrel", Session.N(at[i]), "2.00"));
            });
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var told = c.Mismatches.Where(m => m.Text.Contains("HazardExplosiveBarrel")).Select(m => m.Text).ToList();
            T.Check(told.Count == 1 && told[0].Contains("one of 4 that came together, which are 1.8 units apart"), "1.8 units each: " + string.Join(" | ", told));
        }

        // rush, 426.7 s
        [Test]
        private static void AStrokeAtOneThatWasJustKilledThere()
        {
            foreach (var (what, killed, newsAt, by, clean) in new[]
            {
                ("as recorded", "0", 50.037, "w1", true), ("a wizard, in versus", "0", 50.037, "w1", true), ("the own wizard", "0", 50.037, "w1", false), ("it was not killed", "12", 50.037, "w1", false), ("the news came first", "0", 50.01, "w1", false), ("a friend's stroke", "0", 50.037, "w0", false), ("its sound came two pictures later", "0", 50.037, "w1", false),
            })
            {
                var s = new Session();
                string struck = what.EndsWith("own wizard") ? "w1" : what.StartsWith("a wizard") ? "w0" : "e900";
                Both(s, side => Enemy(side));
                Both(s, side => { side.Add(Sound(45, "ImpactAir")); side.Add(Sound(45, "ImpactShield")); });
                s.Host.Add(New(50.016, "hit", struck, "9992", "0", "-"));
                s.Host.Add(New(50.017, "hp", struck, killed));
                s.Host.Add(New(50.03, "hit", struck, "6", "0", by));
                s.Host.Add(Sound(what.StartsWith("its sound") ? 50.05 : 50.03, "ImpactAir", "1.00"));
                s.Guest.Add(New(50.019, "hit", struck, "6", "0", by));
                s.Guest.Add(Sound(50.019, "ImpactShield", "1.00"));
                s.Guest.Add(New(newsAt, "dmg", struck, "9992", "0", "4"));
                Check(what, clean, s, "StruckBeforeTheNewsOfItsDeath", "snd");
            }
        }

        // playthrough 2026-12-28_18-04-39, 834.3 s
        [Test]
        private static void NoCrackOverAPit()
        {
            foreach (var (what, x, fell, name, clean) in new[]
            {
                ("as recorded", "3.05", true, "UseEarthAxe", true), ("nobody fell there", "3.05", false, "UseEarthAxe", false), ("at the same place", "3.00", true, "UseEarthAxe", false),
                ("far apart", "3.80", true, "UseEarthAxe", false), ("another arcana", "3.05", true, "UseEarthClap", false),
                ("the stroke came two pictures before", "3.05", true, "UseEarthAxe", false),
            })
            {
                var s = new Session();
                Both(s, side =>
                {
                    if (fell) side.Add(Sound(49.97, "Fall", "2.70"));
                    side.Add(New(what.StartsWith("the stroke") ? 49.98 : 50, "atk", "9", "w1", name, side == s.Host ? "3.00" : x, "2.00"));
                });
                s.Host.Add(New(50, "cos", "9", "FloorCrackEmitter", "3.00", "2.00"));
                Check(what, clean, s, "CrackAtTheEdgeOfAPit", "cos");
            }
        }
    }
}

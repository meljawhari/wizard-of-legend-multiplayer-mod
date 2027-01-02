using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // What playthrough-loop 2026-12-28_11-33-22, -earth 11-56-16 and -rush 12-14-04 showed and is no fault of the mod: each case as recorded, and beside it those that stay faults.
    internal static class LoopRunTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // Of these kinds nothing may be left, and the rule must have been counted, if clean; and the other way round.
        private static void Check(string what, bool clean, Session s, string rule, params string[] kinds)
        {
            foreach (var list in new[] { s.Host, s.Guest })
            {
                var sorted = list.OrderBy(e => e.T).ToList();
                list.Clear();
                list.AddRange(sorted);
            }
            var rules = Rules.Load();
            (rules["pic"].StartMs, rules["pic"].SpeedPercent) = (50, 20);
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), rules);
            var found = c.Mismatches.Where(m => kinds.Contains(m.Kind)).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: {rule} counted");
        }

        private static void Enemy(List<Ev> side, string prefab, params (double At, string State)[] states)
        {
            side.Add(New(48, "esp", "900", prefab, "1.00", "2.00"));
            side.Add(New(48.5, "est", "900", "Stand"));
            foreach (var (at, state) in states) side.Add(New(at, "est", "900", state));
            for (double t = 48.1; t < 52; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", states.LastOrDefault(x => x.At <= t).State ?? "Stand"));
        }

        private static Ev Picture(double end, string clip, string from, string to, int ms, int whole) =>
            New(end, "pic", "e900", clip, from, to, ms.ToString(), ms.ToString(), "0.00", whole.ToString());

        // moments-3 2026-12-28_13-36-38, 274.2 s: the host's player opened the menu in the middle of a beam.
        [Test]
        private static void AWizardWhoseMenuIsOpenStaysInItsCastThereOnly()
        {
            foreach (var (what, slot, opens, closes, free, clean) in new[]
            {
                ("the host's", "0", 50.2, 51.0, 51.02, true), ("the guest's own", "1", 50.2, 51.0, 51.02, true), ("no menu", "", 50.2, 51.0, 51.02, false),
                ("a friend's menu", "2", 50.2, 51.0, 51.02, false), ("free long after it", "0", 50.2, 50.5, 51.02, false),
                ("over there before it opened", "0", 50.7, 51.0, 51.02, false)
            })
            {
                var s = new Session();
                string whose = slot == "1" ? "1" : "0";
                var (own, other) = whose == "0" ? (s.Host, s.Guest) : (s.Guest, s.Host);
                foreach (var side in new[] { own, other })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == whose && e.T >= Session.T0 + 49900 && e.T < Session.T0 + 52500);
                    side.Add(New(49.9, "wst", whose, "UseFireBeam", "UseFireBeam"));
                    side.Add(New(side == own ? free : 50.4, "wst", whose, "Idle", "-"));
                    if (slot == "") continue;
                    side.Add(New(opens, "apart", "menu", slot, "1"));
                    side.Add(New(closes, "apart", "menu", slot, "0"));
                }
                Check(what, clean, s, "HeldByTheMenu", "wst");
            }
        }

        // moments-rooms 2026-12-28_14-04-47, 163.3 s: the second blow of the host fell as everybody left the room.
        [Test]
        private static void ABlowAsTheFloorIsLeftIsNotShownOnTheDarkScreen()
        {
            foreach (var (what, dark, scene, clean) in new[] { ("as it is left", 50.0, 50.4, true), ("dark just after it", 50.115, 50.4, true), ("dark 30 ms after the host's", 50.155, 50.4, true), ("not dark yet", 50.18, 50.4, false), ("not dark for long", 50.3, 50.4, false), ("the floor stays", 50.0, 0.0, false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    Enemy(side, "Knight");
                    side.RemoveAll(e => e.Kind == "ene" && e.Key == "900" && e.T > Session.T0 + 50050 || e.Kind == "hp" && e.Key == "e900");
                    side.Add(New(48, "hp", "e900", "190"));
                    side.Add(New(49, "hp", "e900", "185"));
                    side.Add(New(side == s.Host ? 50.12 : dark, "veil", "-", "1"));
                    side.Add(New(54, "veil", "-", "0"));
                    if (scene > 0) side.Add(New(scene, "scene", "-", "Floor1"));
                }
                s.Host.Add(New(50.1, "hp", "e900", "180"));
                Check(what, clean, s, "StruckAsTheFloorWasLeft", "hp");
            }
        }

        // playthrough-rush 2026-12-29_20-21-10, 357.2 s: the jump of a summoner. Its last sample is from before it.
        [Test]
        private static void TheSoundOfAJumpThatABlowCutAsItBegan()
        {
            foreach (var (what, lastedMs, x, clean) in new[]
            {
                ("as recorded", 14, "9.00", true), ("the host's stood there for longer", 100, "9.00", false), ("not where it jumped to", 14, "20.00", false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "SuperSummoner", (50, "RandomTeleport"), (50 + lastedMs / 1000.0, "Hurt"));
                Enemy(s.Guest, "SuperSummoner", (50.008, "RandomTeleport"), (50.055, "Hurt"));
                foreach (var side in new[] { s.Host, s.Guest })
                    foreach (var sample in side.FindAll(e => e.Kind == "ene" && e.Key == "900" && e.T > Session.T0 + 50010)) sample.F[0] = "9.00";
                s.Guest.Add(New(50.037, "snd", "902", "ChaosBeamStart", x, "2.00", "1", "0"));
                Check(what, clean, s, "OfAStateCutAsItBegan", "snd");
            }
        }

        // loop, 541.5 s
        [Test]
        private static void WhatAStateDidThatABlowCutAsItBegan()
        {
            foreach (var (what, lastedMs, blow, x, clean) in new[]
            {
                ("as recorded", 16, "Hurt", "1.00", true), ("the host's went on for longer", 100, "Hurt", "1.00", false),
                ("no blow ended it", 16, "Chase", "1.00", false), ("somewhere else", 16, "Hurt", "9.00", false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "WindKnight", (50, "AirShield"), (50 + lastedMs / 1000.0, blow));
                Enemy(s.Guest, "WindKnight", (50.02, "AirShield"), (50.07, blow));
                s.Guest.Add(New(50.05, "cos", "901", "WindBurstEffect", x, "3.00"));
                s.Guest.Add(New(50.05, "snd", "902", "WindArrowStart", x, "2.00", "1", "0"));
                Check(what, clean, s, "OfAStateCutAsItBegan", "cos", "snd");
            }
        }

        // The same moment: its picture was seen first when it had gone on already.
        [Test]
        private static void ThePictureOfAStateThatABlowCutAsItBegan()
        {
            foreach (var (what, lastedMs, clean) in new[] { ("as recorded", 16, true), ("the host's went on for longer", 100, false) })
            {
                var s = new Session();
                Enemy(s.Host, "WindKnight", (50, "AirShield"), (50 + lastedMs / 1000.0, "Hurt"));
                Enemy(s.Guest, "WindKnight", (50.02, "AirShield"), (50.07, "Hurt"));
                s.Host.Add(Picture(50 + lastedMs / 1000.0, "ChargeAlt", "0.00", "0.00", 15, 500));
                s.Guest.Add(Picture(50.07, "ChargeAlt", "0.50", "0.53", 33, 500));
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(Picture(49, "ChargeAlt", "0.00", "1.00", 500, 500)); // tells how long it is
                Check(what, clean, s, "StateCutAsItBegan", "pic");
            }
        }

        // loop, 1222.2 s
        [Test]
        private static void TheSoundOfOneThatDiedAtOnce()
        {
            foreach (var (what, name, diedMs, x, clean) in new[]
            {
                ("as recorded", "Frozen", 17, "1.00", true), ("it lived on", "Frozen", 300, "1.00", false),
                ("another sound", "Glitter", 17, "1.00", false), ("somewhere else", "Frozen", 17, "9.00", false),
                ("its stars", "StunEffect", 14, "1.00", true),
            })
            {
                var s = new Session();
                Enemy(s.Host, "Knight", (50 + diedMs / 1000.0, "Dead"));
                Enemy(s.Guest, "Knight", (50.05 + diedMs / 1000.0, "Dead"));
                s.Host.Add(New(50, "snd", "902", name, x, "2.00", "1", "0"));
                Check(what, clean, s, "OfOneThatDiedAtOnce", "snd");
            }
        }

        // own-kicks 2026-12-29_19-14-06, 33.2 s
        [Test]
        private static void TheSoundOfAnAttackThatDeathCutSooner()
        {
            foreach (var (what, thereMs, next, x, clean) in new[]
            {
                ("as recorded", 16, "Dead", "1.00", true), ("the copy lived long enough for it", 60, "Dead", "1.00", false),
                ("the copy went on", 16, "Chase", "1.00", false), ("somewhere else", 16, "Dead", "9.00", false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "ThunderKnight", (50, "ThunderKnightThunderBoom"), (50.082, "Dead"));
                Enemy(s.Guest, "ThunderKnight", (50.076, "ThunderKnightThunderBoom"), (50.076 + thereMs / 1000.0, next));
                s.Host.Add(New(50.016, "snd", "902", "BallLightningLoop", x, "2.00", "1", "0"));
                Check(what, clean, s, "OfAnAttackThatDeathCutSooner", "snd");
            }
        }

        // rooms-lightning-2 2027-01-01_06-23-25, 129.1 s: the test cleared the room as a thunder knight began, and one picture of 52 ms lay between that and the death of its copy
        [Test]
        private static void TheSoundOfAnAttackThatDeathCutInALongPicture()
        {
            foreach (var (what, pictureMs, next, x, clean) in new[]
            {
                ("as recorded", 52, "Dead", "1.00", true), ("in several usual pictures", 0, "Dead", "1.00", false), ("the long picture was over sooner", 20, "Dead", "1.00", false),
                ("the copy went on", 52, "Chase", "1.00", false), ("somewhere else", 52, "Dead", "9.00", false),
                ("the host's came as it began", -52, "Dead", "1.00", false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "ThunderKnight", (50, "ThunderKnightThunderBoom"), (50.027, "Dead"));
                Enemy(s.Guest, "ThunderKnight", (50.058, "ThunderKnightThunderBoom"), (50.113, next));
                s.Host.Add(New(pictureMs < 0 ? 50 : 50.011, "snd", "902", "BallLightningLoop", x, "2.00", "1", "0"));
                s.Guest.RemoveAll(e => e.T > Session.T0 + 50060 && e.T < Session.T0 + 50113); // a long picture is a silence
                if (pictureMs != 0) s.Guest.Add(New(50.113, "feel", "-", "hitchMs", Math.Abs(pictureMs).ToString()));
                Check(what, clean, s, "OfAnAttackThatDeathCutSooner", "snd");
            }
        }

        // own-kicks 2026-12-29_21-04-04, 37.4 s
        [Test]
        private static void OnlyTheBlastOfTheDashThatTheTestLetRunOut()
        {
            foreach (var (what, name, said, word, state, x, blasts, clean) in new[]
            {
                ("the test says so", "WindBlastDeep", 50.1, "dash", "AirBossTornadoDash", "1.00", 1, true), ("it says nothing", "WindBlastDeep", 0.0, "dash", "AirBossTornadoDash", "1.00", 1, false),
                ("another moment", "WindBlastDeep", 50.3, "dash", "AirBossTornadoDash", "1.00", 1, false), ("another word", "WindBlastDeep", 50.1, "windup", "AirBossTornadoDash", "1.00", 1, false),
                ("another sound", "TornadoStart", 50.1, "dash", "AirBossTornadoDash", "1.00", 1, false), ("another attack", "WindBlastDeep", 50.1, "dash", "AirBossWindPull", "1.00", 1, false),
                ("somewhere else", "WindBlastDeep", 50.1, "dash", "AirBossTornadoDash", "9.00", 1, false), ("the next dash too", "WindBlastDeep", 50.1, "dash", "AirBossTornadoDash", "1.00", 2, false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "AirBoss", (49.5, state), (52, "Idle"));
                Enemy(s.Guest, "AirBoss", (49.5, state), (52, "Idle"));
                for (int i = 0; i < blasts; i++) s.Guest.Add(New(50.09 + 0.6 * i, "snd", "90" + i, name, x, "2.00", "1", "0"));
                if (said > 0) s.Guest.Add(New(said, "apart", word, "900", "1"));
                // Of two blasts the first is left out and the second reported: the rule does count then.
                Check(what, clean, s, blasts == 1 ? "EndOfADashThatTheTestLetRunOut" : "", "snd");
            }
        }

        // own-kicks 2026-12-29_22-50-46, 38.0 s: he flies at 42 units a second, and his place is written down eight times in one.
        [Test]
        private static void TheBlastOfThatDashIsOnHisWay()
        {
            foreach (var (what, x, y, clean) in new[] { ("as recorded", "8.56", "43.71", true), ("beside his way", "8.56", "45.71", false), ("beyond it", "11.00", "44.20", false), ("before it", "3.00", "42.60", false) })
            {
                var s = new Session();
                Enemy(s.Host, "AirBoss", (49.5, "AirBossTornadoDash"), (52, "Idle"));
                Enemy(s.Guest, "AirBoss", (49.5, "AirBossTornadoDash"), (52, "Idle"));
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "ene");
                    foreach (var (at, px, py) in new[] { (50.0, "5.13", "43.03"), (50.102, "8.98", "43.79"), (50.214, "10.01", "44.00") }) side.Add(New(at, "ene", "900", px, py, "31", "AirBossTornadoDash"));
                }
                s.Guest.Add(New(50.098, "snd", "900", "WindBlastDeep", x, y, "1", "0"));
                s.Guest.Add(New(50.099, "apart", "dash", "900", "1"));
                Check(what, clean, s, "EndOfADashThatTheTestLetRunOut", "snd");
            }
        }

        // playthrough-air 2026-12-28_13-56-11, 478.7 s
        [Test]
        private static void TheArmorOfOneThatDiedAtOnce()
        {
            foreach (var (what, name, diedMs, clean) in new[] { ("as recorded", "ArmorDissipateEffect", 14, true), ("it lived on", "ArmorDissipateEffect", 300, false), ("another effect", "PowerupEffect", 14, false) })
            {
                var s = new Session();
                Enemy(s.Host, "SuperSummoner", (50 + diedMs / 1000.0, "Dead"));
                Enemy(s.Guest, "SuperSummoner", (50.05 + diedMs / 1000.0, "Dead"));
                s.Host.Add(New(50, "cos", "902", name, "1.00", "2.00"));
                Check(what, clean, s, "OfOneThatDiedAtOnce", "cos");
            }
        }

        // loop, 1180.9 s
        [Test]
        private static void IceThatWasThereForLessThanAFrame()
        {
            foreach (var (what, lastedMs, iceAt, clean) in new[] { ("as recorded", 1, 50.001, true), ("there for longer", 60, 50.001, false), ("another moment", 1, 50.1, false) })
            {
                var s = new Session();
                Enemy(s.Host, "Knight", (50, "Frozen"), (50 + lastedMs / 1000.0, "Hurt"));
                Enemy(s.Guest, "Knight", (50.05, "Hurt"));
                s.Host.Add(New(iceAt, "cos", "901", "FrozenOverlay", "-200.00", "0.00"));
                Check(what, clean, s, "IceWithinAFrame", "cos");
            }
        }

        // last-shots 2026-12-29_01-26-37, 800.0 s: the slash of a wind knight that dodged a frame after it had begun
        [Test]
        private static void TheTwirlOfASlashThatLastedAFrame()
        {
            foreach (var (what, effect, state, hostMs, guestMs, clean) in new[]
            {
                ("as recorded", "WindTwirlEffect", "WindKnightWindSlash", 18, 19, true), ("longer on the guest", "WindTwirlEffect", "WindKnightWindSlash", 18, 80, false),
                ("longer on the host", "WindTwirlEffect", "WindKnightWindSlash", 80, 19, false), ("another attack", "WindTwirlEffect", "KnightAttack", 18, 19, false),
                ("another effect", "WindTwirlSmallEffect", "WindKnightWindSlash", 18, 19, false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "WindKnight", (50, state), (50 + hostMs / 1000.0, "WindKnightShieldDash"));
                Enemy(s.Guest, "WindKnight", (50.2, state), (50.2 + guestMs / 1000.0, "WindKnightShieldDash"));
                s.Host.Add(New(50.016, "cos", "901", effect, "-200.00", "0.00"));
                Check(what, clean, s, "TwirlOfAFrame", "cos");
            }
        }

        // last-shots 2026-12-29_04-05-04, 820.2 s: the test held the copy's slash back, and the copy ran on meanwhile
        [Test]
        private static void TheTwirlOfASlashThatTheTestHeldBack()
        {
            foreach (var (what, held, effect, hostMs, y, clean) in new[]
            {
                ("as recorded", "WindKnightWindSlash", "WindTwirlEffect", 16, "2.25", true), ("not held", "", "WindTwirlEffect", 16, "2.25", false),
                ("another state was held", "Chase", "WindTwirlEffect", 16, "2.25", false), ("the host's slash went on", "WindKnightWindSlash", "WindTwirlEffect", 120, "2.25", false),
                ("another effect", "WindKnightWindSlash", "DashAirBurst", 16, "2.25", false), ("not at its hand", "WindKnightWindSlash", "WindTwirlEffect", 16, "-6.00", false),
            })
            {
                var s = new Session();
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                Enemy(s.Host, "WindKnight", (50, "WindKnightWindSlash"), (50 + hostMs / 1000.0, "WindKnightShieldDash"));
                Enemy(s.Guest, "WindKnight", (50.206, "WindKnightWindSlash"), (50.239, "WindKnightShieldDash"));
                if (held != "") s.Guest.Add(New(50.056, "held", "900", held));
                s.Host.Add(New(50.016, "cos", "901", effect, "-0.75", "3.45", "6.00", "90", "4-4-4-2", "Effect"));
                s.Guest.Add(New(50.238, "cos", "902", effect, "0.60", y, "6.00", "90", "4-4-4-2", "Effect"));
                Check(what, clean, s, "TwirlOfASlashThatTheTestHeld", "cos");
            }
        }

        // last-shots 2026-12-29_01-26-37, 31.8 s: a mage that stood for a moment, while its copy still had to throw
        [Test]
        private static void AMageStoodWhileItsCopyStillThrew()
        {
            foreach (var (what, owner, next, stoodMs, clean) in new[]
            {
                ("as recorded", "e900", "Attack", 16, true), ("another one's ball", "e901", "Attack", 16, false),
                ("it did something else then", "e900", "Chase", 16, false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "SkeletonMage", (49.4, "NeutralMageAttack"), (50, "Idle"), (50.182, "Attack"), (50.8, "Dead"));
                Enemy(s.Guest, "SkeletonMage", (49.45, "NeutralMageAttack"), (50.24, "Idle"), (50.24 + stoodMs / 1000.0, next), (50.85, "Dead"));
                s.Guest.Add(New(50.239, "prj", "58", owner, "EnemyFireball", "-1.11", "3.95", "4-4-4-4", "Actor"));
                Check(what, clean, s, "StoodAfterItsLateShot", "est");
            }
        }

        // last-shots-2 2027-01-01_00-45-14, 26.4 to 27.5 s, as recorded: the state after that stand. walked: how long the copy did, from 50.281 on. hostNext: when the host's went on.
        [Test]
        private static void ASpiritWalkedWhileItsCopyStillShot()
        {
            foreach (var (what, owner, hostOwner, next, walked, hostNext, clean) in new[]
            {
                ("as recorded", "e900", "e900", "Attack", 42, 50.168, true), ("another one's arrows", "e901", "e900", "Attack", 42, 50.168, false), ("the host's never shot", "e900", "e901", "Attack", 42, 50.168, false),
                ("it did something else then", "e900", "e900", "Chase", 42, 50.168, false), ("the host's still walked", "e900", "e900", "Attack", 42, 50.45, false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "WindZoneEnemy", (49.5, "Attack"), (50.006, "Idle"), (50.013, "Reposition"), (hostNext, "Attack"), (50.8, "Dead"));
                Enemy(s.Guest, "WindZoneEnemy", (49.556, "Attack"), (50.274, "Idle"), (50.281, "Reposition"), (50.281 + walked / 1000.0, next), (50.85, "Dead"));
                s.Host.Add(New(50.006, "prj", "57", hostOwner, "Arrow", "0.43", "4.75", "4-4-4-2", "Actor"));
                s.Guest.Add(New(50.273, "prj", "58", owner, "Arrow", "0.69", "4.76", "4-4-4-2", "Actor"));
                Check(what, clean, s, "StoodAfterItsLateShot", "est");
            }
        }

        // last-shots-2 2026-12-30_22-20-53, 57.1 s: made at 79.871 of the guest's file, burst by the news at 79.872
        [Test]
        private static void AFireballThatWasMadeAsTheNewsOfItsEndCame()
        {
            foreach (var (what, owner, newsMs, goneMs, next, onHost, clean) in new[]
            {
                ("as recorded", "e900", 2, 17, "Idle", false, true), ("in a picture first", "e900", 40, 57, "Idle", false, false), ("it stayed", "e900", 2, 300, "Idle", false, false),
                ("the host's did something else", "e900", 2, 17, "Chase", false, false), ("another one's", "e901", 2, 17, "Idle", false, false),
                ("the host's made it too", "e900", 2, 17, "Idle", true, true),
            })
            {
                var s = new Session();
                Enemy(s.Host, "SkeletonMage", (49.4, "NeutralMageAttack"), (50, "Idle"));
                Enemy(s.Guest, "SkeletonMage", (49.45, "NeutralMageAttack"), (50.01, next));
                double at = 50.01 - newsMs / 1000.0;
                s.Guest.Add(New(at, "atk", "58", "-", "NeutralMageAttack", "1.11", "3.95"));
                s.Guest.Add(New(at, "prj", "58", owner, "EnemyFireball", "1.11", "3.95", "4-4-4-4", "Actor"));
                foreach (string kind in new[] { "p58", "a58" }) s.Guest.Add(New(at + goneMs / 1000.0, "went", kind, "1.11", "3.95"));
                if (onHost)
                {
                    // Then the two are a pair, and neither may be left out.
                    s.Host.Add(New(49.95, "atk", "58", "-", "NeutralMageAttack", "1.11", "3.95"));
                    s.Host.Add(New(49.95, "prj", "58", owner, "EnemyFireball", "1.11", "3.95", "4-4-4-4", "Actor"));
                }
                if (!onHost) Check(what, clean, s, "MadeAsTheNewsOfItsEndCame", "prj", "atk");
                else
                {
                    var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                    T.Check(!c.Mismatches.Any(m => m.Kind is "prj" or "atk") && !c.Excused.Any(e => e.Rule == "MadeAsTheNewsOfItsEndCame"), what);
                }
            }
        }

        // last-shots-1 2026-12-30_18-03-49, 27.7 s: the host's stood for 82 ms, and was in its next attack before the copy had thrown its last ball
        [Test]
        private static void AMageStoodAndWentOnWhileItsCopyStillThrew()
        {
            foreach (var (what, owner, ball, before, next, clean) in new[]
            {
                ("as recorded", "e900", 50.419, "NeutralMageAttack", "Attack", true), ("another one's ball", "e901", 50.419, "NeutralMageAttack", "Attack", false),
                ("the ball had left long before", "e900", 50.25, "NeutralMageAttack", "Attack", false), ("it did something else then", "e900", 50.419, "NeutralMageAttack", "Chase", false),
                ("it was not throwing", "e900", 50.419, "Chase", "Attack", false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "SkeletonMage", (49.955, "NeutralMageAttack"), (50, "Idle"), (50.082, "Attack"), (50.53, "Dead"));
                Enemy(s.Guest, "SkeletonMage", (50.048, before), (50.42, next), (50.536, "Dead"));
                s.Guest.Add(New(ball, "prj", "58", owner, "EnemyFireball", "-1.11", "3.95", "4-4-4-4", "Actor"));
                Check(what, clean, s, "StoodAfterItsLateShot", "est");
            }
        }

        // Eight times the same, each excused by itself: the count of all of them says nothing else (the same run, 12 and 3 times).
        [Test]
        private static void WhatLastedAFrameIsNotCountedEither()
        {
            foreach (bool brief in new[] { true, false })
            {
                var s = new Session();
                for (int i = 0; i < 8; i++)
                {
                    double at = 40 + i * 2;
                    string id = (900 + i).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        side.Add(New(at - 1, "esp", id, "Knight", "1.00", "2.00"));
                        side.Add(New(at - 0.5, "est", id, "Stand"));
                        if (side == s.Host) side.Add(New(at, "est", id, "Frozen"));
                        side.Add(New(at + (brief ? 0.001 : 0.01), "est", id, "Hurt"));
                    }
                    s.Host.Add(New(at + 0.001, "cos", id, "FrozenOverlay", "-200.00", "0.00"));
                }
                s.Guest.Add(New(70, "cos", "990", "FrozenOverlay", "-200.00", "0.00"));
                s.Host.Add(New(70, "cos", "990", "FrozenOverlay", "-200.00", "0.00"));
                Check(brief ? "within a frame" : "for a frame", brief, s, "IceWithinAFrame", "cos");
            }
        }

        // enemies-thunder 2026-12-27_23-14-44, 34.6 s: the bolt went through two wizards on one point; on the guest they stood a little apart
        [Test]
        private static void TheTipOfABoltBetweenTwoOnOnePoint()
        {
            foreach (var (what, name, hostsOther, guestsOther, tipX, guestHit, clean) in new[]
            {
                ("as recorded", "LightningTip", "3.00", "3.30", "3.00", true, true), ("apart on the host too", "LightningTip", "3.30", "3.30", "3.00", true, false),
                ("on one point on both", "LightningTip", "3.00", "3.00", "3.00", true, false), ("elsewhere", "LightningTip", "3.00", "3.30", "9.00", true, false),
                ("the guest's was not hit", "LightningTip", "3.00", "3.30", "3.00", false, false), ("another effect", "LightningField", "3.00", "3.30", "3.00", true, false), ("it came two pictures before", "LightningTip", "3.00", "3.30", "3.00", true, false),
                // rooms-lightning-2 2027-01-01_05-21-08, 94.7 s: a hair apart
                ("a hair apart on the guest", "LightningTip", "3.00", "3.01", "3.00", true, true), ("as far apart on both", "LightningTip", "3.01", "3.01", "3.00", true, false),
                ("closer on the guest", "LightningTip", "3.01", "3.00", "3.00", true, false), ("the bolt is missing too", "LightningLine", "3.00", "3.01", "3.00", true, false),
            })
            {
                var s = new Session();
                foreach (var (side, other, late) in new[] { (s.Host, hostsOther, 0.0), (s.Guest, guestsOther, 0.03) })
                {
                    side.RemoveAll(e => e.Kind == "wiz" && e.T >= Session.T0 + 49500 && e.T < Session.T0 + 50500);
                    side.Add(New(49.95, "wiz", "0", "3.00", "2.00", "100", "Run", "1"));
                    side.Add(New(49.95, "wiz", "1", other, "2.00", "100", "Run", "1"));
                    side.Add(New(50.004 + late, "dmg", "w0", "16", "0", "2"));
                    if (side == s.Host || guestHit) side.Add(New(50.004 + late, "dmg", "w1", "16", "0", "2"));
                }
                s.Host.Add(New(what.EndsWith("before") ? 49.975 : 50, "cos", "903", name, tipX, "2.00"));
                Check(what, clean, s, "TipBetweenTwoOnOnePoint", "cos");
            }
        }

        // rooms-lightning-2 2027-01-01_06-04-52, 96.5 s: two wizards stood 0.505 apart on the guest and 0.492 on the host. From half a unit on the game ends the bolt between them in a spark
        [Test]
        private static void TheTipOfABoltOfAboutHalfAUnit()
        {
            foreach (var (what, name, shorter, longer, tipX, line, bothHit, clean) in new[]
            {
                ("as recorded", "LightningTip", "3.49", "3.51", "3.50", true, true, true), ("as far apart on both", "LightningTip", "3.51", "3.51", "3.50", true, true, false),
                ("both shorter", "LightningTip", "3.45", "3.48", "3.50", true, true, false), ("both longer", "LightningTip", "3.52", "3.54", "3.50", true, true, false),
                ("longer where there is none", "LightningTip", "3.51", "3.49", "3.50", true, true, false), ("far more than a hair", "LightningTip", "3.40", "3.51", "3.50", true, true, false),
                ("elsewhere", "LightningTip", "3.49", "3.51", "9.00", true, true, false), ("not half a unit from where the bolt begins", "LightningTip", "3.49", "3.51", "3.30", true, true, false),
                ("no bolt there", "LightningTip", "3.49", "3.51", "3.50", false, true, false), ("one was not hit there", "LightningTip", "3.49", "3.51", "3.50", true, false, false),
                ("another effect", "LightningField", "3.49", "3.51", "3.50", true, true, false),
            })
                foreach (bool onTheGuest in new[] { true, false })
                {
                    var s = new Session();
                    var (here, there) = onTheGuest ? (s.Guest, s.Host) : (s.Host, s.Guest);
                    foreach (var (side, other) in new[] { (here, longer), (there, shorter) })
                    {
                        side.RemoveAll(e => e.Kind == "wiz" && e.T >= Session.T0 + 49500 && e.T < Session.T0 + 50500);
                        side.Add(New(49.95, "wiz", "0", "3.00", "2.00", "100", "Run", "1"));
                        side.Add(New(49.95, "wiz", "1", other, "2.00", "100", "Run", "1"));
                        side.Add(New(50.004, "dmg", "w0", "16", "0", "2"));
                        if (side == here || bothHit) side.Add(New(50.004, "dmg", "w1", "16", "0", "2"));
                        if (side == here || line) side.Add(New(50, "cos", "902", "LightningLine", "3.00", "2.00"));
                    }
                    here.Add(New(50, "cos", "903", name, tipX, "2.00"));
                    Check($"{what}, {(onTheGuest ? "guest" : "host")}", clean, s, "TipBetweenTwoOnOnePoint", "cos");
                }
        }

        // The one point the other way about: on one point on the guest, apart on the host
        [Test]
        private static void TheTipOfABoltBetweenTwoOnOnePointOnTheGuest()
        {
            foreach (var (what, name, guestsOther, hostsOther, tipX, hostHit, clean) in new[]
            {
                ("a hair apart on the host", "LightningTip", "3.00", "3.01", "3.00", true, true), ("as far apart on both", "LightningTip", "3.01", "3.01", "3.00", true, false),
                ("closer on the host", "LightningTip", "3.01", "3.00", "3.00", true, false), ("apart on both", "LightningTip", "3.30", "3.30", "3.00", true, false),
                ("elsewhere", "LightningTip", "3.00", "3.01", "9.00", true, false), ("the host's was not hit", "LightningTip", "3.00", "3.01", "3.00", false, false),
                ("another effect", "LightningField", "3.00", "3.01", "3.00", true, false),
            })
            {
                var s = new Session();
                foreach (var (side, other) in new[] { (s.Host, hostsOther), (s.Guest, guestsOther) })
                {
                    side.RemoveAll(e => e.Kind == "wiz" && e.T >= Session.T0 + 49500 && e.T < Session.T0 + 50500);
                    side.Add(New(49.95, "wiz", "0", "3.00", "2.00", "100", "Run", "1"));
                    side.Add(New(49.95, "wiz", "1", other, "2.00", "100", "Run", "1"));
                    side.Add(New(50.004, "dmg", "w0", "16", "0", "2"));
                    if (side == s.Guest || hostHit) side.Add(New(50.004, "dmg", "w1", "16", "0", "2"));
                }
                s.Guest.Add(New(50.03, "cos", "903", name, tipX, "2.00"));
                Check(what, clean, s, "TipBetweenTwoOnOnePoint", "cos");
            }
        }

        // rooms-lightning-2 2027-01-01_05-21-08, 147.1 s: a dove was killed in flight, and its body went aside and was gone at once
        [Test]
        private static void ADoveKilledInFlightNeverLay()
        {
            foreach (var (what, state, diedApart, hostsGone, guestsGone, clean) in new[]
            {
                ("as recorded", "Fly", 0.0, 0.041, 0.037, true), ("it stood", "Idle", 0.0, 0.041, 0.037, false), ("it died elsewhere", "Fly", 1.7, 0.041, 0.037, false),
                ("the host's lay there", "Fly", 0.0, 0.5, 0.037, false), ("the guest's lay there", "Fly", 0.0, 0.041, 0.5, false),
            })
            {
                var s = new Session();
                foreach (var (side, x, aside, gone) in new[] { (s.Host, 0.0, -2.0, hostsGone), (s.Guest, diedApart, -0.1, guestsGone) })
                {
                    string At(double to) => (-200 + to).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                    side.Add(New(49, "est", "990", state));
                    side.Add(New(49.95, "ene", "990", At(x), "0.00", "1", state, "3", state));
                    side.Add(New(50, "est", "990", "Dead"));
                    side.Add(New(50, "edie", "990"));
                    side.Add(New(50 + gone, "rest", "990", At(x + aside), "0.00"));
                }
                Check(what, clean, s, "GoneBeforeItLay", "rest");
            }
        }

        // step-ways-versus 2026-12-29_16-07-55, 65.2 s
        [Test]
        private static void AHammerAtItsReachMetAWallOnOneScreen()
        {
            foreach (var (what, name, arcana, hostsY, guestsY, sparkY, clean) in new[]
            {
                ("as recorded", "HitSparkEmitter", "UseHammerThrow", "11.55", "11.85", "11.85", true), ("both flew the last step", "HitSparkEmitter", "UseHammerThrow", "11.85", "11.85", "11.85", true),
                ("the guest's was stopped short", "HitSparkEmitter", "UseHammerThrow", "11.55", "11.25", "11.25", false), ("the host's was", "HitSparkEmitter", "UseHammerThrow", "11.25", "11.55", "11.55", false),
                ("bursts further apart", "HitSparkEmitter", "UseHammerThrow", "11.55", "12.05", "12.05", false), ("a spark elsewhere", "HitSparkEmitter", "UseHammerThrow", "11.55", "11.85", "10.85", false),
                ("another arcana", "HitSparkEmitter", "UseEarthCascade", "11.55", "11.85", "11.85", false), ("another effect", "FlameBurst", "UseHammerThrow", "11.55", "11.85", "11.85", false),
            })
                foreach (bool onGuest in new[] { true, false })
                {
                    var s = new Session();
                    foreach (var (side, y) in new[] { (s.Host, onGuest ? hostsY : guestsY), (s.Guest, onGuest ? guestsY : hostsY) })
                    {
                        side.Add(New(50, "atk", "901", "w1", arcana, "3.00", "2.00"));
                        side.Add(New(50.266, "atk", "902", "w1", arcana, "3.00", y));
                    }
                    (onGuest ? s.Guest : s.Host).Add(New(50.266, "cos", "903", name, "3.00", sparkY));
                    Check($"{what}, {(onGuest ? "guest" : "host")}", clean, s, "SparkAtTheReachOfAHammer", "cos");
                }
        }

        // crossing 2026-12-28_15-19-42, 188.4 s
        [Test]
        private static void AWizardGotFastInTheFrameOfABlow()
        {
            foreach (var (what, slot, soundAt, hostRan, before, x, clean) in new[]
            {
                ("as recorded", "1", 50.0, 1.990, "Run", "3.00", true), ("a friend's copy", "0", 50.0, 1.990, "Run", "3.00", false), ("long before the blow", "1", 49.8, 1.990, "Run", "3.00", false),
                ("the host's ran long enough", "1", 50.0, 2.1, "Run", "3.00", false), ("the host's had just begun", "1", 50.0, 1.5, "Run", "3.00", false), ("the host's stood", "1", 50.0, 1.990, "Idle", "3.00", false),
                ("elsewhere", "1", 50.0, 1.990, "Run", "9.00", false),
            })
                foreach (var (kind, name) in new[] { ("snd", "RunSpeed"), ("cos", "DashAirBurst") })
                {
                    var s = new Session();
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        side.RemoveAll(e => e.Kind is "wiz" or "wst" && e.Key == slot && e.T >= Session.T0 + 46000 && e.T < Session.T0 + 53000);
                        for (double t = 46; t < 53; t += 0.1) side.Add(New(t, "wiz", slot, "3.00", "2.00", "100", "Run", "1"));
                        side.Add(New(46, "wst", slot, "Idle", "-"));
                    }
                    s.Host.Add(New(50.03 - hostRan, "wst", slot, before == "Run" ? "Run" : "Dash", "-"));
                    if (before != "Run") s.Host.Add(New(50.03 - 0.5, "wst", slot, before, "-"));
                    s.Host.Add(New(50.03, "wst", slot, "Hurt", "-"));
                    s.Guest.Add(New(47.992, "wst", slot, "Run", "-"));
                    s.Guest.Add(New(50.001, "wst", slot, "Hurt", "-"));
                    s.Host.Add(New(20, kind, "900", name, "3.00", "2.00", "1", "0"));
                    s.Guest.Add(New(20, kind, "900", name, "3.00", "2.00", "1", "0"));
                    s.Guest.Add(New(soundAt, kind, "901", name, x, "2.00", "1", "0"));
                    Check($"{what}, {name}", clean, s, "GotFastAsItWasStruck", kind);
                }
        }

        // fault-wan-100 2026-12-29_16-21-14, 57.4 s
        [Test]
        private static void AWizardGotFastWhileTheWordOfItWasUnderWay()
        {
            foreach (var (what, trip, hostRan, hostHurt, hurt, then, clean) in new[]
            {
                ("as recorded", 122, 2.101, 50.025, 50.085, "PlayerSlide", true), ("it runs on", 122, 2.101, 50.025, 50.085, "", true),
                ("a short line", 5, 2.101, 50.025, 50.085, "PlayerSlide", false), ("the word had long come", 122, 2.3, 50.2, 50.26, "PlayerSlide", false),
                ("the host's had just begun", 122, 1.5, 50.025, 50.085, "PlayerSlide", false), ("it dashed on", 122, 2.101, 50.025, 50.085, "Dash", false),
            })
                foreach (var (kind, name) in new[] { ("snd", "RunSpeed"), ("cos", "DashAirBurst") })
                {
                    var s = new Session { TripMs = trip };
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        side.RemoveAll(e => e.Kind is "wiz" or "wst" && e.Key == "1" && e.T >= Session.T0 + 46000 && e.T < Session.T0 + 53000);
                        for (double t = 46; t < 53; t += 0.1) side.Add(New(t, "wiz", "1", "3.00", "2.00", "100", "Run", "1"));
                        side.Add(New(46, "wst", "1", "Idle", "-"));
                        side.Add(New(20, kind, "900", name, "3.00", "2.00", "1", "0"));
                    }
                    s.Host.Add(New(hostHurt - hostRan, "wst", "1", "Run", "-"));
                    s.Host.Add(New(hostHurt, "wst", "1", "Hurt", "-"));
                    s.Guest.Add(New(47.991, "wst", "1", "Run", "-"));
                    if (then != "") s.Guest.Add(New(50.016, "wst", "1", then, "-"));
                    s.Guest.Add(New(hurt, "wst", "1", "Hurt", "-"));
                    s.Guest.Add(New(50, kind, "901", name, "3.00", "2.00", "1", "0"));
                    Check($"{what}, {name}", clean, s, "GotFastAsItWasStruck", kind);
                }
        }

        // rush, 382.3 s: from -12.7 to 12.7 in 0.38 s
        [Test]
        private static void AShotThatABossDashedThroughOnOneScreen()
        {
            foreach (var (what, name, y, spark, endMs, hostsX, clean) in new[]
            {
                ("as recorded", "ImpactFire", "49.25", true, 200, "12.70", true), ("beside its way", "ImpactFire", "52.00", true, 200, "12.70", false), ("no spark", "ImpactFire", "49.25", false, 200, "12.70", false),
                ("it walks", "ImpactFire", "49.25", true, 900, "12.70", false), ("another sound", "Shatter", "49.25", true, 200, "12.70", false), ("the host's went elsewhere", "ImpactFire", "49.25", true, 200, "0.00", false),
            })
            {
                var s = new Session();
                foreach (var (side, late, x) in new[] { (s.Host, 0.0, hostsX), (s.Guest, 0.1, "12.70") })
                {
                    side.Add(New(49.75 + late, "snd", "901", "TeleStrike", "-12.70", "49.25", "1", "0"));
                    side.Add(New(49.9 + late + endMs / 1000.0, "snd", "902", "TeleStrike", x, "49.25", "1", "0"));
                }
                s.Guest.Add(New(50, "snd", "903", name, "0.59", y, "1", "0"));
                if (spark) s.Guest.Add(New(50, "cos", "904", "HitSparkEmitter", "0.75", y));
                Check(what, clean, s, "OnOneThatDashedPast", "snd");
            }
        }

        // rush, 442.0 s
        [Test]
        private static void APauseThatLongFramesHeldUp()
        {
            foreach (var (what, state, frameMs, lateMs, clean) in new[]
            {
                ("as recorded", "Paused", 250, 600, true), ("later than they were long", "Paused", 180, 600, false), ("no long frame", "Paused", 0, 600, false), ("no pause", "Dash", 250, 600, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "wst" && e.T > Session.T0 + 48000);
                foreach (string slot in new[] { "0", "1" })
                {
                    s.Host.Add(New(50, "wst", slot, state, "-"));
                    s.Guest.Add(New(50 + lateMs / 1000.0, "wst", slot, state, "-"));
                }
                if (frameMs > 0) foreach (double at in new[] { 49.3, 49.55, 49.8 }) s.Guest.Add(New(at, "feel", "-", "hitchMs", frameMs.ToString()));
                Check(what, clean, s, "PausedAfterLongFrames", "wst");
            }
        }

        // loop, 2027.5 s
        [Test]
        private static void ALungeInALongFrame()
        {
            foreach (var (what, name, frameMs, y, clean) in new[]
            {
                ("as recorded", "FinalBossSuperLunge", 138, "144.03", true), ("no long frame", "FinalBossSuperLunge", 0, "144.03", false),
                ("another attack", "FinalBossSlash", 138, "144.03", false), ("where he never was", "FinalBossSuperLunge", 138, "120.00", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    Enemy(side, "SuperFinalBoss", (49.93, name));
                    foreach (var e in side.Where(e => e.Kind == "ene" && e.Key == "900"))
                        (e.F[0], e.F[1]) = ("4.00", Session.N(147.5 - 30 * Math.Max(0, Math.Min(0.3, (e.T - Session.T0) / 1000.0 - 50))));
                }
                s.Host.Add(New(50, "atk", "901", "-", name, "4.00", "147.50"));
                s.Guest.Add(New(50.17, "atk", "901", "-", name, "4.00", y));
                if (frameMs > 0) s.Guest.Add(New(50.155, "feel", "-", "hitchMs", frameMs.ToString()));
                Check(what, clean, s, "LungedInALongFrame", "atk");
            }
        }

        // air 2026-12-28_08-49-00, 857.0 s: two that run by side by side
        [Test]
        private static void AnAimAtTheOtherOfTwoCloseBy()
        {
            foreach (var (what, here, otherIsThere, clean) in new[] { ("at the other one", "149", true, false), ("no other there", "149", false, true) })
            {
                var s = new Session(0);
                foreach (var (side, way) in new[] { (s.Host, "132"), (s.Guest, here) })
                {
                    foreach (var e in side.Where(e => e.Kind == "wiz"))
                    {
                        double on = Math.Max(-0.5, Math.Min(0.5, (e.T - Session.T0) / 1000.0 - 50)) * 2;
                        (e.F[0], e.F[1], e.F[3]) = e.Key == "0" ? (Session.N(-1.7 + on), Session.N(2.0), "Run") : otherIsThere ? (Session.N(-2.3 + on), Session.N(1.8), "Run") : ("60.00", "60.00", "Run");
                    }
                    side.Add(New(45, "esp", "900", "Archer", "0.00", "0.00"));
                    side.Add(New(50, "warn", "8000", "e900", "AimLine", "0.00", "0.00"));
                    side.Add(New(50.03, "turn", "w8000", way, "-"));
                }
                Check(what, clean, s, "AimsAtTheSameOneCloseBy", "warn");
            }
        }

        // loop, 1175.9 s. The archer stands at 0, 0.
        [Test]
        private static void AnAimAtOneCloseByThatStandsALittleElsewhere()
        {
            foreach (var (what, x, y, guestX, guestY, there, here, clean) in new[]
            {
                ("as recorded", -1.0, -1.5, -0.16, -1.5, "-118", "-96", true), ("earth, 68.1 s", 0.14, 0.67, 0.21, 0.57, "62", "39", true), ("earth, 473.2 s", -0.07, 0.58, -0.19, 0.58, "111", "136", true),
                ("the guest's points past it", -1.0, -1.5, -0.16, -1.5, "-118", "-80", false), ("the host's points past it", -1.0, -1.5, -0.16, -1.5, "-135", "-96", false),
                ("stands beside it", 0.14, 0.67, 0.21, 0.57, "62", "10", false), ("far away", 10.0, 0.0, 10.0, 3.5, "-2", "17", false), ("too far apart", -1.0, -1.5, 1.0, -1.5, "-118", "-62", false),
            })
            {
                var s = new Session(0);
                foreach (var (side, itsX, itsY, at, way) in new[] { (s.Host, x, y, 49.99, there), (s.Guest, guestX, guestY, 50.07, here) })
                {
                    foreach (var e in side.Where(e => e.Kind == "wiz")) (e.F[0], e.F[1], e.F[3]) = e.Key == "0" ? (Session.N(itsX), Session.N(itsY), "Idle") : ("60.00", "60.00", "Idle");
                    side.Add(New(45, "esp", "900", "Archer", "0.00", "0.00"));
                    side.Add(New(at, "warn", "8000", "e900", "AimLine", "0.00", "0.00"));
                    side.Add(New(at + 0.03, "turn", "w8000", way, "-"));
                }
                Check(what, clean, s, "AimsAtTheSameOneCloseBy", "warn");
            }
        }

        // playthrough-loop 2026-12-28_12-45-02, 541.2 s on the third screen: the message handlers "took" 635 ms and ran for 47 at most.
        [Test]
        private static void TheNoteSaysThatTheModsStagesWaited()
        {
            foreach (var (what, mod, cpu, busy, words) in new[]
            {
                ("as recorded", "857.00", "47.00", "100.00", "so the mod's stages did not run for at least 778 ms of theirs, but waited for the full computer"),
                ("the computer was not full", "857.00", "47.00", "40.00", "so the mod's stages did not run for at least 778 ms of theirs, but waited"),
                ("computer not recorded", "857.00", "47.00", "", "so the mod's stages did not run for at least 778 ms of theirs, but waited"),
                ("they ran", "857.00", "860.00", "100.00", ""), ("within the steps of the clock", "78.00", "47.00", "100.00", ""),
                ("not recorded how long it ran", "857.00", "", "100.00", ""),
            })
            {
                var s = new Session(0);
                void Add(params string[] fields) => s.Guest.Add(New(52.95, "feel", "-", fields));
                Add("hitchMs", "1146.00");
                Add("hitchModMs", mod, "message handlers", "635.00");
                if (cpu != "") Add("hitchCpuMs", cpu);
                if (busy != "") Add("hitchBusyPct", busy, "88");
                string note = Recording.Parse(s.GuestText(), "guest").CauseOf(Session.T0 + (long)Math.Round(52.95 * 1000));
                T.Check(words == "" ? !note.Contains("waited") : note.EndsWith(words, StringComparison.Ordinal), what + ": " + note);
            }
        }

        // earth, 740.5 s: the test put the wizard onto the archer as it began to aim.
        [Test]
        private static void AnAimAtOneThatTheTestPutsOntoTheArcher()
        {
            foreach (var (what, toX, clean) in new[] { ("as recorded", "100.00", true), ("beside it", "104.00", false) })
            {
                var s = new Session(0);
                foreach (var (side, at, way) in new[] { (s.Host, 49.99, "180"), (s.Guest, 50.07, "100") })
                {
                    side.Add(New(45, "esp", "900", "Archer", "100.00", "100.00"));
                    side.Add(New(at, "warn", "8000", "e900", "AimLine", "100.00", "100.00"));
                    side.Add(New(at + 0.03, "turn", "w8000", way, "-"));
                }
                s.Host.Add(New(50, "apart", "wizard", "0", "1", "92.00", "100.00", toX, "100.00"));
                Check(what, clean, s, "AimsAsATargetIsPutElsewhere", "warn");
            }
        }

        // attack-meets-1 2026-12-29_02-25-55, 173.7 s
        [Test]
        private static void ASpiritThatIsHitInTheFrameInWhichItStrikes()
        {
            foreach (var (what, prefab, theirs, theirMs, ours, ms, clean) in new[]
            {
                ("as recorded", "FlameZoneEnemy", "0.00", 596, "0.53", 611, true), ("the other way round", "FlameZoneEnemy", "0.53", 611, "0.00", 596, true),
                ("one of earth", "EarthZoneEnemy", "0.00", 596, "0.53", 611, true), ("another enemy", "Knight", "0.00", 596, "0.53", 611, false),
                ("it went on instead of being held", "FlameZoneEnemy", "0.00", 596, "0.30", 611, false), ("long after it struck", "FlameZoneEnemy", "0.00", 596, "0.70", 611, false),
                ("held less long", "FlameZoneEnemy", "0.00", 596, "0.53", 580, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) Enemy(side, prefab, (49, "Attack"));
                s.Host.Add(Picture(50.6, "Attack", "0.00", theirs, theirMs, 517));
                s.Guest.Add(Picture(50.6, "Attack", "0.00", ours, ms, 517));
                Check(what, clean, s, "HitAsItStruck", "pic");
            }
        }

        // rooms-earth-2 2026-12-29_16-53-24, 206.5 and 231.8 s: on the host the state before was there for one frame.
        [Test]
        private static void HeldInAStateThatFollowedAnotherAtOnce()
        {
            foreach (var (what, prefab, state, clip, whole, theirs, theirMs, ours, ms, clean) in new[]
            {
                ("a mage's volley", "SkeletonMage", "NeutralMageAttack", "Backhand", 500, "1.07", 730, "0.00", 711, true),
                ("a spirit of earth", "EarthZoneEnemy", "Attack", "Attack", 517, "0.00", 563, "0.57", 570, true),
                ("a spirit that struck long before", "EarthZoneEnemy", "Attack", "Attack", 517, "0.00", 563, "0.80", 570, false),
                ("a mage that let go long before", "SkeletonMage", "NeutralMageAttack", "Backhand", 500, "1.40", 730, "0.00", 711, false),
            })
            {
                var s = new Session();
                Enemy(s.Host, prefab, (49.985, "Chase"), (50, state), (50 + theirMs / 1000.0 + 0.002, "Dead"));
                Enemy(s.Guest, prefab, (49.8, "Chase"), (50.06, state), (50.06 + ms / 1000.0 + 0.002, "Dead"));
                s.Host.Add(New(50.002, "pic", "e900", "RunRight", "0.00", "0.00", "0", "17", "0.00", "983"));
                s.Guest.Add(New(50.062, "pic", "e900", "RunRight", "0.00", "0.05", "50", "67", "0.00", "983"));
                s.Host.Add(New(50.002 + theirMs / 1000.0, "pic", "e900", clip, "0.00", theirs, theirMs.ToString(), theirMs.ToString(), "0.00", whole.ToString()));
                s.Guest.Add(New(50.062 + ms / 1000.0, "pic", "e900", clip, "0.00", ours, ms.ToString(), ms.ToString(), "0.00", whole.ToString()));
                Check(what, clean, s, prefab == "SkeletonMage" ? "HitAsItStruck" : "LetGoAsItWasHit", "pic");
            }
        }

        // enemies-super-2 2026-12-29_16-59-54, 94.2 s
        [Test]
        private static void AStateThatWasOverInOneLongFrameOfTheGuest()
        {
            foreach (var (what, began, lasted, frame, clean) in new[]
            {
                ("as recorded", 50.0, 0.083, 126.5, true), ("no long frame", 50.0, 0.083, 17.0, false), ("it lasted beyond that frame", 50.0, 0.16, 126.5, false),
                ("it began long before that frame", 49.94, 0.143, 126.5, false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "OrbChargeFamiliar", (49, "Stand"), (began, "Attack"), (began + lasted, "Idle"));
                Enemy(s.Guest, "OrbChargeFamiliar", (49, "Stand"), (50.175, "Idle"));
                s.Host.Add(New(began + 0.001, "warn", "1", "e900", "AimLine", "0.00", "0.00"));
                s.Guest.Add(New(50.17, "feel", "-", "hitchMs", frame.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
                Check(what, clean, s, "OverInAStall", "est", "warn");
            }
        }

        // rooms-earth-2 2026-12-29_16-53-24, 274.6 s
        [Test]
        private static void ADeathThatWaitedForTheCopysAttackAsTheFloorWasLeft()
        {
            foreach (var (what, left, scene, clean) in new[] { ("as recorded", 50.152, 50.4, true), ("left later", 50.3, 50.5, false), ("the floor stays", 50.152, 0.0, false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    Enemy(side, "EarthLancer");
                    side.RemoveAll(e => e.Kind == "ene" && e.Key == "900" && e.T > Session.T0 + 50050 || e.Kind == "hp" && e.Key == "e900");
                    side.Add(New(48, "hp", "e900", "215"));
                    side.Add(New(left, "wst", "0", "Paused", "-"));
                    side.Add(New(left + 0.4, "wst", "0", "Idle", "-"));
                    if (scene > 0) side.Add(New(scene, "scene", "-", "Floor1"));
                }
                s.Host.Add(New(50.1, "hp", "e900", "0"));
                Check(what, clean, s, "FloorLeftAtOnce", "hp");
            }
        }

        // moments-3 2026-12-29_13-17-12, 42.9 s: the numbers are those of the recordings.
        [Test]
        private static void AWizardThatIsHitInTheFrameInWhichItsChargedArcanaStrikes()
        {
            foreach (var (what, cast, theirs, theirMs, ours, ms, clean) in new[]
            {
                ("as recorded", "UseShockNova", "0.00", 299, "0.36", 331, true), ("the other way round", "UseShockNova", "0.36", 331, "0.00", 299, true),
                ("put on elsewhere", "UseFrostBlock", "0.00", 299, "0.41", 331, true), ("another arcana", "UseShockLace", "0.00", 299, "0.36", 331, false),
                ("it went on instead of being held", "UseShockNova", "0.00", 299, "0.20", 331, false), ("long after it struck", "UseShockNova", "0.00", 299, "0.50", 340, false),
                ("held less long", "UseShockNova", "0.00", 299, "0.36", 270, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(49.95, "wst", "1", cast, cast));
                    side.Add(New(50.32, "wst", "1", "Hurt", "-"));
                    side.Add(New(50.6, "wst", "1", "Idle", "-"));
                }
                s.Host.Add(New(50.32, "pic", "w1", "GroundSlamUp", "0.00", theirs, theirMs.ToString(), theirMs.ToString(), "0.00", "500"));
                s.Guest.Add(New(50.32, "pic", "w1", "GroundSlamUp", "0.00", ours, ms.ToString(), ms.ToString(), "0.00", "500"));
                Check(what, clean, s, "LetGoAsItWasHit", "pic");
            }
        }

        // loop, 1736.9 s
        [Test]
        private static void ThePictureThatAFlameSpiritPutsToTheHalf()
        {
            foreach (var (what, prefab, from, to, ms, clean) in new[]
            {
                ("as recorded", "FlameZoneEnemy", "0.50", "1.01", 331, true), ("another enemy", "Knight", "0.50", "1.01", 331, false), ("from elsewhere", "FlameZoneEnemy", "0.30", "1.01", 331, false),
                ("much shorter", "FlameZoneEnemy", "0.50", "1.01", 250, false), ("ends elsewhere", "FlameZoneEnemy", "0.50", "1.40", 331, false), ("after a long frame", "FlameZoneEnemy", "0.50", "1.01", 260, true),
            })
            {
                var s = new Session();
                if (what == "after a long frame") s.Guest.Add(New(50.35 - 0.28, "feel", "-", "frameMs", "107.00"));
                foreach (var side in new[] { s.Host, s.Guest }) Enemy(side, prefab, (49, "Attack"));
                s.Host.Add(Picture(50.35, "Attack", "0.00", "1.01", 348, 517));
                s.Guest.Add(Picture(50.35, "Attack", from, to, ms, 517));
                Check(what, clean, s, "PutOnByItsStrokes", "pic");
            }
        }

        // enemies-flame 2027-01-01_21-56-13, 85.2 s
        [Test]
        private static void AFlameSpiritThatIsKilledInTheFrameOfItsBall()
        {
            foreach (var (what, clean) in new[]
            {
                ("as recorded", true), ("the other way round", true), ("another enemy", false), ("no ball on the guest", false), ("no ball on the host", false), ("the ball of another one", false),
                ("the ball before this one", false), ("it lived on", false), ("held less long", false), ("long after the ball", false), ("it went on instead of being held", false),
            })
            {
                var s = new Session();
                bool turned = what == "the other way round";
                string prefab = what == "another enemy" ? "Knight" : "FlameZoneEnemy";
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool guest = side == s.Guest, held = guest != turned;
                    int ms = held ? what == "held less long" ? 30 : 66 : what == "long after the ball" ? 133 : 83;
                    double ends = 50.35 + ms / 1000.0;
                    Enemy(side, prefab, (49, "Attack"), (ends - 0.002, what == "it lived on" ? "Idle" : "Dead"));
                    side.Add(Picture(50.3, "Attack", "0.50", "1.01", 331, 517)); // the beat before it: how long the picture is
                    side.Add(Picture(ends, "Attack", held ? "0.00" : "0.50", held ? what == "it went on instead of being held" ? "0.13" : "0.00" : what == "long after the ball" ? "0.63" : "0.53", ms, 517));
                    if (what == (guest ? "no ball on the guest" : "no ball on the host")) continue;
                    double ball = what == "the ball before this one" && guest ? 50.0 : held ? ends - 0.004 : 50.416;
                    side.Add(New(ball, "snd", "900", "FireballCast", what == "the ball of another one" && guest ? "7.00" : "1.00", "2.00", "1", "0", "0", "-1.00", "1.00"));
                }
                Check(what, clean, s, "KilledAsItsBallFlew", "pic");
            }
        }

        // loop, 1491.1 s
        [Test]
        private static void TheWindUpOfAGhoulThatALongFrameSkipped()
        {
            foreach (var (what, frameMs, from, clean) in new[] { ("as recorded", 97, "0.55", true), ("no long frame", 0, "0.55", false), ("from elsewhere", 97, "0.70", false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) Enemy(side, "GhoulLarge", (49, "Attack"));
                s.Host.Add(Picture(50.3, "AttackRight2", "0.33", "1.00", 300, 500));
                s.Guest.Add(Picture(50.35, "AttackRight2", from, "1.00", 225, 500));
                if (frameMs > 0) s.Guest.Add(New(50.124, "feel", "-", "hitchMs", frameMs.ToString()));
                Check(what, clean, s, "StrikesOutOfItsWindUp", "pic");
            }
        }

        // playthrough 2026-12-28_12-19-09, 156.2 s
        [Test]
        private static void IceThatWasReadyAsItsMakerWasStruck()
        {
            foreach (var (what, name, x, blowMs, guestsMs, clean) in new[]
            {
                ("as recorded", "Frozen", "1.13", 15, 332, true), ("another sound", "Glitter", "1.13", 15, 332, false), ("somewhere else", "Frozen", "4.00", 15, 332, false),
                ("no blow for long", "Frozen", "1.13", 90, 332, false), ("the guest's was ready", "Frozen", "1.13", 15, 380, false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "FrostArcher", (49.65, "Attack"), (50 + blowMs / 1000.0, "Hurt"));
                Enemy(s.Guest, "FrostArcher", (49.72, "Attack"), (49.72 + guestsMs / 1000.0, "Hurt"));
                s.Host.Add(New(50, "snd", "903", name, x, "2.00", "1", "0"));
                Check(what, clean, s, "IceReadyAsItsMakerWasStruck", "snd");
            }
        }

        // loop 2026-12-28_12-45-02, 1860.2 s
        [Test]
        private static void PoisonOnACrateThatItBroke()
        {
            foreach (var (what, name, x, guestsWood, clean) in new[]
            {
                ("as recorded", "ImpactPoison", "20.00", true, true), ("another sound", "ImpactFire", "20.00", true, false), ("elsewhere", "ImpactPoison", "23.00", true, false),
                ("the crate stands on the guest", "ImpactPoison", "20.00", false, false),
            })
            {
                var s = new Session();
                s.Host.Add(New(50, "snd", "904", name, x, "30.00", "1", "0"));
                s.Host.Add(New(50.001, "snd", "905", "WoodBreak", "20.00", "29.00", "1", "0"));
                if (guestsWood) s.Guest.Add(New(50.016, "snd", "905", "WoodBreak", "20.00", "29.00", "1", "0"));
                Check(what, clean, s, "OnWoodThatItBroke", "snd");
            }
        }

        // loop 2026-12-28_12-45-02, 1250.8 s
        [Test]
        private static void TheCircleOfAnAttackThatABlowEndedAtOnce()
        {
            foreach (var (what, name, lastedMs, guestBegan, clean) in new[]
            {
                ("as recorded", "CastingCircle", 33, false, true), ("another warning", "AimLine", 33, false, false), ("it went on for longer", "CastingCircle", 90, false, false),
                ("the guest began it", "CastingCircle", 33, true, false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "FrostMage", (50, "FrostMageSummonBlizzard"), (50 + lastedMs / 1000.0, "Hurt"));
                if (guestBegan) Enemy(s.Guest, "FrostMage", (50.04, "FrostMageSummonBlizzard"), (50.09, "Hurt")); else Enemy(s.Guest, "FrostMage", (50.04, "Hurt"));
                s.Host.Add(New(50.001, "warn", "8000", "-", name, "8.00", "2.00"));
                Check(what, clean, s, "OfAnAttackOfAFrame", "warn");
            }
        }

        // loop 2026-12-28_12-45-02, 591.2 s
        [Test]
        private static void ArrowsOfAWindSpiritThatWasJustStruck()
        {
            foreach (var (what, name, beforeMs, hostsBlow, y, clean) in new[]
            {
                ("as recorded", "WindZoneAttack", 2, true, "3.32", true), ("another attack", "FlameZoneAttack", 2, true, "3.32", false), ("long before the blow", "WindZoneAttack", 60, true, "3.32", false),
                ("no blow on the host", "WindZoneAttack", 2, false, "3.32", false), ("elsewhere", "WindZoneAttack", 2, true, "9.00", false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "WindZoneEnemy", (49, "Attack"), (50, hostsBlow ? "Hurt" : "Chase"));
                Enemy(s.Guest, "WindZoneEnemy", (49.04, "Attack"), (50.04, "Hurt"));
                s.Guest.Add(New(50.04 - beforeMs / 1000.0, "atk", "8000", "-", name, "0.62", y, "0.00", "3"));
                Check(what, clean, s, "ShotAsItsMakerWasStruck", "atk");
            }
        }

        // playthrough-air 2026-12-28_13-56-11, 952.4 s
        [Test]
        private static void TheSecondSwingOfARogueThatABlowEndedAtOnce()
        {
            foreach (var (what, lastedMs, from, blow, clean) in new[]
            {
                ("as recorded", 16, "0.40", "Hurt", true), ("the second went on", 116, "0.40", "Hurt", false), ("not like the first", 16, "0.60", "Hurt", false), ("no blow", 16, "0.40", "Chase", false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "Rogue", (49.87, "Attack"), (50, "Attack"), (50.016 + lastedMs / 1000.0, blow));
                Enemy(s.Guest, "Rogue", (49.95, "Attack"), (50.05, blow));
                s.Host.Add(Picture(50, "Attack", "0.40", "0.63", 116, 500));
                s.Host.Add(Picture(50.016 + lastedMs / 1000.0, "Attack", "0.25", "0.28", lastedMs, 500));
                s.Guest.Add(Picture(50.054, "Attack", from, "0.77", 83, 500));
                Check(what, clean, s, "SecondSwingOfAFrame", "pic");
            }
        }

        // loop, 1106.4 s; rooms-ice-1 2026-12-28_16-06-07, 174.1 s
        [Test]
        private static void ALancerThatWasHitJustAsItLanded()
        {
            foreach (var (what, prefab, to, blow, ms, clean) in new[]
            {
                ("as recorded", "FrostLancer", "1.03", "Hurt", 484, true), ("another one", "Lancer", "1.03", "Hurt", 484, false), ("it went on", "FrostLancer", "1.60", "Hurt", 484, false), ("no blow", "FrostLancer", "1.03", "Chase", 484, false),
                ("killed two frames after it landed", "FrostLancer", "1.06", "Dead", 451, true), ("three frames", "FrostLancer", "1.09", "Dead", 451, false),
                ("the other was in the air for longer", "FrostLancer", "1.06", "Dead", 500, false),
            })
            {
                var s = new Session();
                double ends = 49.526 + ms / 1000.0;
                Enemy(s.Host, prefab, (49.5, "IceWave"), (50, blow));
                Enemy(s.Guest, prefab, (49.5, "IceWave"), (ends, blow));
                s.Host.Add(Picture(50, "JumpAlt", "0.00", to, 500, 517));
                s.Guest.Add(Picture(ends, "JumpAlt", "0.00", "0.00", ms, 517));
                Check(what, clean, s, "LandedAsItWasHit", "pic");
            }
        }

        // moments-3 2026-12-29_02-19-58, 274.9 to 277.7 s: its times in ms, from the first blow on.
        [Test]
        private static void StepsBetweenBlowsAfterAStandstill()
        {
            foreach (var (what, frame, lost, clean) in new[]
                { ("as recorded", "260.85", 0, true), ("no long frame", "20.00", 0, false), ("a blow that the guest never showed", "260.85", 2, false) })
            {
                var s = new Session();
                (double, string)[] At(params (int Ms, string State)[] steps) => steps.Select(x => (50 + x.Ms / 1000.0, x.State)).ToArray();
                const string H = "Hurt", C = "Chase";
                Enemy(s.Host, "Knight", At((0, H), (83, H), (232, C), (298, H), (447, C), (497, H), (646, C), (759, H), (908, C), (924, H), (1073, C), (1123, H), (1272, C), (1339, H), (1488, C),
                    (1554, H), (1703, C), (1752, H), (1901, C), (1968, H), (2034, H), (2117, H), (2299, H), (2449, C), (2498, H), (2647, C), (2713, H), (2862, C), (2913, H), (3061, C)));
                var guests = At((243, H), (255, C), (302, H), (467, C), (501, H), (665, C), (799, H), (948, H), (1113, C), (1145, H), (1312, C), (1345, H), (1511, C),
                    (1594, H), (1759, C), (1793, H), (1959, C), (1992, H), (2040, H), (2140, H), (2340, H), (2505, C), (2538, H), (2703, C), (2737, H), (2902, C), (2935, H), (3102, C)).ToList();
                if (lost > 0) guests.RemoveAll(x => x.Item1 > 51.5 && x.Item1 < 52.3);
                Enemy(s.Guest, "Knight", guests.ToArray());
                s.Guest.Add(New(50.254, "feel", "-", "hitchMs", frame));
                Check(what, clean, s, "BreathBetweenBlows", "est");
            }
        }

        // moments-4 2026-12-29_01-40-28, 377.6 s
        [Test]
        private static void WhatACastDidThatABlowCutAsItBegan()
        {
            foreach (var (what, hostsBlow, guestsBlow, end, sound, x, clean) in new[]
            {
                ("as recorded", 50.002, 50.034, "Hurt", 50.016, "3.00", true), ("the host's went on for a while", 50.09, 50.1, "Hurt", 50.016, "3.00", false),
                ("nothing met the guest's", 50.002, 50.034, "Idle", 50.016, "3.00", false), ("elsewhere", 50.002, 50.034, "Hurt", 50.016, "9.00", false),
                ("before it was cut there too", 50.018, 50.034, "Hurt", 50.016, "3.00", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind is "wiz" or "wst" && e.Key == "1" && e.T >= Session.T0 + 48000 && e.T < Session.T0 + 53000);
                    for (double t = 48; t < 53; t += 0.1) side.Add(New(t, "wiz", "1", "3.00", "2.00", "100", "Idle", "1"));
                    side.Add(New(48, "wst", "1", "Idle", "-"));
                    side.Add(New(50, "wst", "1", "UseWindSlam", "-"));
                }
                s.Host.Add(New(hostsBlow, "wst", "1", "Hurt", "-"));
                s.Guest.Add(New(guestsBlow, "wst", "1", end, "-"));
                s.Guest.Add(New(sound, "snd", "900", "WindCircle", x, "2.00", "1", "0", "0", "0.50", "0.75"));
                Check(what, clean, s, "OfAStateCutAsItBegan", "snd");
            }
        }

        // moments-4 2026-12-31_21-23-26, 120.9 s
        [Test]
        private static void WhatACastDidInTheMillisecondInWhichTheWordOfItsEndCame()
        {
            foreach (var (what, hostsFall, end, first, x, clean) in new[]
            {
                ("as recorded", 50.001, "Fall", true, "3.00", true), ("written behind the fall", 50.001, "Fall", false, "3.00", false), ("the host's went on for longer", 50.09, "Fall", true, "3.00", false),
                ("the guest's was not stopped", 50.001, "Idle", true, "3.00", false), ("elsewhere", 50.001, "Fall", true, "9.00", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind is "wiz" or "wst" && e.Key == "1" && e.T >= Session.T0 + 48000 && e.T < Session.T0 + 53000);
                    for (double t = 48; t < 53; t += 0.1) side.Add(New(t, "wiz", "1", "3.00", "2.00", "100", "Idle", "1"));
                    side.Add(New(48, "wst", "1", "Idle", "-"));
                }
                s.Host.Add(New(50, "wst", "1", "UseFlameWolf", "-"));
                s.Host.Add(New(hostsFall, "wst", "1", "Fall", "-"));
                s.Guest.Add(New(50.013, "wst", "1", "UseFlameWolf", "-"));
                var burst = New(50.022, "cos", "900", "FireExplosion", x, "2.00", "0.00", "0", "4-4-4-4", "Effect");
                if (first) s.Guest.Add(burst);
                s.Guest.Add(New(50.022, "wst", "1", end, "-"));
                if (!first) s.Guest.Add(burst);
                Check(what, clean, s, "OfAStateCutAsItBegan", "cos");
            }
        }

        // moments-versus 2026-12-29_03-12-04, 74.2 s
        [Test]
        private static void ALeapThatBeganInTheFrameOfTheBlow()
        {
            foreach (var (what, leap, x, guests, clean) in new[]
            {
                ("as recorded", 50.001, "3.00", "Hurt", true), ("a while before the blow", 49.95, "3.00", "Hurt", false), ("elsewhere", 50.001, "5.00", "Hurt", false),
                ("the guest's was not struck", 50.001, "3.00", "Idle", false),
            })
            foreach (string kind in new[] { "snd", "cos", "atk" })
            {
                if (kind == "atk" && x != "3.00") continue;
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind is "wiz" or "wst" && e.Key == "1" && e.T >= Session.T0 + 48000 && e.T < Session.T0 + 53000);
                    for (double t = 48; t < 53; t += 0.1) side.Add(New(t, "wiz", "1", "3.00", "2.00", "100", "Idle", "1"));
                    side.Add(New(48, "wst", "1", "Idle", "-"));
                    side.Add(New(49.6, "wst", "1", "UseEarthRebound", "-"));
                }
                s.Host.Add(New(50.002, "wst", "1", "Hurt", "-"));
                s.Guest.Add(New(50.014, "wst", "1", guests, "-"));
                s.Host.Add(kind == "snd" ? New(leap, "snd", "900", "StandardJump", x, "2.00", "1", "0", "0", "-1.00", "1.00")
                    : kind == "cos" ? New(leap, "cos", "900", "DustEmitter", x, "2.50", "-", "-", "-", "-") : New(leap, "atk", "900", "-", "Player1", "6.50", "2.00"));
                Check($"{what}, {kind}", clean, s, "DueAsTheBlowCame", kind);
            }
        }

        // moments-versus 2026-12-29_03-12-04, 132.4 s
        [Test]
        private static void APictureThatNobodySaw()
        {
            foreach (var (what, hostHides, guestBack, clean) in new[] { ("as recorded", true, 0.0, true), ("seen on the host", false, 0.0, false), ("back on the guest", true, 50.5, false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind is "wiz" or "wst" && e.Key == "1" && e.T >= Session.T0 + 48000 && e.T < Session.T0 + 53000);
                    side.Add(New(48, "wst", "1", "UseChaosDrop", "-"));
                    for (double t = 48; t < 53; t += 0.1)
                        side.Add(New(t, "wiz", "1", "3.00", "2.00", "100", "UseChaosDrop", "1", side == s.Host && t is > 50 and < 51.2 ? "HurtRight" : "IdleRight"));
                }
                if (hostHides) s.Host.Add(New(49.9, "sign", "w1", "Hidden", "1.00"));
                s.Guest.Add(New(49.9, "sign", "w1", "Hidden", "1.00"));
                if (guestBack > 0) s.Guest.Add(New(guestBack, "sign", "w1", "Hidden", "0.00"));
                Check(what, clean, s, "HiddenOnBoth", "wiz");
            }
        }

        // last-shots 2026-12-30_22-49-46, 17.7 s: hit right after its throw on both screens, and the guest's picture ended a slow frame later.
        [Test]
        private static void ARogueThatWasHitBeforeASlowFrame()
        {
            foreach (var (what, slow, ago, ours, clean) in new[]
            {
                ("as recorded", 38.7, 0.041, "1.04", true), ("no slow frame", 0, 0.041, "1.04", false), ("the blow was a frame earlier", 38.7, 0.075, "1.04", false),
                ("it had struck long before", 38.7, 0.041, "1.30", false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "WindRogue", (49.5, "WindRogueWindShuriken"), (50.016, "Hurt"));
                Enemy(s.Guest, "WindRogue", (49.558, "WindRogueWindShuriken"), (50.115 - ago, "Hurt"));
                if (slow > 0) s.Guest.Add(New(50.128, "feel", "-", "slowMs", slow.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                s.Host.Add(Picture(50.027, "Backhand", "0.00", "0.00", 517, 500));
                s.Guest.Add(Picture(50.115, "Backhand", "0.00", ours, 528, 500));
                Check(what, clean, s, "LetGoAsItWasHit", "pic");
            }
        }

        // last-shots 2026-12-30_21-26-58, 55.2 s: the host's rogue struck and was hit after a frame of 111 ms, its copy had struck in time and went on for 85 ms.
        [Test]
        private static void ARogueThatWasHitAsItThrewInALongFrameOfTheHost()
        {
            foreach (var (what, frame, ours, blow, clean) in new[]
            {
                ("as recorded", 111, "1.17", "Hurt", true), ("no long frame", 0, "1.17", "Hurt", false), ("a shorter one than it went on for", 84, "1.17", "Hurt", false),
                ("it went on for longer than that frame", 111, "1.30", "Hurt", false), ("no blow", 111, "1.17", "Chase", false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "WindRogue", (49.5, "WindRogueWindShuriken"), (50.077, blow));
                Enemy(s.Guest, "WindRogue", (49.566, "WindRogueWindShuriken"), (50.146, blow));
                if (frame > 0) s.Host.Add(New(50.071, "feel", "-", "hitchMs", frame.ToString()));
                s.Host.Add(Picture(50.077, "Backhand", "0.00", "0.00", 559, 500));
                s.Guest.Add(Picture(50.146, "Backhand", "0.00", ours, 546, 500));
                Check(what, clean, s, "LetGoAsItWasHit", "pic");
            }
        }

        // last-shots 2026-12-29_01-26-37: a wind rogue's and a frost archer's
        [Test]
        private static void AnEnemyThatWasHitJustAsItLetGo()
        {
            foreach (var (what, to, blow, guestMs, hostMs, clean) in new[]
            {
                ("put to its end", "1.03", "Hurt", 497, 481, true), ("put to its half", "0.53", "Hurt", 497, 481, true), ("it went on", "0.80", "Hurt", 497, 481, false),
                ("no blow", "1.03", "Chase", 497, 481, false), ("held for longer", "1.03", "Hurt", 497, 540, false), ("put nowhere", "0.40", "Hurt", 497, 481, false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "WindRogue", (49.5, "WindRogueWindShuriken"), (49.5 + hostMs / 1000.0, blow));
                Enemy(s.Guest, "WindRogue", (49.5, "WindRogueWindShuriken"), (49.5 + guestMs / 1000.0, blow));
                s.Host.Add(Picture(49.5 + hostMs / 1000.0, "Backhand", "0.00", "0.00", hostMs, 500));
                s.Guest.Add(Picture(49.5 + guestMs / 1000.0, "Backhand", "0.00", to, guestMs, 500));
                Check(what, clean, s, "LetGoAsItWasHit", "pic");
            }
            // last-shots 2026-12-29_04-27-19, 194.3 s: killed as it struck, and the copy waits for the end of its attack
            foreach (var (what, to, dies, guestMs, clean) in new[]
            {
                ("a frost archer's", "0.67", true, 562, true), ("it lived on", "0.67", false, 562, false), ("no longer than the host's", "0.67", true, 513, false),
                ("it had struck long before", "0.80", true, 562, false),
            })
            {
                var s = new Session();
                foreach (var (side, ms, end) in new[] { (s.Host, 513, "0.00"), (s.Guest, guestMs, to) })
                {
                    Enemy(side, "FrostArcher", (49.5, "FrostArcherIceTrap"), (49.5 + ms / 1000.0, dies ? "Dead" : "Hurt"));
                    if (dies) side.Add(New(49.5 + ms / 1000.0, "edie", "900"));
                    side.Add(Picture(49.5 + ms / 1000.0, "Throw", "0.00", end, ms, 500));
                }
                Check(what, clean, s, "LetGoAsItWasHit", "pic");
            }
            // moments-versus 2026-12-29_03-08-54, 80.7 s: a wizard's Shock Nova, struck in the frame of its stroke on the host and in the next on the guest.
            foreach (var (what, end, blow, guestMs, hostMs, clean) in new[]
            {
                ("a wizard's, a frame apart", "0.33", "Hurt", 331, 314, true), ("held for longer", "0.33", "Hurt", 360, 314, false), ("no blow", "0.33", "Idle", 331, 314, false)
            })
            {
                var s = new Session();
                foreach (var (side, ms, to) in new[] { (s.Host, hostMs, "0.00"), (s.Guest, guestMs, end) })
                {
                    side.Add(New(49.5, "wst", "1", "UseShockNova", "UseShockNova"));
                    side.Add(New(49.5 + ms / 1000.0, "wst", "1", blow, "-"));
                    var picture = Picture(49.5 + ms / 1000.0, "GroundSlamDown", "0.00", to, ms, 500);
                    side.Add(New(49.5 + ms / 1000.0, "pic", "w1", picture.F));
                }
                Check(what, clean, s, "LetGoAsItWasHit", "pic");
            }
        }

        // relics-duel-2 2026-12-28_00-07-49, 145.6 s
        [Test]
        private static void TheOwnWizardIsFreeForAMomentBeforeItFalls()
        {
            foreach (var (what, slot, idleAt, fallAt, hostsFall, next, x, clean) in new[]
            {
                ("as recorded", "1", 50.266, 50.34, 50.26, "Fall", "3.00", true), ("a friend's copy", "0", 50.266, 50.34, 50.26, "Fall", "3.00", false),
                ("free long before the host's fell", "1", 50.16, 50.34, 50.26, "Fall", "3.00", false), ("the word took too long", "1", 50.266, 50.56, 50.26, "Fall", "3.00", false),
                ("it did not fall", "1", 50.266, 50.34, 50.26, "Run", "3.00", false), ("stood elsewhere", "1", 50.266, 50.34, 50.26, "Fall", "6.00", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind is "wiz" or "wst" && e.Key == slot && e.T >= Session.T0 + 48000 && e.T < Session.T0 + 53000);
                    for (double t = 48; t < 53; t += 0.1) side.Add(New(t, "wiz", slot, side == s.Host ? "3.00" : x, "2.00", "100", "Idle", "1"));
                    side.Add(New(48, "wst", slot, "Idle", "-"));
                    side.Add(New(50, "wst", slot, "Hurt", "-"));
                }
                s.Host.Add(New(hostsFall, "wst", slot, "Fall", "-"));
                s.Guest.Add(New(idleAt, "wst", slot, "Idle", "-"));
                s.Guest.Add(New(fallAt, "wst", slot, next, "-"));
                Check(what, clean, s, "FreeAtTheEdge", "wst");
            }
        }

        // moments-random 2026-12-31_16-02-11, 268.5 s: it stood on both screens, ran for 50 ms and began a cast; the host's fell 3 ms after the run began.
        [Test]
        private static void TheOwnWizardRunsOffAsTheHostsFalls()
        {
            foreach (var (what, slot, runAt, fallAt, last, x, casts, clean) in new[]
            {
                ("as recorded", "1", 50.484, 50.585, "Fall", "3.00", true, true), ("without a cast", "1", 50.484, 50.585, "Fall", "3.00", false, true), ("a friend's copy", "0", 50.484, 50.585, "Fall", "3.00", true, false),
                ("it ran long before", "1", 50.40, 50.585, "Fall", "3.00", true, false), ("the word took too long", "1", 50.484, 50.72, "Fall", "3.00", true, false),
                ("it did not fall", "1", 50.484, 50.585, "Idle", "3.00", true, false), ("stood elsewhere", "1", 50.484, 50.585, "Fall", "6.00", true, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind is "wiz" or "wst" && e.Key == slot && e.T >= Session.T0 + 48000 && e.T < Session.T0 + 53000);
                    for (double t = 48; t < 53; t += 0.1) side.Add(New(t, "wiz", slot, side == s.Host ? "3.00" : x, "2.00", "100", "Idle", "1"));
                    side.Add(New(48, "wst", slot, "Hurt", "-"));
                    side.Add(New(50.24, "wst", slot, "Idle", "-"));
                }
                s.Host.Add(New(50.487, "wst", slot, "Fall", "-"));
                s.Guest.Add(New(runAt, "wst", slot, "Run", "-"));
                if (casts) s.Guest.Add(New(50.534, "wst", slot, "SummonTumbleFist", "SummonTumbleFist"));
                s.Guest.Add(New(fallAt, "wst", slot, last, "-"));
                Check(what, clean, s, "FreeAtTheEdge", "wst");
            }
        }

        // playthrough-loop 2026-12-28_17-12-09, 1199.1 s
        [Test]
        private static void AnAimLineOfAStateShorterThanAGlimpse()
        {
            foreach (var (what, lineAt, nextAt, clean) in new[]
            {
                ("as recorded", 50.022, 50.034, true), ("in its first moment", 50.0, 50.034, true), ("it aimed for longer", 50.022, 50.12, false), ("the line of what came next", 50.05, 50.034, false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "EarthArcher", (49, "EarthArcherVineWave"), (50, "Attack"), (nextAt, "EarthArcherPoisonBomb"));
                Enemy(s.Guest, "EarthArcher", (49, "EarthArcherVineWave"), (nextAt, "EarthArcherPoisonBomb"));
                s.Host.Add(New(lineAt, "warn", "342", "e900", "AimLine", "1.00", "2.00"));
                Check(what, clean, s, lineAt == 50.0 ? "BegunAndStopped" : "DrawnInAGlimpse", "warn");
            }
        }

        // last-boss 2026-12-30_00-09-53, 38.1 s
        [Test]
        private static void TheLineOfABeamThatWasStoppedBeforeItCame()
        {
            foreach (var (what, name, hostEnds, guestEnds, beam, clean) in new[]
            {
                ("as recorded", "AimLine", 50.067, 50.093, "FinalBossChaosBeam", true), ("it was due before the end", "AimLine", 50.067, 50.2, "FinalBossChaosBeam", false),
                ("the host's line went on alone", "AimLine", 50.6, 50.093, "FinalBossChaosBeam", false), ("no beam", "AimLine", 50.067, 50.093, "FinalBossChaosWave", false),
                ("another warning", "CastingCircle", 50.067, 50.093, "FinalBossChaosBeam", false),
            })
            {
                var s = new Session();
                foreach (var (side, late, ends) in new[] { (s.Host, 0.0, 50.067), (s.Guest, 0.111, guestEnds) })
                {
                    side.Add(New(49.486 + late, "warn", "810", "-", name, "100.00", "100.00"));
                    side.Add(New(49.6 + late, "atk", "811", "-", beam, "100.00", "102.00"));
                    side.Add(New(ends, "went", "w810", "100.00", "100.00"));
                }
                s.Host.Add(New(50, "warn", "812", "-", name, "100.00", "100.00"));
                s.Host.Add(New(hostEnds, "went", "w812", "100.00", "100.00"));
                Check(what, clean, s, "LineOfABeamStoppedBeforeIt", "warn");
            }
        }

        // playthrough-loop 2026-12-29_21-47-35, 569.6 s
        [Test]
        private static void TheLineOfACyclopsThatWasStruckAtOnce()
        {
            foreach (var (what, blowAt, x, there, clean) in new[]
            {
                ("as recorded", 50.015, "1.00", false, true), ("it aimed for longer", 50.2, "1.00", false, false), ("far from it", 50.015, "4.00", false, false), ("the copy began it too", 50.015, "1.00", true, false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "Cyclops", (49, "Idle"), (50, "Laser"), (blowAt, "Hurt"));
                if (there) Enemy(s.Guest, "Cyclops", (49, "Idle"), (50.03, "Laser"), (50.045, "Hurt"));
                else Enemy(s.Guest, "Cyclops", (49, "Idle"), (blowAt + 0.03, "Hurt"));
                s.Host.Add(New(50, "warn", "342", "-", "LaserLine", x, "3.30"));
                Check(what, clean, s, "LineOfOneThatWasStruckAtOnce", "warn");
            }
        }

        // spells-chaos 2026-12-29_00-09-47, 115.1 s
        [Test]
        private static void AnAttackCutShortByABlowBeforeItHurtAnybody()
        {
            foreach (var (what, struckAt, blowAt, next, hurts, guestToo, clean) in new[]
            {
                ("as recorded", 50.006, 50.032, "Hurt", false, false, true), ("a frame later", 50.02, 50.04, "Hurt", false, false, false), ("it lasted longer", 50.006, 50.12, "Hurt", false, false, false), ("it had struck", 50.006, 50.032, "Hurt", true, false, false),
                ("no blow ended it", 50.006, 50.032, "Chase", false, false, false), ("the guest was in that state too", 50.006, 50.032, "Hurt", false, true, false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "Knight", (49, "Chase"), (50, "Attack"), (blowAt, next));
                if (guestToo) Enemy(s.Guest, "Knight", (49, "Chase"), (50.01, "Attack"), (blowAt + 0.036, next));
                else Enemy(s.Guest, "Knight", (49, "Chase"), (blowAt + 0.036, next));
                s.Host.Add(New(struckAt, "atk", "901", "e900", "NeutralKnightAttack", "1.00", "3.00"));
                if (hurts)
                    foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(50.02, "hit", "w1", "10", "0", "e900"));
                // That game drew 60 pictures a second, and the strike came 6 ms after the state: in the same one.
                foreach (var e in s.Host.Where(e => e.Kind == "feel" && e.F[0] == "frameMs")) e.F[1] = "16.70";
                Check(what, clean, s, "StruckNobodyInAGlimpse", "atk");
            }
        }

        // The same run, 2089.6 s
        [Test]
        private static void TheLinesOfAnOrbThatFellInTheNextFrame()
        {
            foreach (var (what, prefab, fell, x, skill, guestFalls, clean) in new[]
            {
                ("as recorded", "LaserOrb", 50.047, "1.35", "NeutralLaserOrbAttack", true, true), ("it stood for longer", "LaserOrb", 50.2, "1.35", "NeutralLaserOrbAttack", true, false),
                ("another one's", "LaserOrb", 50.047, "4.35", "NeutralLaserOrbAttack", true, false), ("another attack", "LaserOrb", 50.047, "1.35", "NeutralMiniBlobAttack", true, false),
                ("another enemy", "Knight", 50.047, "1.35", "NeutralLaserOrbAttack", true, false), ("the guest's did not fall", "LaserOrb", 50.047, "1.35", "NeutralLaserOrbAttack", false, false),
            })
            {
                var s = new Session();
                Enemy(s.Host, prefab, (50, "Attack"), (fell, "Dead"));
                if (guestFalls) Enemy(s.Guest, prefab, (50.03, "Attack"), (fell + 0.01, "Dead"));
                else Enemy(s.Guest, prefab, (50.03, "Attack"));
                foreach (var y in new[] { "2.65", "3.35" }) s.Host.Add(New(50.033, "atk", "10034" + y[0], "-", skill, x, y));
                Check(what, clean, s, "LinesOfAnOrbThatFellAtOnce", "atk");
            }
        }

        // last-boss-3 2027-01-01_03-47-26, 37.5 s: the orb went with its boss, without the state Dead, and the copy had not begun its attack
        [Test]
        private static void LinesOfAnOrbThatWentWithItsBoss()
        {
            foreach (var (what, gone, guestGoes, clean) in new[] { ("as recorded", 50.056, true, true), ("its lines stood for longer", 50.2, true, false), ("the guest's stayed", 50.056, false, false) })
            {
                var s = new Session();
                Enemy(s.Host, "LaserOrb", (49, "Idle"), (50, "Attack"));
                Enemy(s.Guest, "LaserOrb", (49.03, "Idle"));
                s.Host.Add(New(gone, "edie", "900"));
                if (guestGoes) s.Guest.Add(New(gone + 0.05, "edie", "900"));
                foreach (var y in new[] { "2.65", "3.35" }) s.Host.Add(New(50.033, "atk", "10034" + y[0], "-", "NeutralLaserOrbAttack", "1.35", y));
                Check(what, clean, s, "LinesOfAnOrbThatFellAtOnce", "atk");
            }
        }

        // The same run, 1210.7 s
        [Test]
        private static void OneThatWasHitAsItWokeNeverAimed()
        {
            foreach (var (what, hostWakes, guestWakes, guestHurt, blow, clean) in new[]
            {
                ("as recorded", 50.002, 50.143, 50.183, "Hurt", true), ("the host's was awake for long", 49.5, 50.143, 50.183, "Hurt", false),
                ("the guest's was awake in time", 50.002, 49.99, 50.09, "Hurt", false), ("the guest's was hit later", 50.002, 50.143, 50.26, "Hurt", false),
                ("no blow ended it", 50.002, 50.143, 50.183, "Chase", false), ("the host's woke two pictures on", 50.03, 50.143, 50.183, "Hurt", false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "OrbChargeFamiliar", (50, "Attack"), (50.078, blow));
                Enemy(s.Guest, "OrbChargeFamiliar", (guestHurt, blow));
                s.Host.Add(New(hostWakes, "wake", "900"));
                s.Guest.Add(New(guestWakes, "wake", "900"));
                s.Host.Add(New(50, "warn", "348", "e900", "AimLine", "1.00", "2.00"));
                Check(what, clean, s, "HitAsItWoke", "est", "warn");
            }
        }

        // attack-meets-4 2026-12-29_15-09-22, 183.5 s: a laser orb stood anew in the frame after it woke, and the copy took that as its first state.
        [Test]
        private static void AnOrbThatStoodAnewAsItWokeNeedNotBeginOnTheCopy()
        {
            foreach (var (what, hostWakes, guestWakes, stands, guestNext, clean) in new[]
            {
                ("as recorded", 49.569, 49.592, 49.6, "Attack", true), ("the host's was awake for long", 49.2, 49.592, 49.6, "Attack", true),
                ("nothing woke", 0.0, 0.0, 49.6, "Attack", true), ("the guest's went on to something else", 49.569, 49.592, 49.6, "Hurt", false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "LaserOrb", (48.6, "Idle"), (stands, "Idle"), (49.849, "Attack"));
                Enemy(s.Guest, "LaserOrb", (48.6, "Idle"), (49.907, guestNext));
                if (hostWakes > 0) s.Host.Add(New(hostWakes, "wake", "900"));
                if (guestWakes > 0) s.Guest.Add(New(guestWakes, "wake", "900"));
                Check(what, clean, s, clean ? "StandsAnew" : "-", "est");
            }
        }

        // attack-meets-4 2027-01-01_07-51-36, 418.0 s: both stood anew and died soon after, the guest's so soon that its standing was a glimpse.
        [Test]
        private static void AnOrbThatStoodAnewAndDied()
        {
            foreach (var (what, state, guest, clean) in new[]
            {
                ("the copy stood only once", "Idle", new[] { (49.698, "Idle") }, true),
                ("the copy did something else", "Idle", new[] { (49.698, "Idle"), (50.3, "Roam") }, false), ("the copy left its standing before", "Idle", new[] { (49.698, "Idle"), (51.6, "Hurt") }, false),
                ("it ran on three times, the copy once", "Chase", new[] { (49.698, "Chase") }, false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "LaserOrb", (48.6, "Attack"), (49.701, state), (49.734, state), (51.739, state));
                Enemy(s.Guest, "LaserOrb", guest.Prepend((48.57, "Attack")).ToArray());
                foreach (var (side, dies) in new[] { (s.Host, 51.857), (s.Guest, 51.79) })
                {
                    side.RemoveAll(e => e.Kind == "ene" && e.Key == "900" && e.T > Session.T0 + (long)(dies * 1000));
                    side.Add(New(dies, "edie", "900"));
                }
                Check(what, clean, s, clean ? "StandsAnew" : "-", "est");
            }
        }

        // attack-meets-4 2027-01-01_07-29-34, 205.6 s: the floor was left 0.7 s after that, just as the host's began its attack.
        [Test]
        private static void AnOrbThatStoodAnewAsItWokeAndTheFloorWasLeft()
        {
            foreach (var (what, hostWakes, guestWakes, hostNext, dark, guestToo, clean) in new[]
            {
                ("as recorded", 49.569, 49.570, 50.312, 50.298, "", true), ("the host's never went on", 49.569, 49.570, 0.0, 50.298, "", true),
                ("the host's was awake for long", 49.2, 49.570, 50.312, 50.298, "", true), ("the copy never woke", 49.569, 0.0, 50.312, 50.298, "", true),
                ("the host's had gone on long before", 49.569, 49.570, 50.312, 51.2, "", false), ("nobody left", 49.569, 49.570, 50.312, 0.0, "", false),
                ("the copy had gone on to something else", 49.569, 49.570, 50.312, 50.298, "Roam", false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "LaserOrb", new[] { (48.6, "Idle"), (49.601, "Idle") }.Concat(hostNext > 0 ? new[] { (hostNext, "Attack") } : new (double, string)[0]).ToArray());
                Enemy(s.Guest, "LaserOrb", new[] { (48.6, "Idle") }.Concat(guestToo != "" ? new[] { (49.3, guestToo) } : new (double, string)[0]).ToArray());
                s.Host.Add(New(hostWakes, "wake", "900"));
                if (guestWakes > 0) s.Guest.Add(New(guestWakes, "wake", "900"));
                if (dark > 0)
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        side.RemoveAll(e => e.Kind == "ene" && e.T > Session.T0 + (long)(dark * 1000) + 20);
                        side.AddRange(new[] { New(dark + (side == s.Host ? 0.02 : 0), "veil", "-", "1"), New(dark + 0.3, "scene", "-", "LightningBossLevel"), New(dark + 0.6, "veil", "-", "0") });
                    }
                Check(what, clean, s, clean ? "StandsAnew" : "-", "est");
            }
        }

        // attack-meets-4 2026-12-30_20-48-45, 196.4 s: it stood a third time soon after, and the copy's of then was taken for the partner of the one at the waking.
        [Test]
        private static void AnOrbThatStoodAnewAsItWokeAndOnceMore()
        {
            foreach (var (what, hostWakes, guestStands, guestNext, clean) in new[]
            {
                ("as recorded", 49.569, new[] { 50.092 }, "Attack", true), ("the host's was awake for long", 49.2, new[] { 50.092 }, "Attack", true),
                ("the copy's was that at the waking, and none came after", 49.569, new[] { 49.65 }, "Attack", true), ("the copy stood no more", 49.569, new double[0], "Attack", true),
                ("the copy went on to something else", 49.569, new[] { 50.092 }, "Hurt", false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "LaserOrb", (48.538, "Idle"), (49.6, "Idle"), (50.031, "Idle"), (50.587, "Attack"));
                Enemy(s.Guest, "LaserOrb", new[] { (48.555, "Idle") }.Concat(guestStands.Select(t => (t, "Idle"))).Append((50.755, guestNext)).ToArray());
                s.Host.Add(New(hostWakes, "wake", "900"));
                s.Guest.Add(New(49.62, "wake", "900"));
                Check(what, clean, s, clean ? "StandsAnew" : "-", "est");
            }
        }

        // The same run, 171.7 s: the test began to hold the guest's states between two of the host's. Of an orb that is no step any more (AnOrbThatStoodAnewAsOftenAsItLiked), so here it is another enemy.
        [Test]
        private static void TwoLikeStatesThatTheTestToreApart()
        {
            foreach (var (what, hostSecond, from, held, heldState, guestSecond, clean) in new[]
            {
                ("as recorded", 50.033, 50.088, 50.104, "Idle", 50.303, true), ("nothing was held", 50.033, 50.088, 0.0, "Idle", 50.303, false),
                ("another state was held", 50.033, 50.088, 50.104, "Attack", 50.303, false), ("held for longer than said", 50.033, 50.088, 50.104, "Idle", 50.37, false),
                ("the host's stood once", 0.0, 50.088, 50.104, "Idle", 50.303, false), ("the test holds nothing yet", 50.033, 50.2, 50.104, "Idle", 50.303, false),
            })
            {
                var s = new Session();
                var host = new List<(double, string)> { (49, "Attack"), (50, "Idle") };
                if (hostSecond > 0) host.Add((hostSecond, "Idle"));
                Enemy(s.Host, "Knight", host.Append((50.945, "Attack")).ToArray());
                Enemy(s.Guest, "Knight", (49.03, "Attack"), (50.072, "Idle"), (guestSecond, "Idle"), (51.215, "Attack"));
                s.Host.Add(Picture(50.001, "Idle", "0.00", "0.49", 985, 2000));
                s.Host.Add(Picture(50.947, "Idle", "0.00", "0.46", 945, 2000));
                s.Guest.Add(Picture(50.089, "Idle", "0.00", "0.51", 1042, 2000));
                s.Guest.Add(Picture(guestSecond + 0.017, "Idle", "0.00", "0.11", (int)Math.Round((guestSecond - 50.072) * 1000), 2000));
                s.Guest.Add(Picture(51.231, "Idle", "0.00", "0.45", (int)Math.Round((51.214 - guestSecond) * 1000), 2000));
                s.Guest.Add(New(from, "apart", "late", "200", "1"));
                s.Guest.Add(New(51.8, "apart", "late", "200", "0"));
                if (held > 0) s.Guest.Add(New(held, "held", "900", heldState));
                Check(what, clean, s, "TornByTheTest", "est", "pic");
            }
        }

        // The same run, 524.9 s: the dove flew towards where the wizards were put, and went only when its flight was over.
        [Test]
        private static void ADoveThatFliesToWhereAWizardIsPutIsGoneLater()
        {
            foreach (var (what, hostX, guestX, clean) in new[] { ("as recorded", 17.6, 18.8, true), ("near on the host", 12.0, 18.8, false), ("near on the guest too", 12.0, 12.0, false) })
            {
                var s = new Session(0);
                foreach (var (side, x, gone) in new[] { (s.Host, hostX, 51.9), (s.Guest, guestX, 50.03) })
                {
                    side.Add(New(48, "esp", "900", "Dove", Session.N(x), "0.00"));
                    side.Add(New(48.5, "est", "900", "Fly"));
                    for (double t = 48; t < gone; t += 0.1) side.Add(New(t, "ene", "900", Session.N(t <= 50 ? x : x - 9 * (t - 50)), "0.00", "11", "Fly", "3", "Fly"));
                    side.Add(New(gone, "edie", "900"));
                }
                s.Host.Add(New(50, "apart", "wizard", "7", "1", "30.00", "0.00", "0.00", "0.00"));
                Check(what, clean, s, "FlewOffFromAWizardPutElsewhere", "ene", "edie");
            }
        }

        // helpers 2026-12-28_19-36-48, 29.0 s
        [Test]
        private static void AHelperThatWasStruckDownAsItWoundUp()
        {
            foreach (var (what, hitAt, flashX, hostSince, guestSince, guestHit, clean) in new[]
            {
                ("as recorded", 50.015, "-1.50", false, false, true, true), ("it was struck later", 50.2, "-1.50", false, false, true, false),
                ("another one was", 50.015, "-5.50", false, false, true, false), ("it lived on", 50.015, "-1.50", true, false, true, false),
                ("the guest's lived on", 50.015, "-1.50", false, true, true, false), ("the guest's was not hit", 50.015, "-1.50", false, false, false, false),
            })
            {
                var s = new Session();
                foreach (var (side, since) in new[] { (s.Host, hostSince), (s.Guest, guestSince) })
                {
                    side.Add(New(49.9, "pic", "h901", "Attack", "0.00", "1.78", "861", "873", "0.00", "483"));
                    if (since) side.Add(New(51, "pic", "h901", "Idle", "0.00", "0.18", "364", "381", "0.00", "2017"));
                    if (side == s.Host || guestHit) side.Add(New(hitAt + 0.002, "dmg", "e901", "25", "0", "0"));
                }
                s.Host.Add(New(50, "atk", "77701", "w0", "UseChaosMinion", "-1.00", "39.00"));
                s.Host.Add(New(hitAt, "hit", "e901", "25", "0", "e902"));
                s.Host.Add(New(hitAt, "cos", "77702", "Flash.e901", flashX, "38.00", "1.00", "90", "4-4-4-4", "Actor"));
                Check(what, clean, s, "OfAHelperThatFellAtOnce", "atk");
            }
        }

        // helpers 2026-12-29_04-53-58 and 2026-12-29_11-56-16, 135.0 s
        [Test]
        private static void TheLastStepOfASeeker()
        {
            // The other screen's lived for 0.35 s in the first four, for 0.5 s in the rest.
            foreach (var (what, hostHas, lives, sound, x, turns, otherTurns, end, clean) in new[]
            {
                ("the guest's lived longer", false, 0.35, 0.38, "-1.00", false, false, 0.43, true), ("the host's did", true, 0.35, 0.38, "-1.00", false, false, 0.43, true),
                ("the other was still there", false, 0.35, 0.30, "-1.00", false, false, 0.35, false), ("somewhere else", false, 0.35, 0.38, "-3.00", false, false, 0.43, false),
                ("the guest's was put where the host's went off", false, 0.35, 0.38, "-1.90", false, false, 0.43, true), ("nobody puts the host's", true, 0.35, 0.38, "-1.90", false, false, 0.43, false),
                ("it turned once more", true, 0.5, 0.38, "-1.00", true, false, 0.4, true), ("the other did so too", true, 0.5, 0.38, "-1.00", true, true, 0.4, false),
                ("it did not turn", true, 0.5, 0.38, "-1.00", false, false, 0.4, false), ("it went on for long", true, 0.5, 0.38, "-1.00", true, false, 0.6, false), ("the roll before was over", true, 0.5, 0.38, "-1.00", true, false, 0.4, false),
            })
            {
                var s = new Session();
                foreach (bool host in new[] { true, false })
                {
                    var side = host ? s.Host : s.Guest;
                    bool has = host == hostHas;
                    double ends = 50 + (has ? end : lives);
                    side.Add(New(50, "min", "901", "WindSeekerPlayer0", "-1.00", "2.00"));
                    if (has ? turns : otherTurns)
                    {
                        side.Add(New(what.StartsWith("the roll") ? 50.32 : 50.35, "pic", "h901", "RollRight", "0.00", "0.33", "83", "101", "0.00", "250"));
                        side.Add(New(50.385, "pic", "h901", "RollUp", "0.00", "0.27", "17", "33", "0.00", "62"));
                    }
                    if (has) side.Add(New(50 + sound, "snd", "900", "WindCircle", x, "2.00", "1", "0", "0", "-1.00", "1.02"));
                    side.Add(New(ends, "went", "mWindSeekerPlayer0.901", "-1.00", "2.00"));
                }
                Check(what, clean, s, "LastStepOfASeeker", "snd");
            }
        }

        // clear-view-versus-who 2027-01-02_03-41-23, 80.5 s: the guest's flame seeker rolled and went off in one picture, 297 ms after it had come; the host's went off after 299
        [Test]
        private static void AStepOfASeekerInThePictureOfItsEnd()
        {
            foreach (var (what, hostHas, sound, end, lives, x, clean) in new[]
            {
                ("as recorded", false, 297, 314, 299, "-1.00", true), ("on the host alone", true, 297, 314, 299, "-1.00", true),
                ("the other lived on for two pictures", false, 297, 314, 331, "-1.00", false), ("it went on here after its step", false, 297, 334, 299, "-1.00", false),
                ("somewhere else", false, 297, 314, 299, "-3.00", false),
            })
            {
                var s = new Session();
                foreach (bool host in new[] { true, false })
                {
                    var side = host ? s.Host : s.Guest;
                    bool has = host == hostHas;
                    side.Add(New(50, "min", "10", "FlameSeekerPlayer0", "-1.00", "2.00"));
                    if (has) side.Add(New(50 + sound / 1000.0, "snd", "900", "FlameLight", x, "2.00", "1", "0", "0", "-1.00", "0.98"));
                    side.Add(New(50 + (has ? end : lives) / 1000.0, "went", "mFlameSeekerPlayer0.10", "-1.00", "2.00"));
                }
                Check(what, clean, s, "LastStepOfASeeker", "snd");
            }
        }

        // helpers-1 2026-12-31_21-06-25, 40.5 s: struck 40 ms after its last turn on the host, 41 ms after it on the guest
        [Test]
        private static void ASeekerStruckAsItsStepWasDue()
        {
            foreach (var (what, hostHas, sound, struck, otherStruck, name, id, clean) in new[]
            {
                ("as recorded", true, 32, 40, 41, "WindCircle", "901", true), ("on the guest alone", false, 32, 40, 41, "WindCircle", "901", true),
                ("the other had time for its step", true, 32, 40, 70, "WindCircle", "901", false), ("the other had not come to it yet", true, 32, 40, 12, "WindCircle", "901", false),
                ("no step comes so soon", true, 10, 40, 41, "WindCircle", "901", false), ("nor so late", true, 46, 48, 41, "WindCircle", "901", false),
                ("it went on for long", true, 32, 70, 41, "WindCircle", "901", false), ("another kind", true, 32, 40, 41, "FlameLight", "901", false),
                ("another seeker died there", true, 32, 40, 41, "WindCircle", "902", false),
            })
            {
                var s = new Session();
                foreach (bool host in new[] { true, false })
                {
                    var side = host ? s.Host : s.Guest;
                    bool has = host == hostHas;
                    // The one without the step lived for longer, as there.
                    double came = has ? 50.05 : 50, turned = 50.4, dead = turned + (has ? struck : otherStruck) / 1000.0;
                    side.Add(New(came, "min", "3", "WindSeekerPlayer0", "-1.00", "2.00"));
                    side.Add(New(turned, "pic", "h901", "RollRight", "0.00", "0.24", "60", "89", "0.00", "250"));
                    if (has) side.Add(New(turned + sound / 1000.0, "snd", "900", name, "-1.00", "2.00", "1", "0", "0", "-1.00", "0.99"));
                    side.Add(New(dead, "hst", "h" + (has ? "901" : id), "Dead"));
                    side.Add(New(dead + 0.002, "went", "mWindSeekerPlayer0.3", "-1.00", "2.00"));
                }
                Check(what, clean, s, "LastStepOfASeeker", "snd");
            }
        }

        // moments-3 2026-12-29_12-19-53, 142.1 s: two blows of a signature, one froze the knight and the next struck it out of the ice.
        [Test]
        private static void AnEnemyStruckOutOfTheIceInTheNextFrame()
        {
            foreach (var (what, stepMs, breaks, breaksThereAt, hurtThere, twice, clean) in new[]
            {
                ("as recorded", 11, true, 0.0, true, false, true), ("it took longer than two sendings", 40, true, 0.0, true, false, false),
                ("no ice broke", 11, false, 0.0, true, false, false), ("the ice broke elsewhere on the guest", 11, true, 9.0, true, false, false),
                ("the guest shows no blow", 11, true, 0.0, false, false, false), ("in the ice twice on the way", 11, true, 0.0, true, true, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(37, "est", "3", "Chase"));
                var steps = new List<string> { "Hurt", "Frozen", "Idle", "Chase" };
                if (twice) steps.InsertRange(3, new[] { "Frozen", "Idle" });
                for (int i = 0; i < steps.Count; i++) s.Host.Add(New(38 + i * stepMs / 1000.0, "est", "3", steps[i]));
                s.Host.Add(New(38 + steps.Count * stepMs / 1000.0, "est", "3", "Hurt"));
                if (hurtThere) s.Guest.Add(New(38 + steps.Count * stepMs / 1000.0 + 0.005, "est", "3", "Hurt"));
                var at = s.Host.Last(e => e.Kind == "ene" && e.Key == "3" && e.T <= Session.T0 + 38000);
                if (breaks) s.Host.Add(New(38.02, "snd", "77701", "IceBreak", at.F[0], at.F[1], "1", "0"));
                if (breaks) s.Guest.Add(New(38.03, "snd", "77701", "IceBreak", Session.N(at.Num(0) + breaksThereAt), at.F[1], "1", "0"));
                Check(what, clean, s, "StruckOutOfTheIce", "est");
            }
        }

        // A number that came after a standstill of 1.5 s was told as two mistakes (moments-3 2026-12-29_12-29-25, 299.8 s). So would be all that has a limit of 1 s and does not pass.
        [Test]
        private static void WhatDoesNotPassComesAfterAStandstill()
        {
            foreach (var (kind, key, f, rule) in new[]
            {
                ("dead", "e900", new string[0], "DiedInAStandstill"), ("edie", "900", new string[0], "DiedInAStandstill"),
                ("item", "1", new[] { "+Zed" }, "CameAfterAStandstill"), ("chg", "1", new[] { "Dash", "0" }, "CameAfterAStandstill"),
            })
                foreach (var (what, beforeMs, frame, afterMs, clean) in new[]
                {
                    ("in it", -200, 1508, 10, true), ("shown 21 ms before the row of that frame", -200, 1508, -21, true), ("on the way as it began", 29, 1508, 10, true), ("long before it", 150, 1508, 10, false),
                    ("no long frame", -200, 0, 10, false), ("too late after it", -200, 1508, 1100, false), ("never", -200, 1508, -9999, false),
                })
                {
                    if (kind == "chg" && what is ("long before it" or "too late after it")) continue; // CameAfterALongFrame allows those, for charges alone
                    var s = new Session();
                    s.Host.Add(New(53.08 - 1.508 - beforeMs / 1000.0, kind, key, f));
                    if (afterMs > -9999) s.Guest.Add(New(53.08 + afterMs / 1000.0, kind, key, f));
                    if (frame > 0) s.Guest.Add(New(53.08, "feel", "-", "hitchMs", frame.ToString()));
                    Check($"{kind}, {what}", clean, s, rule, kind);
                }
        }

        // moments-random 2026-12-29_16-41-53, 235.4 s: the host's wizard was held between a knight and a wall, and its copy slipped through until it was put back.
        [Test]
        private static void ACopyThatSlippedPastWhatHoldsTheHosts()
        {
            foreach (var (what, off, back, knight, hostWalks, clean) in new[]
            {
                ("as recorded", 1.6, 0.1, 0.5, false, true), ("further than until it is put back", 2.0, 0.1, 0.5, false, false), ("it stays away", 1.6, 0.5, 0.5, false, false),
                ("nobody beside the host's", 1.6, 0.1, 3.0, false, false), ("the host's walks on", 1.6, 0.1, 0.5, true, false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "wiz" && e.Key == "0" && e.T > Session.T0 + 48500 && e.T < Session.T0 + 52500);
                    for (int i = 0; i < 40; i++)
                    {
                        double t = 48.6 + i * 0.1, x = side == s.Guest && t > 49.95 && t < 49.95 + back ? 5 + off : side == s.Host && hostWalks ? 5 - i % 2 * 0.2 : 5;
                        side.Add(New(t, "wiz", "0", Session.N(x), "5.00", "100", "Run", "1"));
                    }
                    side.Add(New(48, "esp", "900", "Knight", Session.N(5 - knight), "5.00"));
                    for (double t = 48.1; t < 52; t += 0.1) side.Add(New(t, "ene", "900", Session.N(5 - knight), "5.00", "31", "Chase"));
                }
                Check(what, clean, s, "SlippedPastWhatHoldsTheHosts", "wiz");
            }
        }

        // moments-random 2026-12-29_16-50-47, 329.8 s: a familiar flies for 0.15 s, and the host's game stood still for 127 ms of that.
        [Test]
        private static void TheBlowOfAFamiliarThatTheHostsFlewPast()
        {
            foreach (var (what, frame, struck, flew, familiar, over, clean) in new[]
            {
                ("as recorded", 127, false, true, "WaterChargeFamiliar", 50.03, true), ("no long frame", 0, false, true, "WaterChargeFamiliar", 50.03, false),
                ("a short one", 60, false, true, "WaterChargeFamiliar", 50.03, false), ("the host's struck too, elsewhere in time", 127, true, true, "WaterChargeFamiliar", 50.03, false),
                ("the host's did not fly", 127, false, false, "WaterChargeFamiliar", 50.03, false), ("another helper", 127, false, true, "UseChaosMinion", 50.03, false),
                ("the frame was long before its flight ended", 127, false, true, "WaterChargeFamiliar", 50.3, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(49.5, "atk", side == s.Host ? "1059" : "1054", "w1", familiar, "0.00", "40.50"));
                    side.Add(New(49, "hst", "h50", "Follow"));
                    if (side == s.Guest || flew) side.Add(New(49.52, "hst", "h50", "Attack"));
                    if (side == s.Guest || flew) side.Add(New(side == s.Guest ? 50.1 : over, "hst", "h50", "Follow"));
                }
                if (frame > 0) s.Host.Add(New(50, "feel", "-", "hitchMs", frame.ToString()));
                if (struck) s.Host.Add(New(50.6, "hit", "e900", "12", "0", "w1"));
                s.Guest.Add(New(50.05, "hit", "e900", "12", "0", "w1"));
                s.Guest.Add(New(50.05, "cos", "77701", "WaterHitEffect", "3.46", "41.00", "3.00", "90", "4-4-4-3", "Effect"));
                Check(what, clean, s, "BlowOfAFamiliarThatTheHostsFlewPast", "cos");
            }
        }

        // moments-3 2026-12-29_12-19-53, 265.8 s: the guest's game stood still for 258 ms as it threw its lance, whose snow came where the lance was by then.
        [Test]
        private static void TheSnowOfALanceThatFlewOnInALongFrame()
        {
            foreach (var (what, frame, onHost, x, y, lance, breaksAt, clean) in new[]
            {
                ("as recorded", 258, false, "0.00", "48.75", true, "48.75", true), ("the host stood still", 258, true, "0.00", "48.75", true, "48.75", true),
                ("no long frame", 0, false, "0.00", "48.75", true, "48.75", false), ("further than that frame explains", 120, false, "0.00", "48.75", true, "48.75", false),
                ("beside its way", 258, false, "3.00", "47.00", true, "48.75", false), ("beyond where it broke", 258, false, "0.00", "48.75", true, "42.00", false),
                ("no lance there", 258, false, "0.00", "48.75", false, "48.75", false),
            })
            {
                var s = new Session();
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray(); // as a recorder of today writes it
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    if (lance) side.Add(New(49, "prj", "77701", "w1", "IceLance", "0.00", "38.15", "4-4-4-4", "Effect"));
                    side.Add(New(50.5, "cos", "77704", "IcicleBreakEffect", "0.00", breaksAt, "1.00", "90", "4-4-4-4", "Actor"));
                }
                var (late, soon) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                soon.Add(New(50, "cos", "77702", "SnowEmitter", "0.00", "39.30", "1.00", "90", "4-4-4-3", "Actor"));
                late.Add(New(50.206, "cos", "77703", "SnowEmitter", x, y, "1.00", "90", "4-4-4-3", "Actor"));
                if (frame > 0) late.Add(New(50.207, "feel", "-", "hitchMs", frame.ToString()));
                Check(what, clean, s, "SnowOfALanceThatFlewOnInALongFrame", "cos");
            }
        }

        // playthrough-fire 2026-12-29_21-30-33, 868.0 s
        [Test]
        private static void AnAttackBegunAnewBeforeTheFirstOneWasHeardOf()
        {
            foreach (var (what, second, ours, clean) in new[]
            {
                ("as recorded", 0.085, new[] { 0.105 }, true), ("the second one is missing", 0.085, new[] { 0.03 }, false), ("neither came", 0.085, new double[0], false),
                ("it stood in between", 0.3, new[] { 0.32 }, false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "OrbChargeFamiliar", (49, "Idle"), (50, "Attack"), (50 + (second > 0.1 ? 0.15 : second), "Idle"), (50 + second, "Attack"), (51.6, "Idle"));
                Enemy(s.Guest, "OrbChargeFamiliar", new[] { (49.0, "Idle") }.Concat(ours.Select(at => (50 + at, "Attack"))).Append((51.68, "Idle")).ToArray());
                Check(what, clean, s, "BegunAnew", "est");
            }
        }

        // playthrough-fire 2026-12-29_21-30-33, 950.8 s
        [Test]
        private static void AShotThatWentOnToOneThatWasGoneThere()
        {
            foreach (var (what, gone, by, x, clean) in new[]
            {
                ("as recorded", 49.985, "w1", "1.20", true), ("it stood there still", 50.1, "w1", "1.20", false), ("no wizard's blow", 49.985, "-", "1.20", false),
                ("gone for long", 49.7, "w1", "1.20", false), ("somewhere else", 49.985, "w1", "6.00", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) Enemy(side, "FlameZoneEnemy", (49, "Attack"));
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                s.Host.Add(New(gone, "edie", "900"));
                s.Guest.Add(New(50.088, "edie", "900"));
                s.Guest.Add(New(50, "hit", "e900", "6", "0", by));
                s.Host.Add(New(49.944, "cos", "901", "HitSparkEmitter", "1.30", "8.00", "4.00", "90", "4-4-4-4", "Effect"));
                s.Guest.Add(New(50.001, "cos", "901", "HitSparkEmitter", x, "3.00", "4.00", "90", "4-4-4-4", "Effect"));
                Check(what, clean, s, "OnOneThatWasGoneThere", "cos");
            }
        }

        // playthrough-fire 2026-12-29_21-30-33, 209.8 s
        [Test]
        private static void AStepToTheSideInOneLongFrameOfTheHost()
        {
            foreach (var (what, frame, stood, state, clean) in new[]
            {
                ("as recorded", 109, 0.235, "Run", true), ("no long frame", 17, 0.235, "Run", false), ("for longer than that", 109, 0.6, "Run", false),
                ("it had not run", 109, 0.235, "UseFireball", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind is "wst" or "pic" && e.Key is "0" or "w0");
                s.Host.Add(New(49, "wst", "0", "Idle", "-"));
                s.Guest.Add(New(49, "wst", "0", "Idle", "-"));
                s.Host.Add(New(49.891, "wst", "0", state, "-"));
                s.Guest.Add(New(49.95, "wst", "0", state, "-"));
                s.Host.Add(New(50, "wst", "0", "Idle", "-"));
                s.Guest.Add(New(50.003, "wst", "0", "Idle", "-"));
                s.Host.Add(New(50.005, "feel", "-", "hitchMs", frame + ".00"));
                s.Host.Add(New(50, "feel", "-", "frameMs", frame + ".00"));
                s.Host.Add(New(51, "pic", "w0", "IdleUp", "0.00", "2.00", "1000", "1000", "0.00", "500"));
                int ms = (int)(stood * 1000);
                s.Guest.Add(New(50.003 + stood, "pic", "w0", "IdleRight", "0.00", "0.70", ms.ToString(), ms.ToString(), "1.00", "500"));
                s.Guest.Add(New(51, "pic", "w0", "IdleUp", "0.70", "2.00", (997 - ms).ToString(), (997 - ms).ToString(), "0.00", "500"));
                Check(what, clean, s, "SteppedAsideInOneLongFrame", "pic");
            }
        }

        // soak-versus-4p 2026-12-29_22-02-09, 1307.1 s: two lances, 70 ms apart. The places are those of the run.
        [Test]
        private static void TwoLancesThatFlewOnInLongFrames()
        {
            foreach (var (what, first, second, clean) in new[] { ("as recorded", 105, 53, true), ("no long frame", 0, 0, false), ("only one of them is explained", 0, 53, false) })
            {
                var s = new Session();
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                foreach (var (side, x1, t1, x2, t2) in new[] { (s.Host, "17.13", 50.0, "20.73", 50.07), (s.Guest, "20.32", 50.113, "23.12", 50.182) })
                {
                    side.Add(New(49.8, "prj", "77701", "w1", "IceLance", "15.55", "-30.93", "4-4-4-4", "Effect"));
                    side.Add(New(t1, "cos", "77702", "SnowEmitter", x1, "-31.00", "1.00", "90", "4-4-4-3", "Actor"));
                    side.Add(New(t2, "cos", "77703", "SnowEmitter", x2, "-31.05", "1.00", "90", "4-4-4-3", "Actor"));
                    foreach (int i in new[] { 0, 1 }) side.Add(New(50.4 + i * 0.07, "cos", (77704 + i).ToString(), "IcicleBreakEffect", "32.72", "-31.36", "1.00", "90", "4-4-4-4", "Actor"));
                }
                if (first > 0) s.Guest.Add(New(50.115, "feel", "-", "hitchMs", first.ToString()));
                if (second > 0) s.Guest.Add(New(50.184, "feel", "-", "hitchMs", second.ToString()));
                Check(what, clean, s, "SnowOfALanceThatFlewOnInALongFrame", "cos");
            }
        }

        // spells-water 2026-12-30_07-50-03, 229.6 s: the burst that comes with the snow, in the midst of the long frame.
        [Test]
        private static void TheFirstBurstOfALanceThatFlewOnInALongFrame()
        {
            foreach (var (what, frame, ends, snow, clean) in new[]
            {
                ("as recorded", 78, 50.054, true, true), ("a burst without snow", 78, 50.054, false, false), ("no long frame", 0, 0, true, false),
                ("the frame came after it", 78, 50.2, true, false), ("the frame was over long before", 78, 49.9, true, false), ("too short for it", 30, 50.020, true, false),
            })
            {
                var s = new Session();
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                foreach (var (side, x) in new[] { (s.Host, "5.95"), (s.Guest, "8.15") })
                {
                    side.Add(New(49.3, "prj", "77701", "w1", "IceLance", "3.00", "38.90", "4-4-4-4", "Effect"));
                    if (snow) side.Add(New(50, "cos", "77702", "SnowEmitter", x, "38.90", "1.00", "90", "4-4-4-3", "Actor"));
                    side.Add(New(50, "cos", "77703", "IcicleBreakEffect", x, "38.90", "1.00", "90", "4-4-4-4", "Actor"));
                    side.Add(New(50.43, "cos", "77704", "IcicleBreakEffect", "11.70", "38.90", "1.00", "90", "4-4-4-4", "Actor"));
                }
                if (frame > 0) s.Guest.Add(New(ends, "feel", "-", "hitchMs", frame.ToString()));
                Check(what, clean, s, "SnowOfALanceThatFlewOnInALongFrame", "cos");
            }
        }
    }
}

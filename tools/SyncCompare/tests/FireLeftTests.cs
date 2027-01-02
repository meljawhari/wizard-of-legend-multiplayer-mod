using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // The last rows of playthrough-fire 2026-12-29_21-30-33 (FireLeft.cs): each as recorded, and beside it those that stay faults.
    internal static class FireLeftTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // Of this kind nothing may be left, and the rule must have been counted, if clean; and the other way round.
        private static void Check(string what, bool clean, Session s, string rule, string kind)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == kind).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: {rule} counted");
        }

        [Test]
        private static void AFriendRunsOnUntilTheNewsThatItStopped()
        {
            foreach (var (what, frame, stops, further, state, clean) in new[]
            {
                ("as recorded", 310, 50.232, 1.7, "Idle", true), ("no long frame", 17, 50.232, 1.7, "Idle", false), ("much further than one runs", 310, 50.232, 60.0, "Idle", false),
                ("it never stopped", 310, 53.0, 1.7, "Idle", false), ("a cast", 310, 50.232, 1.7, "UseFireball", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind is "wiz" or "wst" or "pic" && e.Key is "0" or "w0" && e.T >= Session.T0 + 48000 && e.T <= Session.T0 + 54000);
                Run(s.Host, 50, 0);
                Run(s.Guest, stops, further);
                s.Host.Add(New(50.29, "feel", "-", "hitchMs", frame + ".00"));
                s.Host.Add(New(50.3, "feel", "-", "frameMs", frame + ".00"));
                Check(what, clean, s, "RanOnUntilTheNewsOfTheStop", "wiz");

                // At 8 units a second to the place where it stops, and back within 0.4 s.
                void Run(List<Ev> side, double end, double on)
                {
                    side.Add(New(48, "wst", "0", "Run", "-"));
                    side.Add(New(end, "wst", "0", state, "-"));
                    for (double t = 48.05; t < 54; t += 0.1)
                    {
                        double x = t <= 50 ? 100 - (50 - t) * 8 : 100 + (on == 0 ? 0 : t <= 50.232 ? on * (t - 50) / 0.232 : Math.Max(0, on * (1 - (t - 50.232) / 0.4)));
                        side.Add(New(t, "wiz", "0", Session.N(x), "50.00", "100", t < end ? "Run" : state, "1", t < end ? "RunRight" : "IdleRight"));
                    }
                }
            }
        }

        [Test]
        private static void ASoundOfADriftThatABlowCutSooner()
        {
            foreach (var (what, drifted, blow, soundX, clean) in new[]
            {
                ("as recorded", 0.016, "Hurt", "1.00", true), ("it drifted as long here", 0.067, "Hurt", "1.00", false), ("no blow ended it", 0.016, "Idle", "1.00", false),
                ("a sound elsewhere", 0.016, "Hurt", "9.00", false),
            })
            {
                var s = new Session();
                foreach (var (side, from, sec) in new[] { (s.Host, 50.0, 0.067), (s.Guest, 50.07, drifted) })
                {
                    side.Add(New(48, "esp", "900", "WindZoneEnemy", "1.00", "2.00"));
                    side.Add(New(48.5, "est", "900", "Idle"));
                    side.Add(New(from, "est", "900", "Reposition"));
                    side.Add(New(from + sec, "est", "900", blow));
                    for (double t = 48.1; t < 52; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", "Idle"));
                    side.Add(New(56, "snd", "9001", "WindAmbience", "1.00", "2.00", "1", "0", "0", "-1.00", "1.00"));
                }
                s.Host.Add(New(50.02, "snd", "9000", "WindAmbience", soundX, "2.00", "1", "0", "0", "-1.00", "1.00"));
                Check(what, clean, s, "OfAStateThatABlowCutSooner", "snd");
            }
        }

        // fault-dropout-on-death 2027-01-01_10-47-54, 78.0 s: the lightning boss hums 93 ms after his Idle pose began. The host's was struck 9 ms later, the copy before its hum was due.
        [Test]
        private static void AHumOfAPoseThatABlowCameBefore()
        {
            foreach (var (what, state, stood, blow, hum, soundX, clean) in new[]
            {
                ("as recorded", "Idle", 0.059, "Hurt", 0.093, "1.00", true), ("the copy stood until it was due", "Idle", 0.098, "Hurt", 0.093, "1.00", false), ("exactly as long", "Idle", 0.093, "Hurt", 0.093, "1.00", false),
                ("no blow ended it", "Idle", 0.059, "Ready", 0.093, "1.00", false), ("a sound elsewhere", "Idle", 0.059, "Hurt", 0.093, "9.00", false),
                ("it rang for longer on the host", "Idle", 0.059, "Hurt", 0.065, "1.00", false), ("an attack", "LightningBossShockBlender", 0.059, "Hurt", 0.093, "1.00", false),
            })
            {
                var s = new Session();
                foreach (var (side, from, sec) in new[] { (s.Host, 50.0, 0.102), (s.Guest, 50.01, stood) })
                {
                    side.Add(New(48, "esp", "900", "LightningBoss", "1.00", "2.00"));
                    side.Add(New(48.5, "est", "900", "LightningBossShockNet"));
                    side.Add(New(from, "est", "900", state));
                    side.Add(New(from + sec, "est", "900", blow));
                    for (double t = 48.1; t < 52; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", "Idle"));
                    foreach (double t in new[] { 0.01, 0.02, 0.03, 0.04, 0.05 }) side.Add(New(from + t, "ene", "900", "1.00", "2.00", "31", "Idle"));
                    side.Add(New(56, "snd", "9001", "LightningPinball", "1.00", "2.00", "1", "0", "0", "-1.00", "1.00"));
                }
                s.Host.Add(New(50 + hum, "snd", "9000", "LightningPinball", soundX, "2.00", "1", "0", "0", "-1.00", "1.00"));
                Check(what, clean, s, "OfAStateThatABlowCutSooner", "snd");
            }
        }

        // moments-random-fight 2026-12-31_02-17-51, 24.0 s: the own beam broke an icicle, and 145 ms later the host's wizard ran into it.
        [Test]
        private static void AnIcicleThatTheOwnBeamBrokeFirst()
        {
            foreach (var (what, laterMs, caster, beamOnHost, clean) in new[]
            {
                ("as recorded", 145, "w1", true, true), ("much later", 400, "w1", true, false), ("the host's was first", -145, "w1", true, false), ("a friend's beam", 145, "w0", true, false),
                ("no beam on the host", 145, "w1", false, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T >= Session.T0 + 48000 && e.T <= Session.T0 + 52000);
                    for (double t = 48.05; t < 52; t += 0.1) side.Add(New(t, "wiz", "1", "9.04", "39.97", "100", "UseAquaBeam", "3", "PBAoERight"));
                    foreach (string other in new[] { "ImpactWater", "ImpactPhysicalLight" }) side.Add(New(58, "snd", "9009", other, "0.00", "0.00", "1", "0", "0", "-1.00", "1.00"));
                    if (side == s.Guest || beamOnHost) side.Add(New(49.76, "atk", "9000", caster, "UseAquaBeam", "7.04", "40.14"));
                }
                double there = 50 + laterMs / 1000.0;
                s.Guest.Add(New(50, "snd", "9000", "ImpactWater", "10.00", "39.75", "1", "0", "0", "-1.00", "1.00"));
                s.Guest.Add(New(50.001, "cos", "9000", "IcicleBreakEffect", "10.00", "39.40", "1.00", "90", "4-4-4-4", "Actor"));
                s.Host.Add(New(there, "snd", "9000", "ImpactPhysicalLight", "9.01", "40.10", "1", "0", "0", "-1.00", "1.00"));
                s.Host.Add(New(there + 0.001, "cos", "9000", "IcicleBreakEffect", "10.00", "39.40", "1.00", "90", "4-4-4-4", "Actor"));
                Check(what, clean, s, "BrokenByAFootOnOneScreen", "snd");
            }
        }

        // helpers-2 2027-01-01_04-48-00, 187.9 s: the guest's cast sets a wind minion down in an icicle, which the blow of that cast breaks. On the host the minion's foot touched it in that frame.
        [Test]
        private static void AnIcicleInWhichAMinionWasSetDown()
        {
            foreach (var (what, minionAt, downSec, blowHere, clean) in new[]
            {
                ("as recorded", "-7.75", 0.016, true, true), ("no minion there", "-9.75", 0.016, true, false), ("it was set down long before", "-7.75", 0.5, true, false),
                ("no blow on the guest", "-7.75", 0.016, false, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    foreach (string other in new[] { "ImpactAir", "ImpactPhysicalLight" }) side.Add(New(58, "snd", "9009", other, "0.00", "0.00", "1", "0", "0", "-1.00", "1.00"));
                    double at = side == s.Host ? 50 : 49.945;
                    side.Add(New(at - downSec, "atk", "9000", "w1", "UseWindMinion", "-7.75", "30.26"));
                    side.Add(New(at - downSec, "min", "900", "WindMinionPlayer1", minionAt, "30.26"));
                    if (side == s.Host || blowHere) side.Add(New(at, "snd", "9000", "ImpactAir", "-7.00", "29.75", "1", "0", "0", "-1.00", "1.00"));
                    side.Add(New(at + 0.001, "cos", "9000", "IcicleBreakEffect", "-7.00", "29.40", "1.00", "90", "4-4-4-4", "Actor"));
                }
                s.Host.Add(New(50.001, "snd", "9001", "ImpactPhysicalLight", "-7.75", "30.26", "1", "0", "0", "-1.00", "1.00"));
                Check(what, clean, s, "BrokenByAFootOnOneScreen", "snd");
            }
        }

        // clear-view-4p 2027-01-02_03-52-19, 76.8 s: the own blade met an enemy and an icicle in one frame on the guest; on the host the same wizard's foot broke the icicle as its blade came.
        [Test]
        private static void AnIcicleThatTheBladeMetBesideAnEnemy()
        {
            foreach (var (what, sparkY, footX, bladeOnHost, struck, clean) in new[]
            {
                ("as recorded", "42.55", -10.76, 50.002, true, true), ("no spark at the icicle", "", -10.76, 50.002, true, false), ("the spark was elsewhere", "40.00", -10.76, 50.002, true, false),
                ("nobody ran there", "42.55", -14.0, 50.002, true, false), ("the host's blade came later", "42.55", -10.76, 50.1, true, false), ("nothing was struck", "42.55", -10.76, 50.002, false, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T >= Session.T0 + 48000 && e.T <= Session.T0 + 52000);
                    for (double t = 48.05; t < 52; t += 0.1) side.Add(New(t, "wiz", "1", footX.ToString(System.Globalization.CultureInfo.InvariantCulture), "41.82", "100", "WindSlashBasic", "2", "ForehandDown"));
                    foreach (string other in new[] { "ImpactAir", "ImpactPhysicalLight" }) side.Add(New(58, "snd", "9009", other, "0.00", "0.00", "1", "0", "0", "-1.00", "1.00"));
                    side.Add(New(50.001, "cos", "9000", "IcicleBreakEffect", "-11.00", "42.40", "1.00", "90", "4-4-4-4", "Actor"));
                }
                s.Host.Add(New(50, "snd", "9000", "ImpactPhysicalLight", "-10.76", "41.89", "1", "0", "0", "-1.00", "0.94"));
                s.Host.Add(New(bladeOnHost, "atk", "9000", "w1", "WindSlashBasic", "-10.75", "42.72"));
                s.Guest.Add(New(49.99, "atk", "9000", "w1", "WindSlashBasic", "-11.02", "42.02"));
                if (struck) foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(50, "snd", "9001", "ImpactAir", "-10.87", "41.59", "1", "0", "0", "-1.00", "1.05"));
                if (sparkY != "") s.Guest.Add(New(50, "hid", "-", "HitSparkEmitter", "-11.03", sparkY));
                Check(what, clean, s, "BrokenByAFootOnOneScreen", "snd");
            }
        }

        [Test]
        private static void ACrateThatAFootBrokeThereAndAShotHere()
        {
            foreach (var (what, breaksHere, breaksThere, footAt, shot, clean) in new[]
            {
                ("as recorded", "173.00", "173.00", "174.08", true, true), ("nothing broke", "", "", "174.08", true, false), ("another crate", "176.00", "173.00", "174.08", true, false),
                ("it broke on the host only", "", "173.00", "174.08", true, false), ("nobody ran there", "173.00", "173.00", "190.00", true, false), ("no shot on the host", "173.00", "173.00", "174.08", false, false),
            })
                foreach (bool footOnHost in new[] { true, false })
                {
                    var s = new Session();
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        side.RemoveAll(e => e.Kind == "wiz" && e.Key == "0" && e.T >= Session.T0 + 48000 && e.T <= Session.T0 + 52000);
                        for (double t = 48.05; t < 52; t += 0.1) side.Add(New(t, "wiz", "0", footAt, "-376.30", "100", "Run", "3", "RunRight"));
                        foreach (string other in new[] { "ImpactAir", "ImpactPhysicalLight" }) side.Add(New(58, "snd", "9009", other, "0.00", "0.00", "1", "0", "0", "-1.00", "1.00"));
                    }
                    var (foot, blow) = footOnHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                    foot.Add(New(50, "snd", "9000", "ImpactPhysicalLight", "174.08", "-376.29", "1", "0", "0", "-1.00", "1.00"));
                    blow.Add(New(49.992, "snd", "9000", "ImpactAir", "173.00", "-376.50", "1", "0", "0", "-1.00", "1.00"));
                    if (breaksThere != "") foot.Add(New(50.001, "cos", "9000", "WoodBreakEffect", breaksThere, "-376.50", "0.92", "-90", "4-4-4-4", "Actor"));
                    if (breaksHere != "") blow.Add(New(49.993, "cos", "9000", "WoodBreakEffect", breaksHere, "-376.50", "0.92", "-90", "4-4-4-4", "Actor"));
                    blow.Add(New(49.73, "atk", "9000", "w1", "AirSpinBasic", "174.57", "-374.70"));
                    if (shot) foot.Add(New(49.75, "atk", "9000", "w1", "AirSpinBasic", "174.55", "-374.67"));
                    Check(what + (footOnHost ? "" : ", the foot here"), clean, s, "BrokenByAFootOnOneScreen", "snd");
                }
        }

        // spells-water 2026-12-30_07-50-03, 66.0 s: frozen for 17 ms, and once more within the two seconds.
        [Test]
        private static void IceThatBrokeInTheNextFrameBesideMoreIce()
        {
            foreach (var (what, lasted, againOnHost, againHere, x, clean) in new[]
            {
                ("as recorded", 0.017, 51.0, 51.02, "1.00", true), ("no more ice", 0.017, 0, 0, "1.00", true), ("it lasted", 0.2, 51.0, 51.02, "1.00", false),
                ("the copy froze later", 0.017, 0, 50.3, "1.00", false), ("somewhere else", 0.017, 51.0, 51.02, "9.00", false),
            })
            {
                var s = new Session();
                foreach (var (side, again) in new[] { (s.Host, againOnHost), (s.Guest, againHere) })
                {
                    side.Add(New(48, "esp", "900", "Knight", "1.00", "2.00"));
                    side.Add(New(48.5, "est", "900", "Idle"));
                    side.Add(New(49.9, "ene", "900", "1.00", "2.00", "31", "Idle"));
                    if (again > 0) side.Add(New(again, "est", "900", "Frozen"));
                    side.Add(New(52, "est", "900", "Hurt"));
                    side.Add(New(56, "snd", "9001", "IceSolidify", "1.00", "2.00", "1", "0", "0", "-1.00", "1.00"));
                }
                s.Host.Add(New(50, "est", "900", "Frozen"));
                s.Host.Add(New(50.001, "snd", "9000", "IceSolidify", x, "2.00", "1", "0", "0", "-1.00", "1.00"));
                s.Host.Add(New(50 + lasted, "est", "900", "Hurt"));
                Check(what, clean, s, "OfAStateTooShort", "snd");
            }
        }

        // playthrough-earth 2026-12-29_05-41-22, 260.07 s: an orb was struck 16 ms after it began to wind up. Guests are told of that by now, so if they do not hear it, it is a fault.
        [Test]
        private static void AShortAttackThatGuestsAreToldOfIsNotLetOff()
        {
            foreach (var (what, prefab, state, sound, heard, counted) in new[]
            {
                ("as recorded", "OrbChargeFamiliar", "Attack", "LaserOrbWindup", false, false), ("and heard", "OrbChargeFamiliar", "Attack", "LaserOrbWindup", true, false),
                ("a lancer's swing", "Lancer", "Attack", "LancerAttackWindup", false, false), ("a rogue's", "Rogue", "Attack", "RogueAttack", false, false),
                ("what nobody is told of", "Knight", "Frozen", "IceSolidify", false, true),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(48, "esp", "900", prefab, "1.00", "2.00"));
                    side.Add(New(48.5, "est", "900", "Idle"));
                    side.Add(New(49.9, "ene", "900", "1.00", "2.00", "31", "Idle"));
                    side.Add(New(56, "snd", "9001", sound, "1.00", "2.00", "1", "0", "0", "-1.00", "1.00"));
                    side.Add(New(50.017, "est", "900", "Hurt"));
                }
                s.Host.Add(New(50, "est", "900", state));
                s.Host.Add(New(50, "snd", "9000", sound, "1.00", "2.00", "1", "0", "0", "-1.00", "1.00"));
                if (heard)
                {
                    s.Guest.Add(New(50.04, "snd", "9000", sound, "1.00", "2.00", "1", "0", "0", "-1.00", "1.00"));
                }
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "snd").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == (heard || counted), $"{what}: {string.Join(" | ", found)}");
                T.Check(c.Excused.Any(e => e.Rule == "OfAStateTooShort") == counted, $"{what}: OfAStateTooShort counted");
            }
        }

        [Test]
        private static void AStrokeThatStandsTurnedForAFrameAfterTheBlow()
        {
            foreach (var (what, prefab, blow, turned, after, clean) in new[]
            {
                ("as recorded", "Ghoul", true, true, 0.017, true), ("no blow", "Ghoul", false, true, 0.017, false), ("it had looked there before", "Ghoul", true, false, 0.017, false),
                ("long after the blow", "Ghoul", true, true, 0.09, false),
            })
            {
                var s = new Session();
                foreach (var (side, hit, ends, mirrored) in new[] { (s.Host, 50.067, 50.070, "0.00"), (s.Guest, 50.080, 50.080 + after, "1.00") })
                {
                    side.Add(New(48, "esp", "900", prefab, "1.00", "2.00"));
                    side.Add(New(48.5, "est", "900", "Idle"));
                    side.Add(New(ends - (side == s.Host ? 0.068 : after + 0.016), "est", "900", "Attack"));
                    if (blow) side.Add(New(hit, "est", "900", "Hurt"));
                    for (double t = 49; t < 52; t += 0.05)
                        side.Add(New(t, "ene", "900", "1.00", "2.00", "31", "Idle", t >= hit || !turned && side == s.Guest ? "3" : "1", "AttackRight"));
                    string ms = side == s.Host ? "68" : ((int)Math.Round((after + 0.016) * 1000)).ToString();
                    side.Add(New(ends, "pic", "e900", "AttackRight", "0.00", "0.07", ms, ms, mirrored, "750"));
                }
                Check(what, clean, s, "TurnedByTheBlowThatEndedIt", "pic");
            }
        }

        // spells-water 2026-12-30_07-14-40, 157.7 s: the host's sample of the blow was taken before the turn.
        [Test]
        private static void TheSampleAtTheBlowCanBeFromBeforeTheTurn()
        {
            foreach (var (what, hostTurns, nextMs, clean) in new[]
            {
                ("as recorded", true, 16, true), ("it was not turned on the host", false, 16, false), ("it turned long after", true, 260, false),
            })
            {
                var s = new Session();
                foreach (var (side, hit, ends, ms, mirrored) in new[] { (s.Host, 50.050, 50.051, "49", "0.00"), (s.Guest, 50.095, 50.111, "32", "1.00") })
                {
                    bool host = side == s.Host;
                    side.Add(New(48, "esp", "900", "Knight", "1.00", "2.00"));
                    side.Add(New(hit - 0.050, "est", "900", "Attack"));
                    side.Add(New(hit - 0.050, "ene", "900", "1.00", "2.00", "31", "Surround", "1", "RunRight"));
                    side.Add(New(hit, "ene", "900", "1.00", "2.00", "31", "Attack", host ? "1" : "3", "AttackRight"));
                    side.Add(New(hit, "est", "900", "Hurt"));
                    side.Add(New(hit + (host ? nextMs : 100) / 1000.0, "ene", "900", "1.00", "2.00", "27", "Hurt", host && !hostTurns ? "1" : "3", "Hurt"));
                    side.Add(New(ends, "pic", "e900", "AttackRight", "0.00", "0.04", ms, ms, mirrored, "750"));
                }
                Check(what, clean, s, "TurnedByTheBlowThatEndedIt", "pic");
            }
        }

        // 791.3 s: the test put all three beside the archer, a unit away. The host's had aimed at one where he stood before, the copies at another one, who was the nearest then.
        [Test]
        private static void AnAimAsSeveralArePutBesideTheArcher()
        {
            foreach (var (what, putAt, way, clean) in new[] { ("as recorded", 50.052, "23", true), ("long after it aimed", 50.4, "23", false), ("to where nobody is", 50.052, "-80", false) })
            {
                var s = new Session();
                foreach (var (side, at, to) in new[] { (s.Host, 50, "-165"), (s.Guest, 50.09, way) })
                {
                    side.Add(New(45, "esp", "900", "Archer", "344.99", "-334.95"));
                    side.Add(New(at, "warn", "8000", "e900", "AimLine", "344.99", "-334.95"));
                    side.Add(New(at + 0.036, "turn", "w8000", to, "-"));
                }
                s.Host.Add(New(putAt, "apart", "wizard", "0", "1", "339.54", "-336.05", "344.99", "-333.95"));
                s.Host.Add(New(putAt, "apart", "wizard", "1", "1", "340.19", "-337.77", "344.29", "-334.25"));
                s.Host.Add(New(putAt, "apart", "wizard", "2", "1", "327.37", "-334.22", "345.69", "-334.25"));
                Check(what, clean, s, "AimsAsATargetIsPutElsewhere", "warn");
            }
        }

        // spells-chaos 2027-01-01_10-36-43, 72.3 s: the sweep put the enemy back between the strike of the guest's knight and the host's.
        [Test]
        private static void AKnightStrikesAsItsTargetIsPutElsewhere()
        {
            foreach (var (what, putAt, id, left, target, guestTurn, clean) in new[]
            {
                ("as recorded", 50.010, "900", "1", "e900", "0", true),
                ("nobody was put elsewhere", 0.0, "900", "1", "e900", "0", false),
                ("another enemy was", 50.010, "901", "1", "e900", "0", false),
                ("long before", 49.9, "900", "1", "e900", "0", false),
                ("after both strikes", 50.030, "900", "1", "e900", "0", false),
                ("the guest's was another strike", 50.010, "900", "2", "e900", "0", false),
                ("the guest's went for another one", 50.010, "900", "1", "e901", "0", false),
                ("the guest's struck to where nobody stood", 50.010, "900", "1", "e900", "-180", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    double at = host ? 50.025 : 50;
                    string x = host ? "5.60" : "5.51", y = host ? "39.48" : "39.69";
                    side.Add(New(45, "esp", "900", "Knight", "3.14", "38.97"));
                    for (double t = 49; t < 52; t += 0.05)
                    {
                        bool put = t > (host ? 50.005 : 50.08);
                        side.Add(New(t, "ene", "900", put ? "6.25" : "3.14", put ? "38.00" : "38.97", "93", "Chase", "1", "RunRight"));
                    }
                    if (host) side.Add(New(50.010, "ene", "900", "6.25", "38.00", "190", "Chase", "1", "RunRight"));
                    side.Add(New(at, "atk", "7000", "w1", "UsePhantomKnights", x, y));
                    side.Add(New(at, "knt", "w1.3514.4", "hits", x, y, host ? "1" : left, host ? "e900" : target));
                    side.Add(New(at + 0.034, "turn", "a7000", host ? "90" : guestTurn, "1.00"));
                }
                if (putAt > 0) s.Host.Add(New(putAt, "apart", "put", id, "1"));
                Check(what, clean, s, "KnightStruckAsItsTargetWasPutElsewhere", "atk");
            }
        }
    }
}

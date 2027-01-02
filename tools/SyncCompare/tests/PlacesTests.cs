// Places.cs: whether what both screens showed or played in one moment was at one place.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class PlacesTests
    {
        private static readonly Dictionary<string, Rule> Default = Rules.Load();

        private static Ev New(double sec, string kind, string key, params string[] f) => new Ev { T = Session.T0 + (long)(sec * 1000), Kind = kind, Key = key, F = f };

        private static Comparer Compare(Session s)
        {
            s.Host.ByTime();
            s.Guest.ByTime();
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Default, null);
        }

        // Every effect of the made-up session as a recorder of today writes it.
        internal static Session Newer()
        {
            var s = new Session(0);
            foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
            return s;
        }

        private static string[] Fields(string kind, string name, string x, string y) => kind switch
        {
            "prj" => new[] { "w0", name, x, y },
            "cos" => new[] { name, x, y, "1.00", "90", "4-4-4-4", "Default" },
            "snd" => new[] { name, x, y, "1", "0", "0" },
            _ => new[] { name, x, y },
        };

        [Test]
        private static void WhatStandsSomewhereElseIsTold()
        {
            foreach (string kind in new[] { "min", "prj", "cos", "snd" })
                foreach (var (x, told) in new[] { ("101.40", false), ("101.60", true), ("140.00", true) })
                {
                    var s = Newer();
                    s.Host.Add(New(50, kind, "900", Fields(kind, "Test", "100.00", "100.00")));
                    s.Guest.Add(New(50.05, kind, "900", Fields(kind, "Test", x, "100.00")));
                    var found = Compare(s).Mismatches.Where(m => m.Kind == kind && m.Text.Contains("units apart")).ToList();
                    T.Check(found.Count == (told ? 1 : 0), $"{kind} at {x}: {found.Count}");
                }
        }

        // parry 2026-12-29_15-18-00, 12.3 s: the test shows the wizard two units aside on the guest's screen while the spark is drawn at it.
        [Test]
        private static void ASparkGoesAsideWithTheWizardThatATestPutThere()
        {
            foreach (var (what, putAt, backAt, toY, y, told) in new[]
            {
                ("as it was", 49.993, 50.004, "102.00", "102.66", false), ("in a long frame", 49.95, 50.06, "102.00", "102.66", false), ("not said", 0.0, 0.0, "102.00", "102.66", true),
                ("back already", 49.98, 49.99, "102.00", "102.66", true), ("not there yet", 50.01, 50.02, "102.00", "102.66", true), ("never back", 49.993, 0.0, "102.00", "102.66", true),
                ("too far even so", 49.993, 50.004, "102.00", "103.60", true), ("the other way", 49.993, 50.004, "98.00", "102.66", true), ("not drawn at the wizard", 49.993, 50.004, "106.00", "102.66", true)
            })
            {
                var s = Newer();
                s.Host.Add(New(50, "cos", "900", Fields("cos", "HitSparkEmitter", "100.20", "100.00")));
                s.Guest.Add(New(50, "cos", "900", Fields("cos", "HitSparkEmitter", "100.07", y)));
                if (putAt > 0) s.Guest.Add(New(putAt, "apart", "wizard", "0", "1", "100.00", "100.00", "100.00", toY));
                if (backAt > 0) s.Guest.Add(New(backAt, "apart", "wizard", "0", "1", "100.00", toY, "100.00", "100.00"));
                var found = Compare(s).Mismatches.Where(m => m.Kind == "cos" && m.Text.Contains("units apart")).ToList();
                T.Check(found.Count == (told ? 1 : 0), $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // refused-sweep-water 2026-12-28_23-21-05, 111.0 s: the glow of a full meter hangs on the wizard, which one screen still drew where it had come from.
        [Test]
        private static void WhatHangsOnABodyIsComparedByItsPlaceOnIt()
        {
            foreach (var (what, body, on, told) in new[]
            {
                ("on the same wizard", "w1", "0.00", false), ("elsewhere on it", "w1", "2.00", true), ("on another", "w0", "0.00", true), ("on none, as recordings from before", "", "", true),
            })
            {
                var s = Newer();
                string[] Glow(string x, string of, string at) => Fields("cos", "OverdriveEffects", x, "38.00").Concat(of == "" ? new string[0] : new[] { of, at, "0.00" }).ToArray();
                s.Host.Add(New(50, "cos", "900", Glow("0.00", "w1", "0.00")));
                s.Guest.Add(New(50.05, "cos", "900", Glow("3.61", body, on)));
                var found = Compare(s).Mismatches.Where(m => m.Kind == "cos" && m.Text.Contains("units apart")).ToList();
                T.Check(found.Count == (told ? 1 : 0), $"{what}: {found.Count}");
            }
        }

        // spells-chaos 2026-12-29_01-00-40, 43.1 s: the last pillar of the guest's own ward met a knight that had just been thrown out of the host's.
        [Test]
        private static void TheLastBlowOfAnOwnWardThatMetOnlyHereIsNoFault()
        {
            foreach (var (what, wizard, met, hostMet, hostEnds, told) in new[]
            {
                ("met on the guest only", "w0", true, false, 51.5, false), ("met nobody", "w0", false, false, 51.5, true), ("met on both", "w0", true, true, 51.5, true),
                ("the host's was over", "w0", true, false, 50.2, true), ("another's ward", "w1", true, false, 51.5, true),
            })
            {
                var s = Newer();
                string own = wizard == "w0" ? "w" + OwnSlot(s) : "w9";
                string[] Pillar() => new[] { own, "UseChaosWard", "100.00", "100.00" };
                s.Host.Add(New(50, "atk", "901", Pillar()));
                s.Host.Add(New(hostEnds, "went", "a901", "100.00", "100.00"));
                s.Guest.Add(New(50, "atk", "901", Pillar()));
                s.Guest.Add(New(50.33, "went", "a901", "100.00", "100.00"));
                s.Guest.Add(New(50.33, "atk", "902", Pillar()));
                s.Guest.Add(New(51.5, "went", "a902", "100.00", "100.00"));
                if (met) s.Guest.Add(New(50.08, "hit", "e990", "6", "0", own));
                if (hostMet) s.Host.Add(New(50.08, "hit", "e990", "6", "0", own));
                var found = Compare(s).Mismatches.Where(m => m.Kind == "atk" && m.Text.Contains("UseChaosWard")).ToList();
                T.Check(found.Count == (told ? 1 : 0), $"{what}: {found.Count}");
            }
        }

        // soak-versus-4p 2026-12-30_15-26-47, 768.5 s: on two friends' screens the third blow of the pillar was the strong one, for theirs had met a wizard at its edge.
        [Test]
        private static void TheThirdBlowOfAFriendsWardMayBeTheStrongOneHereOnly()
        {
            foreach (var (what, heardAt, x, hostHad, told) in new[]
            {
                ("the host's struck then too", 50.319, "100.00", true, false), ("it was a blow more", 50.2, "100.00", true, true), ("another pillar's blow", 50.319, "101.00", true, true),
                ("the host had none", 50.319, "100.00", false, true),
            })
            {
                var s = Newer();
                string[] Pillar() => new[] { "w9", "UseChaosWard", "100.00", "100.00" };
                if (hostHad) s.Host.Add(New(50, "atk", "901", Pillar()));
                s.Host.Add(New(heardAt, "snd", "903", "ChaosStormEnd", x, "100.00", "1", "0", "0", "-1.00", "1.00"));
                if (hostHad) s.Guest.Add(New(50, "atk", "901", Pillar()));
                s.Guest.Add(New(50.33, "atk", "902", Pillar()));
                var found = Compare(s).Mismatches.Where(m => m.Kind == "atk" && m.Text.Contains("UseChaosWard")).ToList();
                T.Check(found.Count == (told ? 1 : 0), $"{what}: {found.Count}");
            }
        }

        private static string OwnSlot(Session s) => Recording.Parse(s.GuestText(), "guest").Slot;

        // Kept playthroughs of 2026-12-28: of 641 shots of a guest's own wizard 12 ended at a touch or a meeting that the host's screen did not have.
        [Test]
        private static void TheBlastOfTheOwnShotThatTheHostsMissedMayStandAlone()
        {
            foreach (var (what, owner, touched, hostsFlewOn, onItsWay, clean) in new[]
            {
                ("the own shot at an enemy", "w1", "hit", true, "", true), ("at another shot", "w1", "shot", true, "", false), ("a friend's shot", "w2", "hit", true, "", false),
                ("it touched nothing", "w1", "", true, "", false), ("the host's ended first", "w1", "hit", false, "", false),
                ("at another wizard", "w1", "wizard", true, "", true), ("a blast further on its way", "w1", "hit", true, "100.80", true), ("a blast beside its way", "w1", "hit", true, "104.00", false),
            })
            {
                var s = Newer();
                foreach (var (side, x, sec) in new[] { (s.Host, "20.00", hostsFlewOn ? 50.5 : 50.2), (s.Guest, "10.00", 50.3) })
                {
                    side.Add(New(50, "prj", "900", owner, "ShootFireArc", "5.00", "100.00"));
                    side.Add(New(sec, "went", "p900", x, "100.00"));
                    if (onItsWay == "") side.Add(New(sec, "cos", "900", Fields("cos", "Test", x, "100.00")));
                    else side.Add(side == s.Host ? New(50.4, "cos", "900", Fields("cos", "Test", "15.00", onItsWay)) : New(50.4, "cos", "900", Fields("cos", "Test", "2.00", "100.00")));
                }
                if (touched is "hit" or "wizard") s.Guest.Add(New(50.29, "hit", touched == "wizard" ? "w0" : "e7", "12", "0", owner));
                if (touched == "shot")
                {
                    s.Guest.Add(New(50, "prj", "901", "e7", "BossArrow", "11.00", "100.00"));
                    s.Guest.Add(New(50.3, "went", "p901", "10.20", "100.00"));
                }
                bool told = Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("Test") && m.Text.Contains("units apart"));
                T.Check(told != clean, $"{what}: clean should be {clean}");
            }
        }

        // spells-water 2027-01-01_20-35-56, 283.7 s: the third of ten bubbles popped at a knight here after 0.17 s, and the host's, which just missed him, when its five seconds were up. Nothing else of the
        // name came within two seconds of that. The neighbours of the series end elsewhere on both screens alike. Once alone, once beside another end of the name.
        [Test]
        private static void TheEndOfTheOwnShotThatFlewOnForSecondsOnTheHost()
        {
            foreach (string kind in new[] { "cos", "snd" })
                foreach (bool alone in new[] { true, false })
                    foreach (var (what, owner, struck, popped, hostSec, at, way, clean) in new[]
                    {
                        ("as recorded", "w1", "e7", true, 5.003, "136.00", "-12", true), ("at another wizard", "w1", "w0", true, 5.003, "136.00", "-12", true),
                        ("a friend's", "w2", "e7", true, 5.003, "136.00", "-12", false), ("it touched nobody here", "w1", "", true, 5.003, "136.00", "-12", false),
                        ("it went here without that end", "w1", "e7", false, 5.003, "136.00", "-12", false), ("not at the end of the host's", "w1", "e7", true, 5.003, "139.00", "-12", false),
                        ("another way: not the same one", "w1", "e7", true, 5.003, "136.00", "20", false), ("the host's was over sooner", "w1", "e7", true, 0.10, "136.00", "-12", false),
                    })
                    {
                        var s = Newer();
                        Ev End(double t, string x, string y) => New(t, kind, kind == "cos" ? "900" : "-", Fields(kind, "Test", x, y));
                        for (int i = 0; i < 5; i++)
                            foreach (var side in new[] { s.Host, s.Guest })
                            {
                                bool third = i == 2, here = side == s.Guest;
                                double born = 46 + 0.06 * i - (here ? 0.022 : 0), over = born + (!third ? 0.2 + 0.1 * i : here ? 0.168 : hostSec);
                                string key = (333 + i).ToString(), x = third ? here ? "101.50" : "104.10" : "103.00", y = third ? here ? "100.50" : "136.00" : "120.00";
                                side.Add(New(born, "prj", key, owner, "Bubble", "100.00", "100.00", "4-4-4-3", "Effect"));
                                side.Add(New(born + 0.03, "turn", "p" + key, third ? here ? "-12" : way : (i * 7).ToString(), "1.00"));
                                side.Add(New(over, "went", "p" + key, x, y));
                                if (!third) continue;
                                if (!here || popped) side.Add(End(over - 0.001, x, here ? y : at));
                                if (here && struck != "") side.Add(New(over - 0.002, "hit", struck, "10", "0", owner));
                                if (here && !alone) side.Add(End(46.12 + hostSec + 0.05, "70.00", "70.00"));
                            }
                        foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                        var c = Compare(s);
                        var found = c.Mismatches.Where(m => m.Kind == kind && m.Text.Contains("Test") && (m.Text.Contains("units apart") || m.Text.Contains("never showed it") || m.Text.Contains("had none on the guest"))).Select(m => m.Text).ToList();
                        T.Check(found.Count == 0 == clean, $"{kind} {what}{(alone ? "" : ", beside another")}: clean should be {clean}: {string.Join(" | ", found)}");
                        T.Check(c.Excused.Any(e => e.Rule == "EndOfAnOwnShotThatWasOverHere") == clean, $"{kind} {what}{(alone ? "" : ", beside another")}: counted by its own rule, not by {string.Join(", ", c.Excused.Select(e => e.Rule))}");
                    }
        }

        // memory-floors 2027-01-01_08-22-13, 53.5 s: the blast of the own fireball struck a second knight 2.9 units beside the place where the ball burst; the host's copy flew on to the wall.
        [Test]
        private static void TheBlastOfTheOwnBallStrikesMoreThanTheOneItMet()
        {
            foreach (var (what, ball, by, hostStruckToo, away, hostBurst, sparkAtWall, clean) in new[]
            {
                ("as recorded", "w1", "w1", false, 2.9, 50.2, 13.0, true), ("a friend's ball", "w2", "w1", false, 2.9, 50.2, 13, false), ("a friend's blow", "w1", "w2", false, 2.9, 50.2, 13, false),
                ("the host had that blow", "w1", "w1", true, 2.9, 50.2, 13, false), ("farther than a blast goes", "w1", "w1", false, 4.5, 50.2, 13, false),
                ("the host's burst earlier in its flight", "w1", "w1", false, 2.9, 50.05, 13, false), ("the host's spark is not at its burst", "w1", "w1", false, 2.9, 50.2, 14, false),
            })
            {
                var s = Newer();
                string N(double y) => y.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
                foreach (var (side, x, sec) in new[] { (s.Host, "13.00", hostBurst), (s.Guest, "10.00", 50.1) })
                {
                    side.Add(New(50, "prj", "900", ball, "Fireball", "5.00", "100.00"));
                    side.Add(New(sec, "cos", "901", Fields("cos", "FireExplosion", x, "100.00")));
                    side.Add(New(sec + 0.35, "went", "p900", x, "100.00"));
                    side.Add(New(49.9, "ene", "77", "10.00", N(100 + away), "50", "Idle", "1", "Idle"));
                }
                s.Host.Add(New(hostBurst, "cos", "902", Fields("cos", "HitSparkEmitter", N(sparkAtWall), "100.00")));
                s.Guest.Add(New(50.11, "cos", "902", Fields("cos", "HitSparkEmitter", "10.00", N(100 + away))));
                s.Guest.Add(New(50.11, "hit", "e77", "45", "0", by));
                if (hostStruckToo) s.Host.Add(New(50.11, "hit", "e77", "45", "0", by));
                var c = Compare(s);
                T.Check(c.Excused.Any(e => e.Rule == "BlastOfTheOwnBallThatFlewOnThere") == clean, $"{what}: by its own rule");
                bool told = c.Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("HitSparkEmitter"));
                T.Check(told != clean, $"{what}: clean should be {clean}: {string.Join(", ", c.Excused.Select(e => e.Rule).Distinct())}");
            }
        }

        // spells-versus-fire-host 2026-12-29_20-29-30, 78.5 s: the same missile, struck at another place of its bow, met the wall 1.7 units further on.
        [Test]
        private static void AMissileThatHasStruckFliesOnToAnotherPlace()
        {
            foreach (var (what, shot, guestsStart, hostStruck, guestStruck, guestsEnd, clean) in new[]
            {
                ("as recorded", "HomingMissile", "100.00", "w1", "w1", "111.70", true), ("another shot", "Fireball", "100.00", "w1", "w1", "111.70", false), ("another missile of the ring", "HomingMissile", "100.60", "w1", "w1", "111.70", false),
                ("the host's struck nobody", "HomingMissile", "100.00", "", "w1", "111.70", false), ("the guest's struck nobody", "HomingMissile", "100.00", "w1", "", "111.70", false),
                ("they struck two", "HomingMissile", "100.00", "w1", "e7", "111.70", false), ("too far apart", "HomingMissile", "100.00", "w1", "w1", "113.00", false),
            })
            {
                var s = Newer();
                foreach (var (side, start, struck, x) in new[] { (s.Host, "100.00", hostStruck, "110.00"), (s.Guest, guestsStart, guestStruck, guestsEnd) })
                {
                    side.Add(New(48, "prj", "900", "w0", shot, start, "100.00"));
                    if (struck != "") side.Add(side == s.Host ? New(49.7, "hit", struck, "7", "0", "w0") : New(49.72, "dmg", struck, "7", "0", "2"));
                    side.Add(New(50, "went", "p900", x, "100.00"));
                    side.Add(New(50, "cos", "900", Fields("cos", "HitSparkEmitter", x, "100.00")));
                }
                bool told = Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("HitSpark"));
                T.Check(told != clean, $"{what}: clean should be {clean}");
            }
        }

        // moments-random-fight 2026-12-29_18-57-21, 306.9 s: four shards of Frost Wing Dash, let go of within a unit of each other. The last of them met an enemy on the
        // guest's screen alone; the first flew elsewhere on both.
        [Test]
        private static void OfSeveralOwnShotsTheOneThatBeganThere()
        {
            foreach (bool met in new[] { true, false })
            {
                var s = Newer();
                foreach (var (side, sec, x, y) in new[] { (s.Host, 50.45, "105.00", "94.00"), (s.Guest, 50.23, "102.00", "101.00") })
                {
                    side.Add(New(50, "prj", "900", "w1", "FrostWingProjectile", "100.00", "100.00"));
                    side.Add(New(50, "prj", "901", "w1", "FrostWingProjectile", "99.30", "100.00"));
                    side.Add(New(50.20, "went", "p900", "90.00", "100.00"));
                    side.Add(New(sec, "went", "p901", x, y));
                    side.Add(New(sec, "cos", "900", Fields("cos", "Test", x, y)));
                }
                if (met) s.Guest.Add(New(50.23, "hit", "e7", "27", "0", "w1"));
                bool told = Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("Test") && m.Text.Contains("units apart"));
                T.Check(told != met, $"met an enemy: {met}, told: {told}");
            }
        }

        // spells-lightning 2026-12-29_18-37-24, 97.2 s: a dart of the guest's own Shock Volley went on from a knight that the host's passed.
        [Test]
        private static void TheEndOfAnOwnDartThatTurnedWhereTheHostsPassed()
        {
            foreach (var (what, owner, touched, guestsWay, hostsEndY, guestsEndX, guestsEndY, clean) in new[]
            {
                ("as recorded", "w1", true, "0", "100.00", "95.00", "103.00", true), ("a friend's", "w2", true, "0", "100.00", "95.00", "103.00", false),
                ("it touched nobody", "w1", false, "0", "100.00", "95.00", "103.00", false), ("thrown another way", "w1", true, "40", "100.00", "95.00", "103.00", false),
                ("it touched its own wizard", "w1", true, "0", "100.00", "95.00", "103.00", false), ("it touched another wizard", "w1", true, "0", "100.00", "95.00", "103.00", true),
                ("the host's turned", "w1", true, "0", "105.00", "95.00", "103.00", false), ("the guest's flew straight on", "w1", true, "0", "100.00", "116.00", "100.00", false),
                ("another arcana", "w1", true, "0", "100.00", "95.00", "103.00", false),
            })
            {
                var s = Newer();
                foreach (var (side, way, x, y) in new[] { (s.Host, "0", "107.00", hostsEndY), (s.Guest, guestsWay, guestsEndX, guestsEndY) })
                {
                    side.Add(New(50, "prj", "900", owner, what == "another arcana" ? "WaterBounce" : "ShockDart", "100.00", "100.00"));
                    side.Add(New(50.03, "turn", "p900", way, "1.00"));
                    side.Add(New(50.27, "went", "p900", x, y));
                    side.Add(New(50.27, "cos", "900", Fields("cos", "Test", x, y)));
                }
                if (touched) s.Guest.Add(New(50.12, "hit", what.EndsWith("own wizard") ? "w1" : what.EndsWith("another wizard") ? "w0" : "e7", "8", "0", owner));
                bool told = Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("Test") && m.Text.Contains("units apart"));
                T.Check(told != clean, $"{what}: clean should be {clean}");
            }
        }

        // spells-lightning 2026-12-30_17-33-18, 95.3 s: an own dart met a thrown knight 1.84 units before where the host's did, and both sprang back alike.
        [Test]
        private static void TheEndOfAnOwnDartThatStruckTheSameOneEarlier()
        {
            // How far below the dart's line the enemy was, on the host and on the guest: at its edge on both (2026-12-31_16-16-18), not as far on both, and out of the dart's reach.
            foreach (var (hostsLow, guestsLow, reached) in new[] { (0.0, 0.0, true), (0.7, 0.7, true), (0.7, 0.3, false), (1.2, 1.2, false) })
            foreach (var (what, owner, guestsWay, guestStrikes, guestsX, knightWasThere, endX, endY, late, clean, waits, beside) in Waiting(new[]
            {
                ("as recorded", "w1", "4", "e7", 102.38, true, -9.60, -3.13, 0.0, true), ("a friend's", "w2", "4", "e7", 102.38, true, -9.60, -3.13, 0.0, false),
                ("thrown another way", "w1", "24", "e7", 102.38, true, -9.60, -3.13, 0.0, false), ("the guest's struck another one", "w1", "4", "e8", 102.38, true, -9.60, -3.13, 0.0, false),
                ("the guest's struck nobody", "w1", "4", "", 102.38, true, -9.60, -3.13, 0.0, false), ("the host's enemy never was there", "w1", "4", "e7", 102.38, false, -9.60, -3.13, 0.0, false),
                ("it sprang another way", "w1", "4", "e7", 102.38, true, -9.60, 3.13, 0.0, false), ("it flew a unit more", "w1", "4", "e7", 102.38, true, -10.60, -3.13, 0.0, false),
                ("it flew longer", "w1", "4", "e7", 102.38, true, -9.60, -3.13, 0.06, false),
            }))
            {
                var s = Newer();
                foreach (var (side, way, began, struck, whom, x, toX, toY, flew, y) in new[]
                    { (s.Host, "4", 50.0, 50.115, "e7", 104.22, -9.77, -3.35, 0.25, 100.2 - hostsLow), (s.Guest, guestsWay, 49.964, 50.013, guestStrikes, guestsX, endX, endY, 0.25 + late, 100.2 - guestsLow) })
                {
                    side.Add(New(began, "prj", "900", owner, "ShockDart", "100.00", "100.00"));
                    side.Add(New(began + 0.03, "turn", "p900", way, "1.00"));
                    foreach (string enemy in new[] { "7", "8" })
                        foreach (var (sec, at) in new[] { (struck - 0.2, side == s.Host && !knightWasThere ? x : x - 3.2), (struck, x), (struck + 0.2, x + 3.2) })
                            side.Add(New(sec, "ene", enemy, Session.N(at), Session.N(y - 1), "140", "Hurt", "3", "Hurt"));
                    if (whom != "")
                    {
                        side.Add(New(struck, "hit", whom, "8", "0", owner));
                        side.Add(New(struck, "cos", "899", Fields("cos", "Test", Session.N(x), Session.N(y))));
                    }
                    // It waits unseen for the host's word, which takes it away where the host's burst.
                    bool byWord = side == s.Guest && waits > 0;
                    side.Add(New(struck + flew + (byWord ? waits : 0), "went", "p900", Session.N(byWord ? 104.22 - 9.77 + beside : x + toX + 0.7), Session.N(byWord ? 100.2 - hostsLow - 3.35 : y + toY + 0.27)));
                    side.Add(New(struck + flew, "cos", "901", Fields("cos", "Test", Session.N(x + toX), Session.N(y + toY))));
                }
                bool told = Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("Test") && m.Text.Contains("units apart"));
                T.Check(told != (clean && reached), $"{what}, waits {waits}, beside {beside}, low {hostsLow} and {guestsLow}: clean should be {clean && reached}");
            }

            // Each case as it was, then with a dart that waits for the word (spells-lightning 2026-12-31_14-02-34): long enough, too long, and taken away elsewhere.
            static IEnumerable<(string, string, string, string, double, bool, double, double, double, bool, double, double)> Waiting((string, string, string, string, double, bool, double, double, double, bool Clean)[] cases) =>
                cases.SelectMany(c => new[] { (0.0, 0.0), (0.13, 0.0), (0.3, 0.0), (0.13, 1.0) }.Select(w =>
                    (c.Item1, c.Item2, c.Item3, c.Item4, c.Item5, c.Item6, c.Item7, c.Item8, c.Item9, c.Clean && w.Item1 < 0.25 && w.Item2 == 0, w.Item1, w.Item2)));
        }

        // spells-lightning 2027-01-01_22-21-27, 96.5 to 96.8 s: darts thrown at a slant at a knight that a blow throws along the floor strike him the further beside their line the further he has come.
        // The first is the second dart of that volley, the other the fourth, which the host threw 103 ms after the guest, because the guest's game stood 91 ms just then.
        [Test]
        private static void AnOwnDartThrownAtASlantAtOneWhoFliesAlongTheFloor()
        {
            foreach (var (what, fourth, owner, turned, frameAt, clean) in new[]
            {
                ("the second, as recorded", false, "w1", 0.0, 0.0, true), ("the second, sprang 3 degrees another way", false, "w1", 3.0, 0.0, false), ("the second, a friend's", false, "w2", 0.0, 0.0, false),
                ("the fourth, as recorded", true, "w1", 0.0, 50.092, true), ("the fourth, no long frame", true, "w1", 0.0, 0.0, false), ("the fourth, the frame was over before the throw", true, "w1", 0.0, 49.990, false),
                ("the fourth, the frame began after the touch", true, "w1", 0.0, 50.200, false), ("the fourth, sprang 3 degrees another way", true, "w1", 3.0, 50.092, false), ("the fourth, a friend's", true, "w2", 0.0, 50.092, false),
            })
            {
                var s = Newer();
                if (fourth)
                {
                    Dart(s.Host, owner, "8", 50.103, 50.300, 0.249, 106.49, 100.27, 95.67, 102.27, 0, 0.35);
                    Dart(s.Guest, owner, "8", 50.000, 50.089, 0.233, 103.06, 100.04, 91.72, 101.85, turned, 0.35, (50.560, 95.67, 102.27));
                }
                else
                {
                    Dart(s.Host, owner, "12", 50.053, 50.101, 0.249, 102.56, 99.89, 91.89, 97.13, 0, 0.2);
                    Dart(s.Guest, owner, "12", 50.000, 50.015, 0.257, 101.07, 99.89, 90.42, 96.77, turned, 0.2, (50.372, 91.89, 97.13));
                }
                if (frameAt > 0) s.Guest.Add(New(frameAt, "feel", "-", "hitchMs", frameAt == 50.200 ? "60.00" : "91.03"));
                var rows = Compare(s).Mismatches.Where(m => m.Kind == "cos" && m.Text.Contains("units apart")).Select(m => m.Text).ToArray();
                T.Check(rows.Length == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", rows)}");
            }
        }

        // spells-lightning 2027-01-02_13-09-58, 104.4 to 104.7 s: thrown at -16 degrees at a knight who is thrown along the floor. The dart met him 0.83 units below the flash, and its line passed 1.01 from that.
        [Test]
        private static void AnOwnDartIsAsFarBesideTheBodyAsWhereItMetIt()
        {
            foreach (var (what, owner, turned, higher, clean) in new[]
            {
                ("as recorded", "w1", 0.0, 0.0, true), ("a friend's", "w2", 0.0, 0.0, false), ("it sprang 3 degrees another way", "w1", 3.0, 0.0, false), ("it passed below the knight", "w1", 0.0, 0.3, false),
            })
            {
                var s = Newer();
                Dart(s.Host, owner, "-16", 50.090, 50.139, 0.250, 102.37, 100.37 + higher, 91.77, 102.50 + higher, 0, 0.2);
                Dart(s.Guest, owner, "-16", 50.065, 50.081, 0.249, 101.11, 100.37 + higher, 90.31, 102.92 + higher, turned, 0.2, (50.414, 91.77, 102.50 + higher));
                var rows = Compare(s).Mismatches.Where(m => m.Kind == "cos" && m.Text.Contains("units apart")).Select(m => m.Text).ToArray();
                T.Check(rows.Length == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", rows)}");
            }
        }

        // One dart of the own Shock Volley from the throw over the blow to its end, with the knight on his way.
        private static void Dart(List<Ev> side, string owner, string way, double thrown, double struck, double flew, double x, double y, double endX, double endY, double turned, double comesSec, (double Sec, double X, double Y)? taken = null)
        {
            string id = Session.N(thrown);
            double turn = turned * Math.PI / 180, toX = endX - x, toY = endY - y;
            (endX, endY) = (x + toX * Math.Cos(turn) - toY * Math.Sin(turn), y + toX * Math.Sin(turn) + toY * Math.Cos(turn));
            side.Add(New(thrown, "prj", id, owner, "ShockDart", "100.00", "100.00"));
            side.Add(New(thrown + 0.015, "turn", "p" + id, way, "1.00"));
            foreach (var (sec, at) in new[] { (struck - comesSec, x - 3.6), (struck, x), (struck + 0.2, x + 2) }) side.Add(New(sec, "ene", "7", Session.N(at), Session.N(y - 1), "140", "Hurt", "3", "Hurt"));
            side.Add(New(struck, "hit", "e7", "8", "0", owner));
            side.Add(New(struck, "cos", "8" + id, Fields("cos", "Test", Session.N(x), Session.N(y))));
            side.Add(New(struck + flew, "cos", "9" + id, Fields("cos", "Test", Session.N(endX), Session.N(endY))));
            var (sec1, goneX, goneY) = taken ?? (struck + flew + 0.002, endX, endY);
            side.Add(New(sec1, "went", "p" + id, Session.N(goneX), Session.N(goneY)));
        }

        // spells-versus-lightning-guest 2027-01-01_21-51-15, 202.5 and 202.8 s: in versus a dart that strikes within its reach of the wizard that threw it flies back at that one; further off it rolls its way.
        [Test]
        private static void AnOwnDartThatStruckAThrownWizardSooner()
        {
            // Where the host's wizard was struck on each screen, and from there to the end of the flight.
            foreach (var (what, owner, guestStrikes, hostX, guestX, hostTo, guestTo, clean) in new[]
            {
                ("only the nearer flew at its wizard", "w1", true, 105.10, 104.80, (-10.52, 2.57), (-10.84, 0.0), true), ("both rolled alike", "w1", true, 108.50, 107.30, (-10.34, -2.75), (-10.58, -2.89), true),
                ("a friend's", "w2", true, 105.10, 104.80, (-10.52, 2.57), (-10.84, 0.0), false), ("the guest's struck nobody", "w1", false, 105.10, 104.80, (-10.52, 2.57), (-10.84, 0.0), false),
                ("the further one flew at its wizard", "w1", true, 104.80, 105.10, (-10.52, 2.57), (-10.84, 0.0), false), ("neither flew at its wizard", "w1", true, 105.10, 104.80, (-10.52, 2.57), (-10.52, -2.57), false),
                ("both far beyond that reach", "w1", true, 108.50, 107.30, (-10.52, 2.57), (-10.84, 0.0), false), ("both well within it", "w1", true, 103.50, 103.20, (-10.52, 2.57), (-10.84, 0.0), false),
                ("it flew less far", "w1", true, 105.10, 104.80, (-10.52, 2.57), (-8.84, 0.0), false),
            })
            {
                var s = Newer();
                foreach (var (side, thrown, struck, x, to) in new[] { (s.Host, 50.022, 50.131, hostX, hostTo), (s.Guest, 50.000, 50.094, guestX, guestTo) })
                {
                    foreach (string slot in new[] { "0", "1", "2" }) side.RemoveAll(e => e.Kind == "wiz" && e.Key == slot && e.T >= Session.T0 + 49500 && e.T <= Session.T0 + 50700);
                    foreach (var (sec, at) in new[] { (struck - 0.2, x - 1.6), (struck, x), (struck + 0.2, x + 1.6) }) side.Add(New(sec, "wiz", "0", Session.N(at), "100.00", "480", "Hurt", "3", "Hurt"));
                    foreach (double sec in new[] { struck - 0.2, struck, struck + 0.2 }) side.Add(New(sec, "wiz", "1", "100.00", "100.00", "500", "UseShockVolley", "1", "BackhandRight"));
                    side.Add(New(thrown, "prj", "900", owner, "ShockDart", "101.16", "100.85"));
                    side.Add(New(thrown + 0.016, "turn", "p900", "0", "1.00"));
                    if (side == s.Host || guestStrikes)
                    {
                        side.Add(New(struck, "hit", "w0", "8", "0", owner));
                        side.Add(New(struck, "cos", "899", Fields("cos", "Test", Session.N(x), "100.85")));
                    }
                    side.Add(New(struck + 0.25, "cos", "901", Fields("cos", "Test", Session.N(x + to.Item1), Session.N(100.85 + to.Item2))));
                    side.Add(New(struck + (side == s.Host ? 0.251 : 0.296), "went", "p900", Session.N(hostX + hostTo.Item1), Session.N(100.85 + hostTo.Item2)));
                }
                var rows = Compare(s).Mismatches.Where(m => m.Kind == "cos" && m.Text.Contains("Test") && m.Text.Contains("units apart")).Select(m => m.Text).ToArray();
                T.Check(rows.Length == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", rows)}");
            }
        }

        // spells-lightning 2027-01-01_02-46-41, 96.4 s: three darts of one volley, each of which met the thrown knight earlier on the guest. The guest's third ended beside where the host's first had,
        // and the sparks that were left belonged to two different darts.
        [Test]
        private static void EachSparkIsComparedWithTheEndOfItsOwnDart()
        {
            // The guest's third dart: as recorded, struck another one, sprang another way, ended unseen; the flash of its touch left out beside another, and not there at all.
            // And with a spark that only the guest had, in the next volley (2027-01-01_22-21-27, 98.8 s) or beside these darts.
            foreach (var (what, third, turns, shown, flash, clean) in new[]
            {
                ("a spark too many in the next volley", "e7", 1.0, true, "cos", true), ("a spark too many beside them", "e7", 1.0, true, "cos", false),
                ("as recorded", "e7", 1.0, true, "cos", true), ("the third struck another one", "e8", 1.0, true, "cos", false), ("the third sprang another way", "e7", -1.0, true, "cos", false),
                ("the third showed none", "e7", 1.0, false, "cos", false), ("its flash was left out", "e7", 1.0, true, "hid", true), ("it had no flash", "e7", 1.0, true, "", false),
            })
            {
                var s = Newer();
                // Way, thrown, struck, where the knight was struck, and from there to the end of the flight.
                foreach (var (side, darts) in new[]
                {
                    (s.Host, new[] { (50.000, 50.100, 103.76), (50.115, 50.214, 105.25), (50.230, 50.329, 106.68) }),
                    (s.Guest, new[] { (49.963, 49.978, 101.60), (50.029, 50.094, 102.81), (50.096, 50.226, 104.53) }),
                })
                    for (int i = 0; i < darts.Length; i++)
                    {
                        var (thrown, struck, x) = darts[i];
                        bool last = side == s.Guest && i == 2;
                        string id = "90" + i, whom = last ? third : "e7";
                        double toX = new[] { -9.69, -9.33, -9.24 }[i], toY = new[] { -4.52, -3.70, -5.29 }[i] * (last ? turns : 1);
                        side.Add(New(thrown, "prj", id, "w1", "ShockDart", "100.00", "100.00"));
                        side.Add(New(thrown + 0.015, "turn", "p" + id, "2", "1.00"));
                        foreach (string enemy in new[] { "7", "8" }) side.Add(New(struck, "ene", enemy, Session.N(x), "99.10", "140", "Hurt", "3", "Hurt"));
                        side.Add(New(struck, "hit", whom, "8", "0", "w1"));
                        string kind = last ? flash : "cos";
                        if (kind == "hid") side.Add(New(struck, "hid", "-", "Test", Session.N(x), "100.10"));
                        else if (kind != "") side.Add(New(struck, "cos", "80" + i, Fields("cos", "Test", Session.N(x), "100.10")));
                        side.Add(New(struck + 0.25, "went", "p" + id, Session.N(x + toX), Session.N(100.10 + toY)));
                        if (!last || shown) side.Add(New(struck + 0.25, "cos", "70" + i, Fields("cos", "Test", Session.N(x + toX), Session.N(100.10 + toY))));
                    }
                if (what.StartsWith("a spark too many"))
                {
                    Dart(s.Host, "w1", "12", 52.453, 52.501, 0.249, 102.56, 99.89, 91.89, 97.13, 0, 0.2);
                    Dart(s.Guest, "w1", "12", 52.400, 52.415, 0.257, 101.07, 99.89, 90.42, 96.77, 0, 0.2, (52.772, 91.89, 97.13));
                    double over = what.EndsWith("beside them") ? 50.45 : 52.60;
                    s.Guest.Add(New(over - 0.25, "prj", "950", "w1", "ShockDart", "100.00", "100.00"));
                    s.Guest.Add(New(over, "cos", "951", Fields("cos", "Test", "95.00", "110.00")));
                    s.Guest.Add(New(over + 0.002, "went", "p950", "95.00", "110.00"));
                }
                var rows = Compare(s).Mismatches.Where(m => m.Kind == "cos").Select(m => m.Text).ToArray();
                T.Check(rows.Length == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", rows)}");
            }
        }

        // spells-lightning 2027-01-01_21-37-41, 100.1 s: the guest's own dart struck the thrown knight 87 ms sooner, passed the next one by, which the host's grazed, showed its end and then flew on from the host's place.
        [Test]
        private static void AnOwnDartThatShowedItsEndBeforeTheWordOfItsNextTouch()
        {
            foreach (var (what, owner, guestsWay, guestStrikes, wasThere, next, nextAt, flew, goneAt, goneX, clean) in new[]
            {
                // Its line passes 1.04 units from the middle of the host's knight, and it met him 0.93 below that; then a quarter of a unit lower.
                ("slanted", "w1", "-16", "e7", true, "e8", 50.314, 0.250, 50.795, 100.89, true), ("slanted, too low", "w1", "-16", "e7", true, "e8", 50.314, 0.250, 50.795, 100.89, false),
                ("as recorded", "w1", "-5", "e7", true, "e8", 50.314, 0.250, 50.795, 100.89, true),
                ("a friend's", "w2", "-5", "e7", true, "e8", 50.314, 0.250, 50.795, 100.89, false),
                ("thrown another way", "w1", "5", "e7", true, "e8", 50.314, 0.250, 50.795, 100.89, false),
                ("the guest's struck another one", "w1", "-5", "e8", true, "e8", 50.314, 0.250, 50.795, 100.89, false),
                ("the guest's struck nobody", "w1", "-5", "", true, "e8", 50.314, 0.250, 50.795, 100.89, false),
                ("the knight never was there", "w1", "-5", "e7", false, "e8", 50.314, 0.250, 50.795, 100.89, false),
                ("the host's touched nobody more", "w1", "-5", "e7", true, "", 50.314, 0.250, 50.795, 100.89, false),
                ("the word was long there", "w1", "-5", "e7", true, "e8", 50.155, 0.250, 50.795, 100.89, false),
                ("it ended in the middle of its flight", "w1", "-5", "e7", true, "e8", 50.314, 0.150, 50.795, 100.89, false),
                ("it was gone with that spark", "w1", "-5", "e7", true, "e8", 50.314, 0.250, 50.320, 100.89, false),
                ("it was taken away elsewhere", "w1", "-5", "e7", true, "e8", 50.314, 0.250, 50.795, 102.89, false),
            })
            {
                var s = Newer();
                foreach (var (side, thrown, way, struck, whom, x) in new[] { (s.Host, 50.000, what.StartsWith("slanted") ? "-16" : "-5", 50.150, "e7", 109.50), (s.Guest, 49.968, guestsWay, 50.063, guestStrikes, 107.82) })
                {
                    bool host = side == s.Host;
                    side.Add(New(thrown, "prj", "900", owner, "ShockDart", "104.28", what == "slanted" ? "100.42" : what == "slanted, too low" ? "100.17" : "99.81"));
                    side.Add(New(thrown + 0.03, "turn", "p900", way, "1.00"));
                    foreach (string enemy in new[] { "7", "8" })
                        foreach (var (sec, at) in new[] { (struck - 0.2, host && !wasThere ? x : x - 3.4), (struck, x), (struck + 0.2, x + 1.5) })
                            side.Add(New(sec, "ene", enemy, Session.N(at), "99.00", "140", "Hurt", "3", "Hurt"));
                    if (whom != "")
                    {
                        side.Add(New(struck, "hit", whom, "8", "0", owner));
                        side.Add(New(struck, "cos", "899", Fields("cos", "Test", Session.N(x), "100.00")));
                    }
                    if (host && next != "") side.Add(New(nextAt, "hit", next, "8", "0", owner));
                    if (!host) side.Add(New(struck + flew, "cos", "901", Fields("cos", "Test", "96.71", "102.16")));
                    // Both end at one place at last.
                    side.Add(New(50.779, "cos", "902", Fields("cos", "Test", "100.89", "96.18")));
                    side.Add(New(host ? 50.781 : goneAt, "went", "p900", host ? "101.64" : Session.N(goneX), host ? "96.46" : "96.18"));
                }
                // Another dart's spark, as in the run: the guest's first one has a partner by its place.
                s.Host.Add(New(50.017, "cos", "898", Fields("cos", "Test", "107.85", "100.00")));
                var rows = Compare(s).Mismatches.Where(m => m.Kind == "cos" && m.Text.Contains("units apart")).Select(m => m.Text).ToArray();
                T.Check(rows.Length == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", rows)}");
            }
        }

        // spells-lightning 2026-12-29_18-17-40, 159.2 s: a splinter that flew out of the arena on both screens.
        [Test]
        private static void TheEndOfAShotOutOfSightIsSeenByNobody()
        {
            foreach (var (what, hostsX, guestsX, shotOnHost, flies, clean, behind) in new[]
            {
                ("as recorded", "-900.00", "-860.00", true, 7.0, true, 0.0), ("the host's is near", "10.00", "-860.00", true, 7.0, false, 0.0), ("the guest's is near", "-900.00", "10.00", true, 7.0, false, 0.0),
                ("no shot on the host", "-900.00", "-860.00", false, 7.0, false, 0.0), ("a short flight", "-900.00", "-860.00", true, 0.5, false, 0.0),
                ("its first touch was at once", "-134.00", "-131.00", true, 3.75, true, 0.0), ("the other way", "-134.00", "134.00", true, 3.75, false, 0.0), ("it was stopped on its way", "-134.00", "-131.00", true, 3.0, false, 0.0),
                ("a long frame at the end", "-134.00", "-131.00", true, 3.75, true, 3.6), ("an end elsewhere", "-134.00", "-131.00", true, 3.75, false, 9.0),
            })
            {
                var s = Newer();
                foreach (var (side, x) in new[] { (s.Host, hostsX), (s.Guest, guestsX) })
                {
                    side.Add(New(52, "cos", "900", Fields("cos", "Test", x, "0.00")));
                    if (side == s.Host && !shotOnHost) continue;
                    side.Add(New(52 - flies, "prj", "900", "w1", "VoltSplinterProjectile", "0.00", "0.00"));
                    side.Add(New(52, "went", "p900", x, Session.N(side == s.Guest ? behind : 0)));
                }
                bool told = Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("Test") && m.Text.Contains("units apart"));
                T.Check(told != clean, $"{what}: clean should be {clean}");
            }
        }

        // spells-lightning 2026-12-29_18-37-24, 45.5 s: the bolt of a Piercing Shock at a wall, 0.55 units long on the guest and 0.06 on the host.
        [Test]
        private static void ABoltTooShortForATipHasNone()
        {
            foreach (var (what, hostsX, hostStrikes, guestsX, tipY, onHost, clean) in new[]
            {
                ("as recorded", 112.06, true, 111.45, "100.00", false, true), ("the tip on the host", 112.06, true, 111.45, "100.00", true, true),
                ("the host's was long enough", 111.40, true, 111.45, "100.00", false, false), ("the host's never struck", 112.06, false, 111.45, "100.00", false, false),
                ("two steps apart", 112.06, true, 110.45, "100.00", false, false), ("a tip beside the bolt", 112.06, true, 111.45, "100.60", false, false),
            })
            {
                var s = Newer();
                var (with, without) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                Bolt(with, guestsX);
                if (hostStrikes) Bolt(without, hostsX);
                with.Add(New(50.016, "cos", "902", Fields("cos", "LightningTip", "111.50", tipY)));
                bool told = Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("LightningTip"));
                T.Check(told != clean, $"{what}: clean should be {clean}");
            }

            static void Bolt(List<Ev> side, double x)
            {
                side.Add(New(50, "atk", "901", "w1", "UsePiercingShock", Session.N(x - 0.25), "100.00"));
                side.Add(New(50, "cos", "901", Fields("cos", "LightningSectionedTrail", Session.N(x), "100.00")));
            }
        }

        // playthrough-rush 2026-12-28_23-57-28, 311.5 s: the host's own arc touched one metal thing, the guest's another one.
        [Test]
        private static void TheBlastOfAnArcBeforeAThingThatBothSawBreak()
        {
            foreach (var (what, name, hostsPieces, guestsPieces, guestsPlace, guestsBlast, clean) in new[]
            {
                ("as recorded", "FireExplosion", true, true, "36.25", false, true), ("another blast", "PoisonExplosion", true, true, "36.25", false, false),
                ("nothing broke on the host", "FireExplosion", false, true, "36.25", false, false), ("nothing broke on the guest", "FireExplosion", true, false, "36.25", false, false),
                ("another thing broke on the guest", "FireExplosion", true, true, "33.25", false, false), ("the guest's blast is there too, elsewhere", "FireExplosion", true, true, "36.25", true, false),
            })
            {
                var s = Newer();
                Effect(s.Host, 50, "1", name, "4.05", "37.47");
                Struck(s.Host, 50, "36.25", hostsPieces);
                Struck(s.Guest, 50.016, guestsPlace, guestsPieces);
                if (guestsBlast) Effect(s.Guest, 50.016, "2", name, "6.10", "36.25");
                Effect(s.Guest, 50.1, "3", name, "4.73", "45.03");
                bool told = Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains(name) && m.Text.Contains("units apart"));
                T.Check(told != clean, $"{what}: clean should be {clean}");
            }

            static void Effect(List<Ev> side, double at, string key, string name, string x, string y) =>
                side.Add(New(at, "cos", key, Fields("cos", name, x, y)));
            static void Struck(List<Ev> side, double at, string y, bool broke)
            {
                side.Add(New(at, "snd", "904", "ImpactFire", "4.37", y, "1", "0", "0"));
                if (broke) Effect(side, at, "4", "MetalDebrisEmitter", "4.37", y);
            }
        }

        [Test]
        private static void OnlyTheTipOfAStrikeThatTheTestLetGoOnIsLeftOut()
        {
            foreach (var (what, effect, saidAt, word, tips, told) in new[]
            {
                ("the test says so", "LightningTip", 50.1, "strike", 1, 0), ("it says nothing", "LightningTip", 0.0, "strike", 1, 1), ("another moment", "LightningTip", 50.2, "strike", 1, 1),
                ("another word", "LightningTip", 50.1, "windup", 1, 1), ("another effect", "LightningHitEffect", 50.1, "strike", 1, 1), ("a second tip", "LightningTip", 50.1, "strike", 2, 1),
            })
            {
                var s = Newer();
                for (int i = 0; i < tips; i++)
                {
                    s.Host.Add(New(50, "cos", "90" + i, Fields("cos", effect, "-0.60", (100 + 20 * i) + ".00")));
                    s.Guest.Add(New(50.1, "cos", "90" + i, Fields("cos", effect, "0.00", (105 + 20 * i) + ".00")));
                }
                if (saidAt > 0) s.Guest.Add(New(saidAt, "apart", word, "7", "1"));
                int found = Compare(s).Mismatches.Count(m => m.Text.Contains("units apart"));
                T.Check(found == told, $"{what}: {found}");
            }
        }

        // Two knights struck an enemy in one frame, and the last blow was another one on each screen: spells-chaos 2026-12-28_22-15-28, 178.4 s.
        [Test]
        private static void ABodyThatComesToLieElsewhereIsNamed()
        {
            foreach (var (x, named) in new[] { ("2.40", false), ("4.00", true) })
            {
                var s = Newer();
                s.Host.Add(New(51, "rest", "900", "1.00", "2.00"));
                s.Guest.Add(New(51.1, "rest", "900", x, "2.00"));
                T.Check(named == Compare(s).Mismatches.Exists(m => m.Text.Contains("the body of enemy 900 came to lie 3.0 units from the host's")), x);
            }
        }

        // Two of one name in one moment: written the other way round on the guest they are the same two. One that is really off is told once, with its own partner:
        // taken by their order, or each with the nearest that was left, both would be told, or the wrong one.
        [Test]
        private static void TwoOfOneMomentGoByTheirPlace()
        {
            foreach (var (what, first, second, told) in new[]
            {
                ("the other way round", "120.00", "100.00", ""), ("one of them off", "120.00", "104.00", "(100.00, 100.00) on the host, at (104.00, 100.00) on the guest, 4.0"),
                ("both off", "124.00", "103.00", "(100.00, 100.00) on the host, at (103.00, 100.00) on the guest, 3.0|(120.00, 100.00) on the host, at (124.00, 100.00) on the guest, 4.0"),
            })
            {
                var s = Newer();
                foreach (string x in new[] { "100.00", "120.00" }) s.Host.Add(New(50, "cos", "900", Fields("cos", "Test", x, "100.00")));
                foreach (string x in new[] { first, second }) s.Guest.Add(New(50.02, "cos", "900", Fields("cos", "Test", x, "100.00")));
                var found = Compare(s).Mismatches.Where(m => m.Text.Contains("units apart")).Select(m => m.Text).ToList();
                string[] wanted = told.Split('|', StringSplitOptions.RemoveEmptyEntries);
                T.Check(found.Count == wanted.Length && wanted.All(w => found.Any(f => f.Contains(w))), $"{what}: {string.Join("; ", found)}");
            }
        }

        // Two fire arcs of one moment, 2.1 units apart on the host and 1.2 on the guest, whose recorder leaves the second out: relics-5 2026-12-28_23-19-48, 18.5 s.
        // What it left out counts where it was, under its own name and in its moment. Without a word of it, or elsewhere, the difference is told.
        [Test]
        private static void OneThatTheRecorderLeftOutIsLookedForWhereItWas()
        {
            foreach (var (name, x, sec, told) in new[]
            {
                ("Test", "100.40", 50.02, false), ("", "", 0.0, true), ("Test", "104.00", 50.02, true), ("Other", "100.40", 50.02, true), ("Test", "100.40", 51.0, true),
            })
                foreach (bool onGuest in new[] { true, false })
                {
                    var s = Newer();
                    var (one, other) = onGuest ? (s.Host, s.Guest) : (s.Guest, s.Host);
                    one.Add(New(50, "cos", "900", Fields("cos", "Test", "100.00", "100.00")));
                    other.Add(New(50, "cos", "900", Fields("cos", "Test", "101.90", "100.00")));
                    if (name != "") other.Add(New(sec, "hid", "-", name, x, "100.00"));
                    var found = Compare(s).Mismatches.Where(m => m.Text.Contains("units apart")).Select(m => m.Text).ToList();
                    T.Check(found.Count == (told ? 1 : 0), $"{name} {x} {sec} {onGuest}: {string.Join("; ", found)}");
                }
        }

        // versus-match-chaos 2026-12-30_00-37-58, 97.2 s: each screen wrote the stars, with their sound, of another one of two, and only the stars of the other as left out.
        [Test]
        private static void TheSoundOfStarsThatTheRecorderLeftOut()
        {
            foreach (var (what, name, onHost, onGuest, told) in new[]
            {
                ("as recorded", "StunEffect", "102.50", "104.85", false), ("the host left out others", "StunEffect", "108.00", "104.85", true), ("the guest did", "StunEffect", "102.50", "110.00", true),
                ("nothing was left out", "StunEffect", "", "", true), ("another effect", "Test", "102.50", "104.85", true),
            })
            {
                var s = Newer();
                foreach (var (screen, y, left) in new[] { (s.Host, 102.35, onHost), (s.Guest, 100.0, onGuest) })
                {
                    string Text(double v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                    screen.Add(New(50, "snd", "900", name, "100.00", Text(y), "1", "0", "0", "-1.00", "1.00"));
                    screen.Add(New(50, "cos", "900", Fields("cos", name, "100.00", Text(y + 2.5))));
                    if (left != "") screen.Add(New(50.03, "hid", "-", name, "100.10", left));
                }
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("units apart")) == told, what);
            }
        }

        // Places on a line. By their order the first two would pair 0-11 and 10-6. In the third both ways are equally long, so either will do. What is left over stays alone.
        [Test]
        private static void PairsWithTheShortestWaysInAll()
        {
            foreach (var (host, guest, tol, wanted) in new[]
            {
                (new[] { 0.0, 10 }, new[] { 11.0, 6 }, 1L, "0-6 10-11"), (new[] { 0.0, 3 }, new[] { 2.0, -9 }, 1L, "0--9 3-2"), (new[] { 0.0, 1 }, new[] { 1.4, 30 }, 1L, "0-1.4 1-30"),
                (new[] { 0.0, 5, 9 }, new[] { 5.0 }, 1L, "5-5"), (new[] { 5.0 }, new[] { 0.0, 9, 5 }, 1L, "5-5"), (new double[0], new[] { 1.0 }, 1L, ""), (new[] { 0.0 }, new[] { 0.0 }, -1L, ""),
            })
            {
                var pairs = Pairing.ByPlace(host.ToList(), guest.ToList(), _ => 0L, (a, b) => Math.Abs(a - b), tol);
                string got = string.Join(" ", pairs.Select(p => FormattableString.Invariant($"{p.Host}-{p.Guest}")));
                double sum = pairs.Sum(p => Math.Abs(p.Host - p.Guest));
                T.Check(got == wanted || wanted == "0-1.4 1-30" && pairs.Count == 2 && Math.Abs(sum - 30.4) < 0.01, $"{got} instead of {wanted}");
            }
        }

        // rooms-ice-1 2026-12-28_19-04-12: icicles of a blizzard fall by each screen's own dice. The same effect without an icicle counts.
        [Test]
        private static void ABlizzardsIciclesFallAnywhereOtherIceDoesNot()
        {
            foreach (var (icicle, onGuest, told) in new[] { (true, true, false), (false, false, true), (true, false, true) })
            {
                var s = Newer();
                foreach (var (screen, x, has) in new[] { (s.Host, "100.00", icicle && onGuest), (s.Guest, "104.00", onGuest) })
                {
                    if (has) screen.Add(New(50, "cos", "900", Fields("cos", "BlizzardIcicle", x, "100.00")));
                    screen.Add(New(50.3, "cos", "901", Fields("cos", "IcicleFloorBreakEffect", x, "100.00")));
                }
                T.Check(Compare(s).Mismatches.Any(m => m.Text.Contains("units apart")) == told, $"icicle {icicle}, on the guest {onGuest}");
            }
        }

        // ground-aims 2026-12-29_01-11-46, 216.9 s: two icicles fell close to each other in one moment, and the recorder writes the second as "hid" or, within half a unit, not at all.
        [Test]
        private static void ABlizzardsIcicleBesideAnotherIsOneToo()
        {
            foreach (var (what, kind, x, told) in new[] { ("left out", "hid", 100.05, false), ("not written", "cos", 100.45, false), ("another place left out", "hid", 101.2, true), ("another place", "cos", 101.2, true) })
            {
                var s = Newer();
                foreach (var (screen, off) in new[] { (s.Host, 0.0), (s.Guest, 4.0) })
                {
                    string at = (x + off).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                    screen.Add(kind == "hid" ? New(50, "hid", "-", "BlizzardIcicle", at, "100.00") : New(50, "cos", "900", Fields("cos", "BlizzardIcicle", at, "100.00")));
                    screen.Add(New(50.3, "cos", "901", Fields("cos", "IcicleFloorBreakEffect", (100 + off).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), "100.00")));
                }
                T.Check(Compare(s).Mismatches.Any(m => m.Text.Contains("units apart")) == told, what);
            }
        }

        // versus-match-lightning 2026-12-28_18-56-13, 162.5 s.
        [Test]
        private static void ASpinnerEndsSomewhereOnItsRound()
        {
            foreach (var (what, x, spins, told) in new[] { ("on its round", "98.00", true, false), ("off it", "108.00", true, true), ("no spinner on the guest", "98.00", false, true) })
            {
                var s = Newer();
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    screen.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T > Session.T0 + 49000 && e.T < Session.T0 + 51000);
                    for (int i = 0; i < 20; i++) screen.Add(New(49.02 + i * 0.1, "wiz", "1", "100.00", "100.00", "100", "Idle", "1"));
                    if (screen == s.Host || spins) screen.Add(New(49.7, "prj", "900", "w1", "AirSpinner", "101.00", "102.00"));
                    foreach (string name in new[] { "WindTwirlSmallEffect", "DustEmitter" }) screen.Add(New(50, "cos", "900", Fields("cos", name, screen == s.Host ? "102.00" : x, "100.00")));
                }
                T.Check(Compare(s).Mismatches.Count(m => m.Text.Contains("units apart")) == (told ? 2 : 0), what);
            }
        }

        // playthrough-loop 2026-12-29_21-47-35, 1149.6 s.
        [Test]
        private static void AChargeThatEndedInALongFrameLeavesItsDustFurtherBack()
        {
            foreach (var (what, x, frameMs, prefab, told) in new[] { ("as in the run", "94.00", 130, "OrbChargeFamiliar", false), ("no long frame", "94.00", 30, "OrbChargeFamiliar", true),
                ("not on its way", "106.00", 130, "OrbChargeFamiliar", true), ("further back than that", "88.00", 130, "OrbChargeFamiliar", true), ("another enemy", "94.00", 130, "Knight", true) })
            {
                var s = Newer();
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    screen.Add(New(48, "esp", "900", prefab, "60.00", "100.00"));
                    screen.Add(New(48.5, "est", "900", "Attack"));
                    for (int i = 0; i <= 20; i++) screen.Add(New(49 + i * 0.05, "ene", "900", (60 + 2 * i).ToString() + ".00", "100.00", "65", "Attack", "2", "ChargeWindup")); // 40 units a second
                    screen.Add(New(50.05, "ene", "900", "100.00", "100.00", "65", "Attack", "2", "ChargeWinddown"));
                }
                s.Host.Add(New(50, "cos", "902", Fields("cos", "DustEmitter", "100.00", "101.00")));
                s.Guest.Add(New(50.03, "cos", "902", Fields("cos", "DustEmitter", x, "101.00")));
                s.Guest.Add(New(50.035, "feel", "-", "hitchMs", frameMs.ToString() + ".00"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("units apart")) == told, what);
            }
        }

        // playthrough-rush 2026-12-29_02-10-51, 313.6 s.
        [Test]
        private static void TwoShotsThatMeetMakeOneSpark()
        {
            foreach (var (what, second, guestKnock, told) in new[] { ("as in the run", true, true, false), ("the host's has one knock", false, true, true), ("no knock on the guest", true, false, true) })
            {
                var s = Newer();
                s.Host.Add(New(50, "snd", "990", "ImpactNegate", "101.98", "97.13", "1", "0", "0"));
                if (second) s.Host.Add(New(50, "snd", "991", "ImpactNegate", "100.69", "99.48", "1", "0", "0"));
                s.Host.Add(New(50, "cos", "902", Fields("cos", "HitSparkEmitter", "101.89", "97.31")));
                if (guestKnock) s.Guest.Add(New(50.01, "snd", "990", "ImpactNegate", "100.69", "99.48", "1", "0", "0"));
                s.Guest.Add(New(50.01, "cos", "902", Fields("cos", "HitSparkEmitter", "100.69", "99.48")));
                T.Check(Compare(s).Mismatches.Count(m => m.Kind == "cos" && m.Text.Contains("units apart")) == (told ? 1 : 0), what);
            }
        }

        // playthrough-rush 2026-12-29_02-10-51, 438.9 s: a blow ended a dash of the last boss.
        [Test]
        private static void TheStarsOverABossInADashAreWhereItIs()
        {
            foreach (var (what, x, y, told) in new[] { ("over it on both", "100.11", "101.76", false), ("beside it on the guest", "99.60", "101.76", true) })
            {
                var s = Newer();
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    screen.Add(New(48, "esp", "901", "FinalBoss", "100.00", "97.00"));
                    screen.Add(New(48.01, "est", "901", "Dash"));
                    for (int i = 0; i < 30; i++)
                        screen.Add(New(48.05 + i * 0.1, "ene", "901", i < 19 ? "100.00" : screen == s.Host ? "101.00" : "100.11", i < 19 ? "97.00" : screen == s.Host ? "100.00" : "98.51", "31", "Dash"));
                    screen.Add(New(50, "cos", "902", Fields("cos", "StunEffect", screen == s.Host ? "101.00" : x, screen == s.Host ? "103.25" : y)));
                }
                T.Check(Compare(s).Mismatches.Count(m => m.Kind == "cos" && m.Text.Contains("units apart")) == (told ? 1 : 0), what);
            }
        }

        // playthrough-rush 2026-12-29_01-56-21, 439.6 s.
        [Test]
        private static void TheLastBossCracklesAnywhereAroundItself()
        {
            foreach (var (what, enemy, state, x, told) in new[]
            {
                ("around it", "FinalBoss", "Ready", "99.00", false), ("off it", "FinalBoss", "Ready", "98.00", true),
                ("in an attack", "FinalBoss", "FinalBossAirAttack", "99.00", true), ("another enemy", "Knight", "Ready", "99.00", true)
            })
            {
                var s = Newer();
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    screen.Add(New(48, "esp", "901", enemy, "100.00", "100.00"));
                    screen.Add(New(48.01, "est", "901", state));
                    for (int i = 0; i < 30; i++) screen.Add(New(48.02 + i * 0.1, "ene", "901", "100.00", "100.00", "31", state));
                    screen.Add(New(50, "cos", "902", Fields("cos", "ChaosLightningBurst", screen == s.Host ? "101.00" : x, "101.00")));
                }
                T.Check(Compare(s).Mismatches.Count(m => m.Text.Contains("units apart")) == (told ? 1 : 0), what);
            }
        }

        // Three in a row around the middle of each screen at the end of a round. One alone is a chest's.
        [Test]
        private static void ConfettiOfAVictoryIsInTheMiddleOfEachScreen()
        {
            foreach (bool row in new[] { true, false })
            {
                var s = Newer();
                foreach (var (screen, middle) in new[] { (s.Host, 100.0), (s.Guest, 107.0) })
                    foreach (double side in row ? new[] { 0, -2.5, 2.5 } : new[] { 0.0 }) screen.Add(New(50, "cos", "900", Fields("cos", "ConfettiEffect", Session.N(middle + side), "100.00")));
                T.Check(Compare(s).Mismatches.Any(m => m.Text.Contains("units apart")) == !row, $"in a row: {row}");
            }
        }

        // soak-versus-4p 2026-12-29_22-02-09, 1400.5 s: the guest threw them in a frame of 35 ms, right after one of 30, and both lengths were told with the next pictures.
        // The game wrote in the second one, so it is no silence. It began as the first one ended, at 542, and so ended 2 ms before its row.
        [Test]
        private static void ConfettiThrownInTheSecondOfTwoLongFramesIsStillThrownAtOnce()
        {
            foreach (bool told in new[] { true, false })
            {
                var s = Newer();
                s.Guest.RemoveAll(e => e.T > CompareTests.At(50.486) && e.T < CompareTests.At(50.579));
                s.Guest.Add(New(50.514, "feel", "-", "offDist", "0.03"));
                foreach (var e in s.Guest.Where(e => e.Kind == "feel" && e.F[0] == "frameMs")) e.F = new[] { "frameMs", "17.15" }; // 60 pictures a second
                foreach (double side in new[] { 0, -2.5, 2.5 })
                {
                    s.Host.Add(New(50.529, "cos", "900", Fields("cos", "ConfettiEffect", Session.N(100 + side), "100.00")));
                    s.Guest.Add(New(side == 0 ? 50.542 : 50.566, "cos", "900", Fields("cos", "ConfettiEffect", Session.N(107 + side), "100.00")));
                }
                if (told)
                {
                    s.Guest.Add(New(50.571, "feel", "-", "slowMs", "29.96"));
                    s.Guest.Add(New(50.579, "feel", "-", "slowMs", "35.47"));
                }
                T.Check(Compare(s).Mismatches.Any(m => m.Text.Contains("units apart")) == !told, $"told: {told}");
            }
        }

        // boss-sync-last3 2026-12-28_19-10-09, 6.8 s: an eraser leaves one behind every 0.10 to 0.15 s, by dice.
        [Test]
        private static void ATrailCountsAlongTheFlight()
        {
            foreach (var (name, x, y, told) in new[] { ("ChaosLightningBurst", "102.00", "100.10", false), ("ChaosLightningBurst", "102.00", "102.00", true), ("ChaosLightningBurst", "108.00", "100.00", true), ("Test", "102.00", "100.10", true) })
            {
                var s = Newer();
                s.Host.Add(New(50, "cos", "900", Fields("cos", name, "100.00", "100.00")));
                s.Host.Add(New(50.12, "cos", "901", Fields("cos", name, "104.00", "100.00")));
                s.Guest.Add(New(50.06, "cos", "900", Fields("cos", name, x, y)));
                T.Check(Compare(s).Mismatches.Any(m => m.Text.Contains("units apart")) == told, $"{name} at {x},{y}");
            }
        }

        // relics-duel-4 2026-12-28_23-24-10, 120.3 s: two wizards dashed through each other, each with a gust, and each screen wrote down the last wave of another one.
        [Test]
        private static void WavesOfTwoGustsAreOneAsLongAsBothScreensHaveBoth()
        {
            foreach (var (what, guestsX, guestsWave, turn, went, told) in new[] { ("as recorded", "0.00", "-3.80", "0", "180", false), ("the other gust began elsewhere", "9.00", "-3.80", "0", "180", true),
                ("a wave beside the way", "0.00", "-3.80", "90", "180", true), ("farther than a gust goes", "0.00", "-9.00", "0", "180", true), ("that gust went another way", "0.00", "-3.80", "0", "90", true) })
            {
                var s = Newer();
                foreach (var (screen, x) in new[] { (s.Host, "0.00"), (s.Guest, guestsX) })
                {
                    screen.Add(New(50, "atk", "900", "w0", "Dash", x, "0.00"));
                    screen.Add(New(50.03, "atk", "901", "w1", "Dash", "-1.20", "0.00"));
                    screen.Add(New(50.03, "turn", "a900", went, "1.00"));
                    screen.Add(New(50.06, "turn", "a901", "0", "1.00"));
                }
                s.Host.Add(New(50.2, "cos", "900", "AirWaveShockwave", "3.10", "0.00", "6.00", "180", "4-4-4-4", "Default"));
                s.Guest.Add(New(50.2, "cos", "900", "AirWaveShockwave", guestsWave, "0.00", "6.00", turn, "4-4-4-4", "Default"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("units apart")) == told, what);
            }
        }

        // relics-10 2026-12-28_19-46-49, 183.8 s: one sparkle over the wizard and two thrown round it.
        [Test]
        private static void SparklesAreThrownRoundOneAtItsPlace()
        {
            foreach (var (what, name, middle, x, told) in new[] { ("as recorded", "SparkleAura", "100.00", "98.20", false), ("no other name", "Test", "100.00", "98.20", true),
                ("farther than it throws", "SparkleAura", "100.00", "96.00", true), ("the middle elsewhere", "SparkleAura", "97.00", "98.20", true) })
            {
                var s = Newer();
                s.Host.Add(New(50, "cos", "900", Fields("cos", name, "100.00", "100.00")));
                s.Host.Add(New(50, "cos", "901", Fields("cos", name, "101.80", "100.00")));
                s.Guest.Add(New(50, "cos", "900", Fields("cos", name, middle, "100.00")));
                s.Guest.Add(New(50, "cos", "901", Fields("cos", name, x, "100.00")));
                T.Check(Compare(s).Mismatches.Any(m => m.Text.Contains("units apart")) == told, what);
            }
        }

        // Recordings from before package BYSPOT left out the second effect of a name in a tenth of a second.
        [Test]
        private static void EffectsOfAnOlderRecordingAreNotJudgedByPlace()
        {
            var s = new Session(0);
            s.Host.Add(New(50, "cos", "900", "Test", "100.00", "100.00"));
            s.Guest.Add(New(50, "cos", "900", "Test", "140.00", "100.00"));
            T.Check(!Compare(s).Mismatches.Any(m => m.Text.Contains("units apart")), "old recording");
        }

        // The own wizard's sounds have no place, and neither has a loop: they answer for one that has.
        [Test]
        private static void ASoundWithoutAPlaceAnswers()
        {
            foreach (var (what, placed, loop, told) in new[] { ("placed", "1", "0", true), ("own", "0", "0", false), ("loop", "1", "1", false) })
            {
                var s = Newer();
                s.Host.Add(New(50, "snd", "900", Fields("snd", "Test", "100.00", "100.00")));
                s.Guest.Add(New(50, "snd", "900", "Test", "0.00", "0.00", placed, loop, "0"));
                T.Check(Compare(s).Mismatches.Any(m => m.Text.Contains("units apart")) == told, what);
            }
        }

        // both-at-once 2026-12-28_18-33-46, 24.0 s: two wizards ran into one crate from two sides, and on each screen another one was there first.
        [Test]
        private static void ACrateThatTwoRanIntoFlashesAtTheOneWhoWasFirst()
        {
            foreach (var (what, name, breaks, brokenAt, own, other, told) in new[]
            {
                ("both", "HitSparkEmitter", "IcicleBreakEffect", 100.0, 101.2, 98.8, false),
                ("another effect", "Test", "IcicleBreakEffect", 100.0, 101.2, 98.8, true),
                ("nothing broke", "HitSparkEmitter", "Test2", 100.0, 101.2, 98.8, true),
                ("it broke elsewhere on the guest", "HitSparkEmitter", "IcicleBreakEffect", 100.5, 101.2, 98.8, true),
                ("the own wizard is not there", "HitSparkEmitter", "IcicleBreakEffect", 100.0, 110.0, 98.8, true),
                ("only the own one ran into it", "HitSparkEmitter", "IcicleBreakEffect", 100.0, 101.2, 90.0, true),
            })
            {
                var s = Newer();
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    screen.RemoveAll(e => e.Kind == "wiz" && e.T > Session.T0 + 49000 && e.T < Session.T0 + 51000);
                    for (int i = 0; i < 20; i++)
                    {
                        double t = 49.02 + i * 0.1;
                        screen.Add(New(t, "wiz", "1", Text(own), "100.00", "100", "Idle", "1"));
                        screen.Add(New(t, "wiz", "0", Text(other), "100.00", "100", "Idle", "1"));
                    }
                }
                s.Host.Add(New(50, "cos", "900", Fields("cos", name, "99.00", "100.00")));
                s.Guest.Add(New(50.1, "cos", "900", Fields("cos", name, "101.00", "100.00")));
                s.Host.Add(New(50, "cos", "901", Fields("cos", breaks, "100.00", "100.00")));
                s.Guest.Add(New(50.1, "cos", "901", Fields("cos", breaks, Text(brokenAt), "100.00")));
                T.Check(Compare(s).Mismatches.Any(m => m.Text.Contains(name) && m.Text.Contains("units apart")) == told, what);
            }
            static string Text(double x) => x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }

        // playthrough 2026-12-29_20-57-30, 107.0 s: the first arc broke a thing on the guest, the second one on the host.
        [Test]
        private static void TwoBlastsBeforeOneThingAreOfOneMoment()
        {
            foreach (var (what, struckX, soundAt, guestY, arcs, told) in new[]
            {
                ("as it was", "232.00", 50.03, "-290.58", 2, false), ("another thing", "232.40", 50.03, "-290.58", 2, true), ("nothing was struck on the guest", "", 50.03, "-290.58", 2, true),
                ("struck later", "232.00", 50.2, "-290.58", 2, true), ("the blast is not before it", "232.00", 50.03, "-291.20", 2, true), ("a single arc", "232.00", 50.03, "-290.58", 1, true),
            })
            {
                var s = Newer();
                s.Host.Add(New(50, "cos", "900", Fields("cos", "FireExplosion", "233.20", "-288.08")));
                s.Host.Add(New(50, "snd", "900", Fields("snd", "ImpactFire", "232.00", "-288.75")));
                foreach (var screen in new[] { s.Host, s.Guest })
                    for (int i = 0; i < arcs; i++) screen.Add(New(49.7 + i * 0.1, "prj", $"p{i}", "w0", "FireArc", "236.19", "-289.57"));
                s.Guest.Add(New(50.03, "cos", "900", Fields("cos", "FireExplosion", "232.82", guestY)));
                if (struckX != "") s.Guest.Add(New(soundAt, "snd", "900", Fields("snd", "ImpactFire", struckX, "-288.75")));
                var found = Compare(s).Mismatches.Where(m => m.Kind == "cos" && m.Text.Contains("units apart")).ToList();
                T.Check(found.Count == (told ? 1 : 0), $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // playthrough-loop 2026-12-30_14-56-02, 838.3 s: an arc goes through two enemies. The host's touched the one, the guest's the other, and their two blasts are of two touches.
        [Test]
        private static void BurstsOfAnArcAtTwoEnemiesAreOfTwoTouches()
        {
            foreach (var (what, guestStruck, by, bodyX, arcOnGuest, arcEnds, isEnd, told) in new[]
            {
                ("as it was", "e902", "w0", "215.60", true, 50.3, false, false), ("two struck in one frame", "e902", "w0", "215.60", true, 50.3, false, false), ("the same enemy on both", "e901", "w0", "215.60", true, 50.3, false, true),
                ("the guest's struck nobody", "", "w0", "215.60", true, 50.3, false, true), ("struck by another wizard", "e902", "w1", "215.60", true, 50.3, false, true),
                ("the enemy is not at the blast", "e902", "w0", "219.00", true, 50.3, false, true), ("the guest had no such arc", "e902", "w0", "215.60", false, 50.3, false, true),
                ("the arcs were over before", "e902", "w0", "215.60", true, 49.8, false, true), ("the guest's blast is where its arc ended", "e902", "w0", "215.60", true, 50.3, true, true),
            })
            {
                var s = Newer();
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    if (arcOnGuest || screen == s.Host)
                    {
                        screen.Add(New(49.7, "prj", "950", "w0", "FireArc", "212.70", "-160.90"));
                        screen.Add(New(arcEnds, "went", "p950", "221.50", "-162.70"));
                    }
                    screen.Add(New(49.5, "ene", "901", "219.90", "-164.90", "0", "Idle"));
                    screen.Add(New(49.5, "ene", "902", bodyX, "-161.90", "0", "Idle"));
                }
                s.Host.Add(New(50, "cos", "900", Fields("cos", "FireExplosion", "219.95", "-163.79")));
                s.Host.Add(New(50, "hit", "e901", "8", "0", "w0"));
                s.Guest.Add(New(50.05, "cos", "900", Fields("cos", "FireExplosion", "215.60", "-161.22")));
                if (guestStruck != "") s.Guest.Add(New(50.05, "hit", guestStruck, "8", "0", by));
                if (guestStruck == "e901" || what == "two struck in one frame") foreach (var e in s.Guest.Where(e => e.Kind == "ene" && e.Key == "901")) (e.F[0], e.F[1]) = guestStruck == "e901" ? ("215.60", "-161.90") : ("217.20", "-162.90");
                if (what == "two struck in one frame") s.Guest.Add(New(50.05, "hit", "e901", "8", "0", "w0"));
                if (isEnd) s.Guest.Add(New(50.05, "snd", "900", Fields("snd", "FireArcEnd", "215.60", "-161.22")));
                foreach (var screen in new[] { s.Host, s.Guest }) screen.ByTime();
                var found = Compare(s).Mismatches.Where(m => m.Kind == "cos" && m.Text.Contains("FireExplosion") && m.Text.Contains("units apart")).ToList();
                T.Check(found.Count == (told ? 1 : 0), $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // playthrough 2026-12-30_17-44-28, 756.7 s: two arcs of one wizard, 100 ms apart, go through the same mage. The host's burst was the second one's, the guest's the first one's.
        [Test]
        private static void BurstsOfTwoArcsAtOneEnemyAreOfTwoTouches()
        {
            foreach (var (what, guestX, guestY, guestStruckBy, firstOnHost, told) in new[]
            {
                ("as it was", "201.22", "-266.11", "w0", true, false), ("struck by another wizard", "201.22", "-266.11", "w2", true, true), ("the host had no first arc", "201.22", "-266.11", "w0", false, true),
                ("of the same arc, beside its way", "202.60", "-265.60", "w0", true, true), ("between the two", "202.35", "-265.10", "w0", true, true),
            })
            {
                var s = Newer();
                foreach (var (screen, late) in new[] { (s.Host, 0.0), (s.Guest, 0.018) })
                {
                    foreach (var (arc, began, x, y, ends, endX, endY) in new[] { ("950", 49.752, "205.54", "-267.32", 50.506, "191.74", "-267.47"), ("951", 49.852, "205.00", "-267.40", 50.441, "194.46", "-266.15") })
                    {
                        if (arc == "950" && screen == s.Host && !firstOnHost) continue;
                        screen.Add(New(began + late, "prj", arc, "w0", "FireArc", x, y));
                        screen.Add(New(ends + late, "went", "p" + arc, endX, endY));
                    }
                    screen.Add(New(49.9, "ene", "907", "202.60", "-267.70", "0", "Idle"));
                }
                s.Host.Add(New(50, "cos", "900", Fields("cos", "FireExplosion", "202.35", "-267.50")));
                s.Host.Add(New(50, "hit", "e907", "7", "0", "w0"));
                s.Guest.Add(New(50.002, "cos", "900", Fields("cos", "FireExplosion", guestX, guestY)));
                s.Guest.Add(New(50.002, "hit", "e907", "7", "0", guestStruckBy));
                foreach (var screen in new[] { s.Host, s.Guest }) screen.ByTime();
                var found = Compare(s).Mismatches.Where(m => m.Kind == "cos" && m.Text.Contains("FireExplosion") && m.Text.Contains("units apart")).ToList();
                T.Check(found.Count == (told ? 1 : 0), $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // moments-random-fight 2026-12-31_20-08-52, 110.9 s: five throws of two arcs each, a tenth of a second apart, went through one mage. The host's burst was of the third throw, the guest's of the
        // fifth, and two arcs would do for each. The signature's slow motion began after both and made the rest of the flights longer, on the host of all ten.
        [Test]
        private static void BurstsOfTwoThrowsOfTwoArcsAreOfTwoTouches()
        {
            foreach (var (what, guestAt, guestX, guestY, guestBy, throws, startX, told) in new[]
            {
                ("as it was", 50.153, "-0.96", "31.24", "w1", 5, -0.97, false), ("struck by another wizard", 50.153, "-0.96", "31.24", "w2", 5, -0.97, true),
                ("of the same throw, elsewhere", 49.956, "-3.90", "34.00", "w1", 5, -0.97, true), ("the guest threw one time less", 50.153, "-0.96", "31.24", "w1", 4, -0.97, true),
                ("the guest's began elsewhere", 50.153, "-0.96", "31.24", "w1", 5, 0.9, true), ("where no arc can have been", 50.153, "-0.96", "36.50", "w1", 5, -0.97, true),
            })
            {
                var s = Newer();
                foreach (var (screen, first, many, x) in new[] { (s.Host, 49.504, 5, -0.97), (s.Guest, 49.345, throws, startX) })
                {
                    for (int i = 0; i < many * 2; i++)
                    {
                        double began = first + i / 2 * 0.1, unslowed = began + 0.76, ends = unslowed <= 50.24 ? unslowed : unslowed + 0.68;
                        if (screen == s.Host) ends = unslowed + 0.68;
                        screen.Add(New(began, "prj", $"{950 + i}", "w1", "FireArc", N(x + i % 2 * 0.15), N(38.6)));
                        screen.Add(New(ends, "went", $"p{950 + i}", N(x + i % 2 * 0.15), N(24.83)));
                    }
                    screen.Add(New(49.4, "ene", "921", "-1.04", "32.50", "0", "Idle"));
                    screen.Add(New(screen == s.Host ? 50.218 : 50.238, "slow", "-", "1"));
                    screen.Add(New(screen == s.Host ? 51.088 : 51.108, "slow", "-", "0"));
                }
                s.Host.Add(New(50, "cos", "900", Fields("cos", "FireExplosion", "0.05", "33.33")));
                s.Host.Add(New(50, "hit", "e921", "8", "0", "w1"));
                s.Guest.Add(New(guestAt, "cos", "900", Fields("cos", "FireExplosion", guestX, guestY)));
                s.Guest.Add(New(guestAt, "hit", "e921", "8", "0", guestBy));
                foreach (var screen in new[] { s.Host, s.Guest }) screen.ByTime();
                var found = Compare(s).Mismatches.Where(m => m.Kind == "cos" && m.Text.Contains("FireExplosion") && m.Text.Contains("units apart")).ToList();
                T.Check(found.Count == (told ? 1 : 0), $"{what}: {found.Count} {string.Join(" | ", found.Select(m => m.Text))}");
            }

            static string N(double n) => n.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
        }

        // playthrough-loop 2026-12-29_21-47-35, 1992.8 s: of two wizards' arcs each ended at the earth boss on one screen and flew on to its end on the other, and those two ends were paired.
        [Test]
        private static void EndsOfTwoArcsThatMetTheBossOnOneScreenEach()
        {
            foreach (var (what, bossX, bothArcs, endsX, shot, told) in new[]
            {
                ("as it was", "4.00", true, "3.00", false, false), ("nobody to meet", "30.00", true, "3.00", false, true), ("an enemy's shot ended with each", "30.00", true, "3.00", true, false), ("a slam cracks the floor there", "30.00", true, "3.00", false, false),
                ("the guest never had the host's arc", "4.00", false, "3.00", false, true), ("the blast is not at the end of the arc", "4.00", true, "3.00", false, true), ("the host's flew on through somebody", "-0.50", true, "-1.00", false, false), ("it flew on and struck nobody", "-0.50", true, "-1.00", false, true), ("it flew on, met by a slam", "-0.50", true, "-1.00", false, false), ("it flew on, a slam far from it", "-0.50", true, "-1.00", false, true),
            })
            {
                var s = Newer();
                foreach (var (screen, whole, cut) in new[] { (s.Host, "w2", "w1"), (s.Guest, "w1", "w2") })
                {
                    string wholeX = whole == "w2" ? "0.00" : "-11.00";
                    screen.Add(New(49.25, "prj", "950", whole, "FireArc", whole == "w2" ? "5.00" : "7.00", "37.00"));
                    screen.Add(New(50, "went", "p950", wholeX, "50.00"));
                    screen.Add(New(50, "cos", "900", Fields("cos", "FireExplosion", what == "the blast is not at the end of the arc" && screen == s.Host ? "0.00" : wholeX, what == "the blast is not at the end of the arc" && screen == s.Host ? "54.00" : "50.00")));
                    if (bothArcs || screen == s.Host)
                    {
                        screen.Add(New(49.25, "prj", "951", cut, "FireArc", cut == "w2" ? "5.00" : "7.00", "37.00"));
                        screen.Add(New(49.35, "went", "p951", endsX, "39.00"));
                    }
                    if (shot)
                    {
                        screen.Add(New(49.2, "prj", "960", "e907", "RockThrow", "3.50", "41.00"));
                        screen.Add(New(49.35, "went", "p960", endsX, "39.50"));
                    }
                    if (what.Contains("flew on") && screen == s.Host)
                    {
                        screen.Find(r => r.Kind == "went" && r.Key == "p950")!.T += 300;
                        screen.Find(r => r.Kind == "went" && r.Key == "p950")!.F[1] = "55.20";
                        screen.Find(r => r.Kind == "went" && r.Key == "p950")!.F[0] = "-2.00";
                        if (what.Contains("slam")) screen.Add(New(50, "cos", "902", Fields("cos", "FloorCrackEmitter", wholeX, what.Contains("far") ? "53.00" : "51.00")));
                        if (what.StartsWith("the host")) screen.Add(New(50, "hit", "e908", "7", "0", "w2"));
                    }
                    if (what.StartsWith("a slam")) screen.Add(New(49.36, "cos", "901", Fields("cos", "FloorCrackEmitter", endsX, "39.50")));
                    screen.Add(New(49.3, "ene", "908", "-0.50", "50.50", "0", "Idle"));
                    screen.Add(New(49.3, "ene", "907", bossX, "40.00", "0", "Idle"));
                    screen.ByTime();
                }
                var found = Compare(s).Mismatches.Where(m => m.Kind == "cos" && m.Text.Contains("FireExplosion") && m.Text.Contains("units apart")).ToList();
                T.Check(found.Count == (told ? 1 : 0), $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // relics-duel-3 2026-12-29_23-07-49, 168.8 s: the host's relic hops aside after its aura has begun.
        [Test]
        private static void TheAuraOfARelicBeginsWhereItIsDropped()
        {
            foreach (var (what, kind, liesX, auraX, told) in new[]
            {
                ("as it was", "Relic", "1.40", "1.40", false), ("the relic lies elsewhere on the guest", "Relic", "-0.50", "-0.50", true), ("not at the guest's relic", "Relic", "1.40", "0.90", true),
                ("something else was dropped there", "Gold", "1.40", "1.40", true),
            })
            {
                var s = Newer();
                s.Host.Add(New(50, "cos", "900", Fields("cos", "CursedAura", "3.00", "-1.50")));
                s.Host.Add(New(50.017, "loot", "934", kind, "EnemyPlayerMoveSpeedUp", "1.40", "-1.33"));
                s.Guest.Add(New(50.02, "cos", "900", Fields("cos", "CursedAura", auraX, "-1.33")));
                s.Guest.Add(New(50.02, "loot", "934", kind, "EnemyPlayerMoveSpeedUp", liesX, "-1.33"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("CursedAura")) == told, $"{what}: {Compare(s).Mismatches.FirstOrDefault(m => m.Kind == "cos")?.Text}");
            }
        }

        // playthrough-hard 2026-12-30_14-26-02, 354.4 s: the guest's own arc was 67 ms further when the earth boss's stones came up.
        [Test]
        private static void AnOwnShotEndsWhereAStoneRisesOnEachScreen()
        {
            foreach (var (what, owner, way, stoneHere, stoneThere, risesAt, told) in new[]
            {
                ("as it was", "w1", "157", true, true, 50.2, false), ("a friend's", "w2", "157", true, true, 50.2, true), ("thrown another way", "w1", "120", true, true, 50.2, true),
                ("no stone on the guest", "w1", "157", false, true, 50.2, true), ("no stone on the host", "w1", "157", true, false, 50.2, true), ("the stones stood before", "w1", "157", true, true, 49.8, true),
            })
            {
                var s = Newer();
                foreach (var (side, thrown, x, y, turn, stone) in new[] { (s.Host, 50.0, "-3.35", "45.05", "157", stoneThere), (s.Guest, 49.933, "-5.20", "44.61", way, stoneHere) })
                {
                    side.Add(New(thrown, "prj", "900", owner, "FireArc", "0.10", "44.55"));
                    side.Add(New(thrown + 0.035, "turn", "p900", turn, "1.00", "cut"));
                    if (stone) side.Add(New(risesAt, "snd", "900", Fields("snd", "RockFormShort", "-4.29", "44.90")));
                    side.Add(New(50.21, "went", "p900", x, y));
                    side.Add(New(50.21, "cos", "900", Fields("cos", "Test", x, y)));
                    side.ByTime();
                }
                bool found = Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("Test") && m.Text.Contains("units apart"));
                T.Check(found == told, $"{what}: told should be {told}");
            }
        }

        // soak-versus-4p 2026-12-30_15-26-47, 1513.4 s: the water of Aqua Cooling lay where the own wizard had cast it before, a cast that was over on the host before its water came.
        [Test]
        private static void TheWaterOfAquaCoolingIsFetchedFromTheCastBefore()
        {
            foreach (var (what, name, cast, guestsWizard, before, guestsNow, told) in new[]
            {
                ("as it was", "WaterAuraEffect", "UseAquaCooling", "13.99", "25.88", "25.88", false), ("no cast before there", "WaterAuraEffect", "UseAquaCooling", "13.99", "", "25.88", true),
                ("the one before lay elsewhere", "WaterAuraEffect", "UseAquaCooling", "13.99", "20.00", "25.88", true), ("nobody casts it", "WaterAuraEffect", "Idle", "13.99", "25.88", "25.88", true),
                ("the wizard stands elsewhere on the guest", "WaterAuraEffect", "UseAquaCooling", "25.88", "25.88", "25.88", true), ("another effect", "WindAuraEffect", "UseAquaCooling", "13.99", "25.88", "25.88", true),
            })
                foreach (bool onHost in new[] { false, true }) // on whose screen it had to be fetched
                {
                    var s = Newer();
                    var (fetches, other) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                    if (before != "") fetches.Add(New(45, "cos", "899", Fields("cos", name, before, "-20.97")));
                    foreach (var (side, x) in new[] { (other, "13.90"), (fetches, guestsWizard) }) side.Add(New(49.95, "wiz", "3", x, "-21.45", "132", cast, "0", "Cast"));
                    other.Add(New(50, "cos", "900", Fields("cos", name, "13.90", "-21.45")));
                    fetches.Add(New(50.02, "cos", "900", Fields("cos", name, guestsNow, "-20.97")));
                    s.Host.ByTime();
                    s.Guest.ByTime();
                    var found = Compare(s).Mismatches.Where(m => m.Kind == "cos" && m.Text.Contains(name) && m.Text.Contains("units apart")).ToList();
                    T.Check(found.Count == (told ? 1 : 0), $"{what}, on the {(onHost ? "host" : "guest")}: {string.Join(" | ", found.Select(m => m.Text))}");
                }
        }

        // The same run, 315.4 s: an icicle broke on both screens, on the guest without the blast, and another arc's blast was near.
        [Test]
        private static void ABlastBeforeAnIcicleThatBrokeOnBothIsNoneAtTheWrongPlace()
        {
            foreach (var (what, breaks, told) in new[] { ("as it was", true, false), ("the guest's icicle stands", false, true) })
            {
                var s = Newer();
                foreach (var (screen, at) in new[] { (s.Host, 50.0), (s.Guest, 50.014) })
                {
                    screen.Add(New(at, "snd", "900", Fields("snd", "ImpactFire", "7.00", "46.75")));
                    if (breaks || screen == s.Host) screen.Add(New(at + 0.002, "cos", "901", Fields("cos", "IcicleBreakEffect", "7.00", "46.40")));
                }
                s.Host.Add(New(50, "cos", "900", Fields("cos", "FireExplosion", "5.87", "47.00")));
                s.Guest.Add(New(50.092, "cos", "900", Fields("cos", "FireExplosion", "3.37", "46.98")));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("FireExplosion") && m.Text.Contains("units apart")) == told, what);
            }
        }

        // stun-edge 2026-12-30_16-33-01, 41.0 s: a blow cut the guest's dash, which was three units ahead and had struck an enemy that the host's never reached.
        [Test]
        private static void TheSparksOfOneBlowBelongTogether()
        {
            foreach (var (what, body, sparkX, flash, told) in new[]
            {
                ("as it was", "4.92", "4.73", "Flash.w1", false), ("at another point of the body", "4.92", "5.60", "Flash.w1", true), ("another one was struck", "4.92", "4.73", "Flash.w0", true),
            })
            {
                var s = Newer();
                s.Host.Add(New(50, "cos", "900", Fields("cos", "HitSparkEmitter", "1.69", "1.71")));
                s.Host.Add(New(50, "cos", "901", Fields("cos", "Flash.w1", "1.84", "1.00")));
                s.Guest.Add(New(50.004, "cos", "900", Fields("cos", "HitSparkEmitter", sparkX, "1.78")));
                s.Guest.Add(New(50.004, "cos", "901", Fields("cos", flash, body, "1.00")));
                s.Guest.Add(New(50.02, "cos", "902", Fields("cos", "HitSparkEmitter", "3.40", "3.08")));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("HitSparkEmitter") && m.Text.Contains("units apart")) == told, what);
            }
        }

        // fault-lossy-5 2026-12-29_20-02-05, 73.2 s: a wizard in a tornado cast a Fire Arc 1.8 units behind the host's, and the arc flew the same way from there.
        [Test]
        private static void AShotThatBeganBesideABodyThatIsOffEndsAsFarOff()
        {
            foreach (var (what, bodyX, startX, endX, began, told) in new[]
            {
                ("as it was", "101.80", "101.80", "111.60", 50.05, false), ("ends elsewhere", "101.80", "101.80", "113.00", 50.05, true), ("to the other side", "101.80", "101.80", "108.20", 50.05, true),
                ("the body is not off", "100.00", "101.80", "111.60", 50.05, true), ("another cast", "101.80", "101.80", "111.60", 50.4, true),
            })
            {
                var s = Newer();
                foreach (var (screen, x) in new[] { (s.Host, "100.00"), (s.Guest, bodyX) })
                {
                    screen.RemoveAll(e => e.Kind == "wiz" && e.Key == "0" && e.T > Session.T0 + 49000 && e.T < Session.T0 + 52000);
                    for (int i = 0; i < 30; i++) screen.Add(New(49.02 + i * 0.1, "wiz", "0", x, "100.00", "100", "Idle", "1"));
                }
                s.Host.Add(New(50, "prj", "p1", "w0", "FireArc", "100.00", "100.00"));
                s.Guest.Add(New(began, "prj", "p1", "w0", "FireArc", startX, "100.00"));
                foreach (var (screen, x) in new[] { (s.Host, "110.00"), (s.Guest, endX) })
                {
                    screen.Add(New(50.75, "cos", "900", Fields("cos", "Test", x, "104.00")));
                    screen.Add(New(50.755, "went", "pp1", x, "104.00"));
                }
                var found = Compare(s).Mismatches.Where(m => m.Kind == "cos" && m.Text.Contains("units apart")).ToList();
                T.Check(found.Count == (told ? 1 : 0), $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // playthrough-fire 2026-12-28_15-03-34, 734.3 s: a wizard was called 56 units away in the moment in which its shield was complete.
        [Test]
        private static void WhatHangsOnABodyThatIsOffIsTheBodysMatter()
        {
            foreach (var (what, x, told) in new[] { ("at the body", "160.50", false), ("beside it on one screen only", "163.00", true), ("elsewhere", "130.00", true) })
            {
                var s = Newer();
                foreach (var (screen, leaps) in new[] { (s.Host, 50.07), (s.Guest, 49.95) })
                {
                    screen.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T > Session.T0 + 49000 && e.T < Session.T0 + 51000);
                    for (int i = 0; i < 20; i++)
                    {
                        double t = 49.02 + i * 0.1;
                        screen.Add(New(t, "wiz", "1", t < leaps ? "100.00" : "160.00", "100.00", "100", "Idle", "1"));
                    }
                }
                s.Host.Add(New(50, "snd", "900", Fields("snd", "Test", "100.50", "100.00")));
                s.Guest.Add(New(50, "snd", "900", Fields("snd", "Test", x, "100.00")));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("units apart")) == told, what);
            }
        }

        // signature-zone 2027-01-01_10-46-44, 29.3 s: put into the zone at once, and the chime was heard one picture before the copy went there.
        [Test]
        private static void ABodyThatHasNotSetOutYetIsWhereItStood()
        {
            foreach (var (what, before, soundX, soundY, hostY, told) in new[]
            {
                ("as it was", "-17.00", "25.20", "-17.00", "-22.00", false), ("beside where it stood", "-17.00", "25.60", "-17.00", "-22.00", true), ("it did not stand", "-16.00", "25.20", "-17.00", "-22.00", true),
                ("the host's was not at the body", "-17.00", "25.20", "-17.00", "-22.60", true), ("where nobody stood", "-17.00", "26.00", "-15.00", "-22.00", true),
            })
            {
                var s = Newer();
                foreach (var screen in new[] { s.Host, s.Guest }) screen.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T > Session.T0 + 49000 && e.T < Session.T0 + 51000);
                for (double t = 49.05; t < 49.9; t += 0.1)
                {
                    s.Host.Add(New(t, "wiz", "1", "25.20", "-17.00", "100", "Idle", "1"));
                    s.Guest.Add(New(t - 0.02, "wiz", "1", "25.20", t > 49.8 ? before : "-17.00", "100", "Idle", "1"));
                }
                s.Host.Add(New(49.945, "wiz", "1", "25.20", "-17.00", "100", "Idle", "1"));
                s.Guest.Add(New(49.919, "wiz", "1", "25.20", "-17.00", "100", "Idle", "1"));
                s.Guest.Add(New(50.026, "wiz", "1", "24.62", "-19.43", "100", "Idle", "1"));
                s.Guest.Add(New(50.058, "wiz", "1", "24.23", "-21.06", "100", "Idle", "1"));
                for (double t = 49.993; t < 50.95; t += 0.1) s.Host.Add(New(t, "wiz", "1", "24.00", "-22.00", "100", "Idle", "1"));
                for (double t = 50.13; t < 50.95; t += 0.1) s.Guest.Add(New(t, "wiz", "1", "24.00", "-22.00", "100", "Idle", "1"));
                s.Host.Add(New(50, "snd", "900", Fields("snd", "Test", "24.00", hostY)));
                s.Guest.Add(New(50.008, "snd", "900", Fields("snd", "Test", soundX, soundY)));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("units apart")) == told, what);
            }
        }

        // landing-cut-versus 2026-12-29_01-24-56, 40.6 s: slammed down so fast that no entry of the body says where it was struck. Its flash does.
        [Test]
        private static void ABodyThatFlashesNamesItsPlace()
        {
            foreach (var (what, flashes, y, told) in new[] { ("struck on the way", true, "103.35", false), ("no flash", false, "103.35", true), ("beside the flash", true, "106.00", true) })
            {
                var s = Newer();
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    screen.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T > Session.T0 + 49000 && e.T < Session.T0 + 51000);
                    for (int i = 0; i < 20; i++) screen.Add(New(49.02 + i * 0.1, "wiz", "1", "100.00", "108.00", "100", "Hurt", "1"));
                }
                if (flashes)
                {
                    s.Host.Add(New(50, "cos", "901", Fields("cos", "Flash.w1", "100.00", "100.00")));
                    s.Guest.Add(New(50, "cos", "901", Fields("cos", "Flash.w1", "100.00", "102.50")));
                }
                s.Host.Add(New(50, "snd", "900", Fields("snd", "Test", "100.00", "100.85")));
                s.Guest.Add(New(50, "snd", "900", Fields("snd", "Test", "100.00", y)));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("units apart")) == told, what);
            }
        }

        // Of the pillars that rise at once each screen sounds others. A sound beside every pillar, or on one that only one screen has, is told.
        [Test]
        private static void EachScreenSoundsOtherPillarsOfARow()
        {
            foreach (var (what, hosts, guests, sound, told) in new[]
            {
                ("another pillar of the row", new[] { "100.00", "102.00", "104.00" }, new[] { "100.00", "102.00", "104.00" }, "104.00", false),
                ("the host has no pillar there", new[] { "100.00", "102.00" }, new[] { "100.00", "102.00", "104.00" }, "104.00", true),
                ("the guest has none where the host's is heard", new[] { "100.00", "104.00" }, new[] { "102.00", "104.00" }, "104.00", true),
                ("it is beside all of them", new[] { "100.00", "102.00", "104.00" }, new[] { "100.00", "102.00", "104.00" }, "103.00", true),
            })
            {
                var s = Newer();
                int key = 700;
                foreach (string x in hosts) s.Host.Add(New(50, "again", (key++).ToString(), "-", "EarthBossEarthPillar", x, "100.00", "1"));
                foreach (string x in guests) s.Guest.Add(New(50, "again", (key++).ToString(), "-", "EarthBossEarthPillar", x, "100.00", "1"));
                s.Host.Add(New(50, "snd", "900", Fields("snd", "RockFormShort", "100.00", "100.00")));
                s.Guest.Add(New(50, "snd", "900", Fields("snd", "RockFormShort", sound, "100.00")));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("units apart")) == told, what);
            }
        }

        // The second call of a charged arrow comes in the first picture after its time, wherever the arrow is.
        [Test]
        private static void AChargedArrowIsHeardFurtherOnAfterALongFrame()
        {
            foreach (var (what, x, y, frame, guestsShot, told) in new[]
            {
                ("further on its way, after 91 ms", "106.00", "100.00", "91", "100.00", false),
                ("no long frame", "106.00", "100.00", "", "100.00", true),
                ("further than 91 ms explain", "109.00", "100.00", "91", "100.00", true),
                ("beside its way", "105.00", "102.50", "91", "100.00", true),
                ("shot at another place", "106.00", "100.00", "91", "97.00", true),
            })
            {
                var s = Newer();
                s.Host.Add(New(50, "snd", "900", Fields("snd", "ChargedArrowShoot", "100.00", "100.00")));
                s.Guest.Add(New(50, "snd", "900", Fields("snd", "ChargedArrowShoot", guestsShot, "100.00")));
                s.Host.Add(New(50.1, "snd", "901", Fields("snd", "ChargedArrowShoot", "102.30", "100.00")));
                s.Guest.Add(New(50.1, "snd", "901", Fields("snd", "ChargedArrowShoot", x, y)));
                if (frame != "") s.Guest.Add(New(50.1, "feel", "-", "hitchMs", frame));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains($"at ({x}, {y}) on the guest")) == told, what); // of the second call
            }
        }

        // BlizzardLoop: one sound for all chakrams, begun anew when the last has ended, wherever one flies just then. The names of open places are told, not judged.
        [Test]
        private static void NamesThatMayBeAnywhere()
        {
            foreach (var (name, told, warned) in new[] { ("BlizzardLoop", false, false), (Default["snd"].OpenPlaces[0], false, true), ("Teleport", true, false), ("IceExplode", true, false), ("Broom", true, false),
                ("ChaosFade", true, false), ("FireSpinLoop", true, false) }) // off the list since their causes are repaired (O731)
            {
                var s = Newer();
                s.Host.Add(New(50, "snd", "900", Fields("snd", name, "100.00", "100.00")));
                s.Guest.Add(New(50, "snd", "900", Fields("snd", name, "104.00", "100.00")));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Text.Contains("units apart")) == told && c.Warnings.Any(w => w.Contains("units apart")) == warned, name);
            }
        }

        // The sound of a burst, of a strike or of a shot's end is judged once, with that. Alone, or beside something else, it is told.
        [Test]
        private static void ASoundIsJudgedWithWhatItBelongsTo()
        {
            foreach (var (what, kind, hosts, guests, apart, told) in new[]
            {
                ("nothing beside it", "", "", "", 2.5, true),
                ("the same burst", "cos", "IcicleBreakEffect", "IcicleBreakEffect", 2.5, false),
                ("the burst on the host's screen only", "cos", "IcicleBreakEffect", "", 2.5, true),
                ("another burst", "cos", "IcicleBreakEffect", "FireExplosion", 2.5, true),
                ("sparks, which stand beside everything", "cos", "HitSparkEmitter", "HitSparkEmitter", 2.5, true),
                ("the same strike", "atk", "w1", "w1", 2.5, false),
                ("the strike of another wizard", "atk", "w1", "w0", 2.5, true),
                ("the end of the same shot", "went", "w1", "w1", 2.5, false),
                ("the end of the same shot too far off", "went", "w1", "w1", 3.5, true), ("the end of the same shot long after", "late", "w1", "w1", 2.5, true),
                ("the end of another wizard's shot", "went", "w1", "w0", 2.5, true)
            })
            {
                var s = Newer();
                Put(s.Host, hosts, 100.0);
                Put(s.Guest, guests, 100.0 + apart);
                bool isTold = Compare(s).Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("units apart"));
                T.Check(isTold == told, $"{what}: told {isTold}");
                if (kind == "cos") T.Check(Compare(s).Mismatches.Any(m => m.Kind == "cos"), what + ": the burst itself is still told");

                void Put(List<Ev> screen, string name, double x)
                {
                    string at = x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                    if (kind is "went" or "late" && name != "") screen.Add(New(49.5, "prj", "77", name, "ChaosBasic", "95.00", "100.00"));
                    if (name != "") screen.Add(kind == "cos" ? New(50, "cos", "901", Fields("cos", name, at, "100.00")) : kind == "atk" ? New(50, "atk", "77", name, "SummonTornado", at, "100.00") : New(kind == "late" ? 50.4 : 50, "went", "p77", at, "100.00"));
                    screen.Add(New(50, "snd", "900", Fields("snd", "Test", at, "100.00")));
                }
            }
        }

        [Test]
        private static void ACrackleOnTheWayOfTheSameShotIsJudgedWithIt()
        {
            foreach (var (what, y, owner, end, told) in new[]
            {
                ("the same shot turned a little", 102.5, "w1", 102.8, false), ("beside its way", 97.5, "w1", 102.8, true),
                ("another wizard's shot", 102.5, "w0", 102.8, true), ("it ends too far off", 102.9, "w1", 103.3, true)
            })
            {
                var s = Newer();
                Put(s.Host, "w1", 100, 100);
                Put(s.Guest, owner, y, end);
                T.Check(Apart(s) == told, $"{what}: told {Apart(s)}");

                void Put(List<Ev> screen, string of, double sound, double ends)
                {
                    screen.Add(New(49.9, "prj", "77", of, "PhantomArrow", "100.00", "100.00"));
                    screen.Add(New(50, "snd", "900", Fields("snd", "ChaosLightningCrackle", "109.00", Number(sound))));
                    screen.Add(New(50.1, "went", "p77", "110.00", Number(ends)));
                }
            }
        }

        // Two arrows of one fan and two icicles that break on both screens: the host hears the upper arrow at its icicle, the guest the lower one at its own (spells-chaos 2027-01-01_10-36-43, 67.1 s).
        [Test]
        private static void ACrackleAtAnotherArrowOfTheFanThatBrokeAnIcicle()
        {
            foreach (var (what, heardAt, owner, turned, guestsIcicle, struck, told) in new[]
            {
                ("each at its own arrow and icicle", 94.0, "w1", 0, true, true, false), ("the fan turned a little", 94.0, "w1", 7, true, true, false),
                ("heard beside every arrow", 97.0, "w1", 0, true, true, true), ("another wizard's arrows", 94.0, "w0", 0, true, true, true), ("arrows that flew another way", 94.0, "w1", 40, true, true, true),
                ("the host's icicle never broke on the guest", 94.0, "w1", 0, false, true, true), ("no icicle was struck there", 94.0, "w1", 0, true, false, true)
            })
            {
                var s = Newer();
                Put(s.Host, "w1", 0);
                Put(s.Guest, owner, turned);
                Hear(s.Host, 106, 106, true);
                Hear(s.Guest, heardAt, 94, struck);
                Break(s.Host, 50.2, 94);
                if (guestsIcicle) Break(s.Guest, 50.2, 106);
                T.Check(Apart(s) == told, $"{what}: told {Apart(s)}");
            }

            static void Put(List<Ev> screen, string of, int turned)
            {
                foreach (var (id, y, way) in new[] { ("77", 107.0, 35), ("78", 93.0, -35) })
                {
                    screen.Add(New(49.8, "prj", id, of, "PhantomArrow", "100.00", "100.00"));
                    screen.Add(New(49.84, "turn", "p" + id, (way + turned).ToString(), "1.00"));
                    screen.Add(New(50.02, "went", "p" + id, "110.00", Number(y)));
                }
            }
            static void Hear(List<Ev> screen, double y, double icicle, bool struck)
            {
                screen.Add(New(50, "snd", "900", Fields("snd", "ChaosLightningCrackle", "108.60", Number(y))));
                if (struck) screen.Add(New(50, "snd", "901", Fields("snd", "ImpactChaos", "110.00", Number(icicle + 0.25))));
                Break(screen, 50, icicle);
            }
            static void Break(List<Ev> screen, double at, double icicle) => screen.Add(New(at, "cos", icicle > 100 ? "910" : "911", Fields("cos", "IcicleBreakEffect", "110.00", Number(icicle))));
        }

        // spells-chaos 2027-01-02_06-10-53, 70.2 s, with its places and times: the host's is where its arrow met the wall, the guest's where the next arrow of the fan broke an icicle.
        [Test]
        private static void ACrackleAtTheWallAndOneAtAnIcicleOfTheSameFan()
        {
            foreach (var (what, owner, turned, marks, burstThere, icicleThere, wayOff, told) in new[]
            {
                ("each at its own arrow", "w1", 0, "both", true, true, 0.0, false),
                ("another wizard's arrows", "w0", 0, "both", true, true, 0.0, true),
                ("arrows that flew another way", "w1", 30, "both", true, true, 0.0, true),
                ("nothing at the host's place", "w1", 0, "none", true, true, 0.0, true),
                ("a burst without the spark of a wall", "w1", 0, "burst", true, true, 0.0, true),
                ("a spark without the burst of an arrow", "w1", 0, "spark", true, true, 0.0, true),
                ("the guest's arrow never burst", "w1", 0, "both", false, true, 0.0, true),
                ("the guest's icicle never broke on the host", "w1", 0, "both", true, false, 0.0, true),
                ("a wall at which none of the arrows ended", "w1", 0, "both", true, true, 3.0, true)
            })
            {
                var s = Newer();
                Arrow(s.Host, "126", "w1", 49.711, 39.39, 162, 50.025, -11.47, 43.06 + wayOff);
                Arrow(s.Host, "127", "w1", 49.711, 39.39, 177, 50.008, -11.23, 39.94);
                Arrow(s.Guest, "126", owner, 49.659, 39.35, 171 + turned, 49.961, -11.10, 41.16);
                Arrow(s.Guest, "127", owner, 49.659, 39.35, -174 + turned, 49.961, -11.19, 38.23);
                Put(s.Host, 50.023, "snd", "1747", "ChaosLightningCrackle", -11.85, 43.18);
                if (marks is "both" or "spark") Put(s.Host, 50.023, "cos", "1128", "HitSparkEmitter", -11.85, 43.18);
                if (marks is "both" or "burst") Put(s.Host, 50.023, "cos", "1129", "ChaosLightningBurst", -11.85, 43.18);
                if (icicleThere) Put(s.Host, 50.095, "cos", "1148", "IcicleBreakEffect", -11, 40);
                Put(s.Guest, 49.905, "snd", "1636", "ChaosLightningCrackle", -9.60, 38.39);
                Put(s.Guest, 49.905, "snd", "1637", "ImpactChaos", -11, 38.75);
                Put(s.Guest, 49.906, "cos", "1104", "IcicleBreakEffect", -11, 40);
                Put(s.Guest, 49.906, "cos", "1105", "IcicleBreakEffect", -11, 38.40);
                if (icicleThere) Put(s.Host, 50.095, "cos", "1149", "IcicleBreakEffect", -11, 38.40);
                if (burstThere) Put(s.Guest, 49.955, "cos", "1129", "ChaosLightningBurst", -11.89, 41.29);
                foreach (var screen in new[] { s.Host, s.Guest }) screen.ByTime();
                bool says = Compare(s).Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("ChaosLightningCrackle") && m.Text.Contains("units apart"));
                T.Check(says == told, $"{what}: told {says}");
            }

            static void Arrow(List<Ev> screen, string id, string of, double at, double y, int way, double endAt, double endX, double endY)
            {
                screen.Add(New(at, "prj", id, of, "PhantomArrow", "-0.04", Number(y)));
                screen.Add(New(at + 0.031, "turn", "p" + id, way.ToString(), "1.00"));
                screen.Add(New(endAt, "went", "p" + id, Number(endX), Number(endY)));
            }
            static void Put(List<Ev> screen, double at, string kind, string id, string name, double x, double y) => screen.Add(New(at, kind, id, Fields(kind, name, Number(x), Number(y))));
        }

        // spells-chaos 2027-01-01_11-06-55, 69.5 s: a fan turned by some degrees ends at the wall beside the host's.
        [Test]
        private static void ASparkWhereTheSameArrowEndedLiesWithItsWay()
        {
            foreach (var (what, name, owner, from, turned, sparkY, endsLater, told) in new[]
            {
                ("the fan turned a little", "PhantomArrow", "w1", 100.0, 9, 102.0, 0.0, false), ("further than a shot may", "PhantomArrow", "w1", 100.0, 16, 102.0, 0.0, true),
                ("another wizard's", "PhantomArrow", "w0", 100.0, 9, 102.0, 0.0, true), ("another shot", "FireArc", "w1", 100.0, 9, 102.0, 0.0, true), ("set out elsewhere", "PhantomArrow", "w1", 102.0, 9, 102.0, 0.0, true),
                ("not where the arrow ended", "PhantomArrow", "w1", 100.0, 9, 101.6, -2.0, true), ("the arrow ended later", "PhantomArrow", "w1", 100.0, 9, 102.0, 0.1, true), ("not on the way of its arrow", "PhantomArrow", "w1", 100.0, 9, 103.2, 1.2, true)
            })
            {
                var s = Newer();
                Put(s.Host, "w1", "PhantomArrow", 100, 0, 100, 50.0, 100);
                Put(s.Guest, owner, name, from, turned, endsLater is 0.1 ? 102 : 102 + endsLater, endsLater is 0.1 ? 50.1 : 50.0, sparkY);
                bool says = Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("units apart"));
                T.Check(says == told, $"{what}: told {says}");
            }

            static void Put(List<Ev> screen, string of, string name, double y, int way, double endY, double endT, double sparkY)
            {
                screen.Add(New(49.8, "prj", "77", of, name, "97.00", Number(y)));
                screen.Add(New(49.84, "turn", "p77", way.ToString(), "1.00"));
                screen.Add(New(endT, "went", "p77", "109.10", Number(endY)));
                screen.Add(New(50, "cos", "900", Fields("cos", "HitSparkEmitter", "110.00", Number(sparkY))));
            }
        }

        [Test]
        private static void AnEnemyThatDiesInItsLeapIsHeardOnItsWay()
        {
            foreach (var (what, x, y, enemy, told) in new[]
            {
                ("on the way that the host's took", 97.5, 100.0, "3", false), ("beside that way", 97.5, 102.5, "3", true), ("ahead of the host's", 102.5, 100.0, "3", true), ("another enemy", 97.5, 100.0, "4", true)
            })
            {
                var s = Newer();
                foreach (var (at, to) in new[] { (49.8, 96.0), (49.9, 98.0), (50.0, 100.0) }) s.Host.Add(New(at, "ene", "3", Number(to), "100.00", "0", "Leap", "1", "Leap"));
                s.Host.Add(New(50, "est", "3", "Dead"));
                s.Host.Add(New(50.08, "snd", "900", Fields("snd", "EnemyDead0", "100.00", "100.00")));
                s.Guest.Add(New(50, "ene", enemy, Number(x), Number(y), "0", "Leap", "1", "Leap"));
                s.Guest.Add(New(50, "est", enemy, "Dead"));
                s.Guest.Add(New(50, "snd", "900", Fields("snd", "EnemyDead5", Number(x), Number(y))));
                bool isTold = Compare(s).Mismatches.Any(m => m.Kind is "snd" or "ene" && m.Text.Contains("units")); // a body that is off itself is told in place of its cry (BesideABodyThatIsOff)
                T.Check(isTold == told, $"{what}: told {isTold}");
            }
        }

        private static bool Apart(Session s) => Compare(s).Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("units apart"));
        private static string Number(double x) => x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

        [Test]
        private static void AWizardThatIsCalledIsHeardOnItsWay()
        {
            foreach (var (what, x, y, state, told) in new[]
            {
                ("on the way of the host's", 110.0, 100.0, "TeleToLoc", false), ("beside that way", 110.0, 103.0, "TeleToLoc", true),
                ("behind it", 95.0, 100.0, "TeleToLoc", true), ("in another state on the guest", 110.0, 100.0, "Idle", true)
            })
            {
                var s = Newer();
                s.Host.Add(New(50, "wst", "2", "TeleToLoc", "-"));
                s.Host.Add(New(50, "snd", "900", Fields("snd", "FallRecover", "100.00", "100.00")));
                foreach (var (at, to) in new[] { (50.02, 108.0), (50.04, 120.0), (50.06, 140.0) }) s.Host.Add(New(at, "wiz", "2", to.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), "100.00", "500", "TeleToLoc", "2", "HurtDown"));
                s.Guest.Add(New(50, "wst", "2", state, "-"));
                s.Guest.Add(New(50, "snd", "900", Fields("snd", "FallRecover", x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), y.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))));
                bool isTold = Compare(s).Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("units apart"));
                T.Check(isTold == told, $"{what}: told {isTold}");
            }
        }

        [Test]
        private static void AScenarioThatPutsThingsApartIsWarnedOnly()
        {
            foreach (var (scenario, kind, told) in new[] { ("rebound", "snd", false), ("rebound", "prj", false), ("rebound", "cos", true), ("fault-wan-100", "snd", false), ("versus-match", "snd", true), ("playthrough", "prj", true) })
            {
                var s = Newer();
                s.Scenario = scenario;
                s.Host.Add(New(50, kind, "900", Fields(kind, "Test", "100.00", "100.00")));
                s.Guest.Add(New(50, kind, "900", Fields(kind, "Test", "104.00", "100.00")));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Text.Contains("units apart")) == told && c.Warnings.Any(w => w.Contains("units apart")) != told, $"{scenario} {kind}");
            }
        }

        [Test]
        private static void HowAnEffectLookedIsJudged()
        {
            foreach (var (what, field, value, told) in new[]
            {
                ("the same", 3, "1.00", false), ("a little larger", 3, "1.05", false), ("twice as large", 3, "2.00", true), ("turned a little", 4, "80", false),
                ("turned", 4, "-90", true), ("another colour", 5, "4-0-0-4", true), ("behind", 6, "Floor", true),
            })
            {
                var s = Newer();
                s.Host.Add(New(50, "cos", "900", Fields("cos", "Test", "100.00", "100.00")));
                var there = Fields("cos", "Test", "100.00", "100.00");
                there[field] = value;
                s.Guest.Add(New(50, "cos", "900", there));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Text.Contains("effect Test at (100.00, 100.00) had the")) == told, what);
            }
            // Not surely the same one, or a side that the game rolls.
            foreach (var (what, name, kind, at, judged) in new[]
            {
                ("alone", "Test", "", 50.0, true), ("the turn is rolled", "ChaosPortal", "", 50.0, false), ("the flash of a body", "Flash.e4", "", 50.0, false), ("another beside it", "Test", "cos", 50.4, false),
                ("one left out beside it", "Test", "hid", 50.4, false), ("another one later", "Test", "cos", 50.9, true),
            })
            {
                var s = Newer();
                s.Host.Add(New(50, "cos", "900", Fields("cos", name, "100.00", "100.00")));
                var there = Fields("cos", name, "100.00", "100.00");
                there[4] = "-90";
                s.Guest.Add(New(50, "cos", "900", there));
                if (kind != "") foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(at, kind, "901", Fields("cos", name, "100.00", "100.00")));
                T.Check(Compare(s).Mismatches.Any(m => m.Text.Contains("had the turn")) == judged, what);
            }
        }

        // throws-land 2026-12-30_07-29-49, 59.4 to 60.1 s: a boulder that drills every 0.2 s as it flies, on the guest 75 ms behind.
        [Test]
        private static void ABoulderMayDrillElsewhereOnItsWay()
        {
            foreach (var (what, sound, beside, on, told) in new[]
            {
                ("as it was", "DrillLoop", 0.0, 0.0, false), ("a little beside its way", "DrillLoop", 1.0, 0.0, false), ("far beside its way", "DrillLoop", 2.0, 0.0, true),
                ("further than it ever flew", "DrillLoop", 0.0, 20.0, true), ("a sound that is no trail", "RockFormTest", 0.0, 0.0, true),
            })
            {
                var s = Newer();
                foreach (var (t, y) in new[] { (49.794, 99.9), (50.0, 101.3), (50.206, 105.5), (50.405, 109.5), (50.62, 113.7) }) s.Host.Add(New(t, "snd", "900", sound, "100.00", Text(y), "1", "0", "0", "-1.00", "0.87"));
                foreach (var (t, y) in new[] { (49.996, 99.9), (50.204, 103.9), (50.401, 107.9), (50.601, 111.9) })
                    s.Guest.Add(New(t, "snd", "900", sound, Text(100 + beside), Text(y + on), "1", "0", "0", "-1.00", "0.87"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("units apart")) == told, what);
            }

            static string Text(double number) => number.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }

        // playthrough 2026-12-29_20-57-30, 375.7 s: the bars fell on the guest as the arc was there, and on the host before it came.
        [Test]
        private static void AnArcMayEndAtBarsThatHadFallenOnTheHost()
        {
            foreach (var (what, hostsBars, guestsBars, barsX, told) in new[]
            {
                ("as it was", 49.87, 49.905, "234.00", false), ("on the third player's screen", 49.87, 49.946, "234.00", false), ("they still stood on the host", 0.0, 49.905, "234.00", true),
                ("they fell there as its arc ended", 50.0, 49.905, "234.00", true), ("other bars", 49.87, 49.905, "238.00", true), ("they had fallen on the guest too", 49.80, 49.85, "234.00", true),
            })
            {
                var s = Newer();
                if (hostsBars > 0) s.Host.Add(New(hostsBars, "cos", "901", Fields("cos", "MetalDebrisEmitter", barsX, "-263.00")));
                s.Host.Add(New(50, "cos", "900", Fields("cos", "FireExplosion", "232.34", "-263.76")));
                s.Guest.Add(New(guestsBars, "cos", "901", Fields("cos", "MetalDebrisEmitter", "234.00", "-263.00")));
                s.Guest.Add(New(49.905, "cos", "900", Fields("cos", "FireExplosion", "234.11", "-262.56")));
                s.Host.ByTime();
                s.Guest.ByTime();
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("FireExplosion") && m.Text.Contains("units apart")) == told, what);
            }
        }

        // relics-duel-11 2026-12-30_12-44-25, 185.3 s: the guest's own dash began 39 ms before the host's copy of it, and each wizard was struck by the other's dash.
        [Test]
        private static void TwoWizardsWhoDashThroughEachOtherAreStruckElsewhere()
        {
            foreach (var (what, ownX, ownBegan, hostsState, told) in new[]
            {
                ("as it was", "98.57", 49.946, "Dash", false), ("further than it dashes in that time", "96.57", 49.946, "Dash", true),
                ("the own dash was not ahead", "98.57", 49.99, "Dash", true), ("the other one only stood there", "98.57", 49.946, "Idle", true),
            })
            {
                var s = Newer();
                void Struck(List<Ev> game, double t, string slot, string x)
                {
                    game.Add(New(t, "snd", "90" + slot, "ImpactAir", x, "99.35", "1", "0", "0", "-1.00", "1.00"));
                    game.Add(New(t, "cos", "91" + slot, Fields("cos", "Flash.w" + slot, x, "98.50")));
                }
                foreach (var game in new[] { s.Host, s.Guest }) game.RemoveAll(e => e.Kind == "wst" && Math.Abs(e.T - Session.T0 - 50000) <= 1000); // what they did besides
                s.Host.Add(New(49.93, "wst", "0", hostsState, "Dash"));
                s.Host.Add(New(49.985, "wst", "1", "Dash", "Dash"));
                Struck(s.Host, 50, "1", "100.90");
                Struck(s.Host, 50, "0", "102.88");
                s.Guest.Add(New(49.945, "wst", "0", hostsState, "Dash"));
                s.Guest.Add(New(ownBegan, "wst", "1", "Dash", "Dash"));
                Struck(s.Guest, 49.992, "0", "100.94");
                Struck(s.Guest, 50.014, "1", ownX);
                foreach (string slot in new[] { "0", "1" })
                {
                    s.Host.Add(New(50, "wst", slot, "Hurt", "-"));
                    s.Guest.Add(New(50.014, "wst", slot, "Hurt", "-"));
                }
                s.Host.ByTime();
                s.Guest.ByTime();
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("ImpactAir") && m.Text.Contains("units apart")) == told, what);
            }
        }
    }
}

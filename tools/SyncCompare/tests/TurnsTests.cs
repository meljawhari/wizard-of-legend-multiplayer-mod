using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // Which way shots, strikes and warnings are turned, and how large they are (Turns.cs).
    internal static class TurnsTests
    {
        private static readonly Dictionary<string, Rule> Default = Rules.Load();

        private static Ev New(double t, string kind, string key, params string[] f) =>
            new Ev { T = Session.T0 + (long)(t * 1000), Kind = kind, Key = key, F = f };

        // As the recorder writes it: a shot says its colour and layer behind its place. An arrow's way stands at the same two places of an atk, and was looked for in
        // both kinds: five runs of 654 had no comparison at all (boss-sync-last1 2026-12-28_19-57-28).
        private static Ev Thing(double t, string kind, string key, string whose, string name) =>
            kind == "prj" ? New(t, kind, key, whose, name, "1.00", "2.00", "4-4-4-4", "Air") : New(t, kind, key, whose, name, "1.00", "2.00");

        private static Comparer Compare(Session s) => new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Default, null);

        // One thing on both screens, at 50 s; each side says its turn and its size.
        private static Comparer One(string kind, string name, string[]? host, string[]? guest)
        {
            var s = new Session();
            foreach (var (side, says, at) in new[] { (s.Host, host, 50.0), (s.Guest, guest, 50.09) })
            {
                side.Add(Thing(at, kind, "9000", kind == "warn" ? "-" : "w0", name));
                if (says != null) side.Add(New(at + 0.03, "turn", kind[0] + "9000", says));
            }
            return Compare(s);
        }

        [Test]
        private static void WhatIsTurnedOrLargeOnlyOnOneScreenIsCaught()
        {
            foreach (string kind in new[] { "prj", "atk", "warn" })
                foreach (var (what, host, guest, says) in new (string, string[]?, string[]?, string)[]
                {
                    ("the same", new[] { "90", "1.00" }, new[] { "90", "1.00" }, ""),
                    ("a little off", new[] { "90", "1.00" }, new[] { "104", "1.08" }, ""),
                    ("the small one of a Chaos Ward's two sizes", new[] { "90", "1.00" }, new[] { "90", "0.75" }, "was 1.00 large on the host, 0.75 on the guest"),
                    ("across the turn of the circle", new[] { "178", "1.00" }, new[] { "-176", "1.00" }, ""),
                    ("to another side", new[] { "90", "1.00" }, new[] { "60", "1.00" }, "30 degrees another way"),
                    ("the other way round", new[] { "0", "1.00" }, new[] { "180", "1.00" }, "180 degrees another way"),
                    ("half as large", new[] { "90", "2.00" }, new[] { "90", "1.00" }, "was 2.00 large on the host, 1.00 on the guest"),
                    ("it turns by itself on one screen", new[] { "-", "1.00" }, new[] { "60", "1.00" }, ""),
                    ("it grows by itself on one screen", new[] { "90", "1.00" }, new[] { "90", "-" }, ""),
                    ("it was over at once on one screen", new[] { "90", "1.00" }, null, ""),
                    ("an older recording", null, null, ""),
                })
                {
                    var c = One(kind, "Thing", host, guest);
                    var found = c.Mismatches;
                    T.Check(says == "" ? found.Count == 0 : found.Count == 1 && found[0].Kind == kind && found[0].Text.Contains(says),
                        $"{kind}, {what}: {string.Join(" | ", found.Select(m => m.Text))}");
                }
        }

        // spells-lightning 2026-12-30_16-01-41, 253.3 s: the lightning of a Current Burst begins at 6.69, 38.90, and the enemy that it aims at flies over that place to the left.
        [Test]
        private static void TheStreamOfACurrentBurstAimsAtOneThatFliesOverItsBeginning()
        {
            foreach (var (what, there, here, x, y, speed, skill, clean) in new[]
            {
                ("as recorded", "64", "2", 8.27, 38.96, 10.0, "UseCurrentBurst", true), ("the guest's strikes beside its enemy", "64", "40", 8.27, 38.96, 10.0, "UseCurrentBurst", false),
                ("the enemy never was there on the host", "64", "2", 8.27, 38.96, 0.0, "UseCurrentBurst", false), ("another arcana", "64", "2", 8.27, 38.96, 10.0, "UseShockNova", false),
            })
            {
                var s = new Session(0);
                foreach (var (side, itsX, itsY, at, way) in new[] { (s.Host, 6.71, 38.94, 50.0, there), (s.Guest, x, y, 49.9, here) })
                {
                    for (int i = -40; i <= 40; i++) side.Add(New(at + 0.01 + i * 0.05, "ene", "901", Session.N(itsX - Math.Clamp(i, -3, 0) * 0.05 * speed), Session.N(itsY - 1), "150", "Hurt", "3", "Hurt"));
                    side.Add(New(at, "atk", "9000", "w0", skill, "6.69", "38.90"));
                    side.Add(New(at + 0.016, "cos", "9100", "LightningLine", Session.N(itsX), Session.N(itsY), "-", "-", "-", "-"));
                    side.Add(New(at + 0.035, "turn", "a9000", way, "1.00"));
                    foreach (var e in side.Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                    var sorted = side.OrderBy(e => e.T).ToList();
                    side.Clear();
                    side.AddRange(sorted);
                }
                var found = Compare(s).Mismatches.Where(m => m.Kind == "atk").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // spells-lightning 2027-01-02_09-10-07, 107.3 s: an enemy is struck to and fro beside the ball, and the recorder left out the lines of both streams, as others had just ended close by.
        [Test]
        private static void TheStreamOfACurrentBurstAimsAtAnEnemyAlsoWhereItsLineWasLeftOut()
        {
            var hosts = new[] { (-0.149, -4.99, 37.98), (-0.098, -5.68, 37.91), (-0.050, -5.90, 37.88), (0.017, -5.19, 37.97), (0.050, -4.99, 37.90), (0.115, -5.66, 37.73) };
            var guests = new[] { (-0.148, -4.81, 38.00), (-0.050, -5.81, 37.89), (-0.017, -5.81, 37.89), (0.050, -5.20, 37.97), (0.098, -5.16, 37.80) };
            var never = new[] { (-0.149, -5.28, 37.96), (0.115, -5.28, 37.96) };
            foreach (var (what, way, there, hostX, hostY, here, guestX, guestY, skill, clean) in new[]
            {
                ("as recorded", hosts, "145", -5.28, 38.96, "179", -5.70, 38.91, "UseCurrentBurst", true),
                ("the guest's points past the end of its line", hosts, "145", -5.28, 38.96, "-160", -5.70, 38.91, "UseCurrentBurst", false),
                ("the host's does", hosts, "120", -5.28, 38.96, "179", -5.70, 38.91, "UseCurrentBurst", false),
                ("the guest's line ends beside the enemy", hosts, "145", -5.28, 38.96, "179", -6.90, 38.93, "UseCurrentBurst", false),
                ("the host's enemy never was there", never, "145", -5.28, 38.96, "179", -6.10, 38.91, "UseCurrentBurst", false),
                ("another arcana", hosts, "145", -5.28, 38.96, "179", -5.70, 38.91, "UseShockNova", false),
            })
            {
                var s = new Session(0);
                foreach (var (side, at, places, turn, x, y) in new[] { (s.Host, 50.0, way, there, hostX, hostY), (s.Guest, 50.019, guests, here, guestX, guestY) })
                {
                    foreach (var (after, itsX, itsY) in places) side.Add(New(at + after, "ene", "901", Session.N(itsX), Session.N(itsY), "127", "Hurt", "1", "Hurt"));
                    side.Add(New(at, "atk", "9000", "w0", skill, "-5.19", "38.90"));
                    side.Add(New(at + 0.015, "hid", "-", "LightningLine", Session.N(x), Session.N(y)));
                    side.Add(New(at + 0.034, "turn", "a9000", turn, "1.00"));
                    side.ByTime();
                }
                var found = Compare(s).Mismatches.Where(m => m.Kind == "atk").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // moments-random-versus 2027-01-01_17-06-38, 151.7 s: a stream of Current Burst begins at 20.58, -16.93, and the wizard whom it strikes is dragged down at 18.8.
        [Test]
        private static void TheStreamOfACurrentBurstAimsAtAWizardThatIsDraggedAlong()
        {
            foreach (var (what, there, here, hostEndY, guestEndY, speed, skill, clean) in new[]
            {
                ("as recorded", "149", "125", -15.82, -14.52, 14.0, "UseCurrentBurst", true), ("the guest's points past the end of its line", "149", "100", -15.82, -14.52, 14.0, "UseCurrentBurst", false),
                ("the host's had never been there", "149", "125", -15.82, -14.52, 0.0, "UseCurrentBurst", false), ("another arcana", "149", "125", -15.82, -14.52, 14.0, "UseShockNova", false),
                ("the guest's line ends beside him", "149", "125", -15.82, -13.52, 14.0, "UseCurrentBurst", false),
            })
            {
                var s = new Session(0);
                foreach (var (side, endY, feetY, at, way) in new[] { (s.Host, hostEndY, -16.67, 50.055, there), (s.Guest, guestEndY, -15.37, 50.0, here) })
                {
                    side.RemoveAll(r => r.Kind == "wiz" && r.Key == "1");
                    for (int i = -40; i <= 40; i++) side.Add(New(at + 0.016 + i * 0.1, "wiz", "1", "18.80", Session.N(feetY - Math.Clamp(i, -3, 0) * 0.1 * speed), "379", "Hurt", "2"));
                    side.Add(New(at, "atk", "9000", "w0", skill, "20.58", "-16.93"));
                    side.Add(New(at + 0.016, "cos", "9100", "LightningLine", "18.80", Session.N(endY), "-", "-", "-", "-"));
                    side.Add(New(at + 0.035, "turn", "a9000", way, "1.00"));
                    foreach (var e in side.Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                    var sorted = side.OrderBy(e => e.T).ToList();
                    side.Clear();
                    side.AddRange(sorted);
                }
                var found = Compare(s).Mismatches.Where(m => m.Kind == "atk").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // moments-1 2027-01-01_23-47-40, 349.8 s: the last line of a Thunder Anchor at 0.00, 48.25, as the test put its wizard from 0.00, 38.50 to 4.00, 38.00; and soak-versus-4p 2026-12-30_15-26-47, 234.3 s.
        [Test]
        private static void TheLineOfAThunderAnchorGoesToItsWizardWhereEachScreenShowsHim()
        {
            var put = new[] { (-0.3, 0.0, 38.5), (-0.09, 0.0, 38.5), (-0.05, 4.0, 38.0), (0.3, 4.0, 38.0) };
            var glides = new[] { (-0.3, 0.0, 38.5), (-0.066, 0.0, 38.5), (0.002, 1.59, 38.3), (0.034, 4.0, 38.0), (0.3, 4.0, 38.0) };
            var stays = new[] { (-0.3, 4.0, 38.0), (0.3, 4.0, 38.0) };
            var thrown = new[] { (-0.3, 39.75, -31.87), (0.036, 39.75, -31.87), (0.053, 39.74, -31.09), (0.136, 39.74, -31.67), (0.3, 39.74, -31.67) };
            var thrownHere = new[] { (-0.3, 39.75, -31.87), (-0.057, 39.75, -31.87), (-0.046, 39.74, -31.38), (0.3, 39.74, -31.38) };
            foreach (var (what, skill, whose, atX, atY, guestAtX, hostWay, guestWay, there, endX, endY, here, guestX, guestY, clean) in new[]
            {
                ("as recorded", "UseThunderAnchor", "w1", 0.0, 48.25, 0.0, put, glides, "-67", 4.0, 38.85, "-83", 1.19, 39.20, true),
                ("the recorder left both lines out", "UseThunderAnchor", "w1", 0.0, 48.25, 0.0, put, glides, "-67", 4.0, 38.85, "-83", 1.19, 39.20, true),
                ("half a unit away, as he is thrown", "UseThunderAnchor", "w1", 39.25, -30.87, 39.25, thrown, thrownHere, "-17", 39.75, -31.02, "34", 39.74, -30.54, true),
                ("the guest's stroke goes past its line", "UseThunderAnchor", "w1", 0.0, 48.25, 0.0, put, glides, "-67", 4.0, 38.85, "-95", 1.19, 39.20, false),
                ("the host's does", "UseThunderAnchor", "w1", 0.0, 48.25, 0.0, put, glides, "-60", 4.0, 38.85, "-83", 1.19, 39.20, false),
                ("the guest's line ends beside him", "UseThunderAnchor", "w1", 0.0, 48.25, 0.0, put, glides, "-67", 4.0, 38.85, "-95", -0.80, 39.20, false),
                ("the host's never was there", "UseThunderAnchor", "w1", 0.0, 48.25, 0.0, stays, glides, "-67", 4.0, 38.85, "-83", 1.19, 39.20, false),
                ("the anchor stands elsewhere", "UseThunderAnchor", "w1", 0.0, 48.25, 0.5, put, glides, "-67", 4.0, 38.85, "-86", 1.19, 39.20, false),
                ("another arcana", "UseShockNova", "w1", 0.0, 48.25, 0.0, put, glides, "-67", 4.0, 38.85, "-83", 1.19, 39.20, false),
                ("another wizard's anchor", "UseThunderAnchor", "w0", 0.0, 48.25, 0.0, put, glides, "-67", 4.0, 38.85, "-83", 1.19, 39.20, false),
            })
            {
                var s = new Session(0);
                foreach (var (side, way, x, turn, lineX, lineY) in new[] { (s.Host, hostWay, atX, there, endX, endY), (s.Guest, guestWay, guestAtX, here, guestX, guestY) })
                {
                    side.RemoveAll(r => r.Kind == "wiz" && r.Key == "1");
                    for (int i = 0; i < way.Length; i++)
                    {
                        var (at, atHisX, atHisY) = way[i];
                        // A look every 0.1 s, as the recorder's, until the next place.
                        for (double t = at; t < (i + 1 < way.Length ? way[i + 1].Item1 : at + 0.01) - 0.001; t += 0.1)
                            side.Add(New(50 + t, "wiz", "1", Session.N(atHisX), Session.N(atHisY), "500", "Idle", "0", "IdleUp"));
                    }
                    side.Add(New(50, "atk", "9000", whose, skill, Session.N(x), Session.N(atY)));
                    side.Add(what.StartsWith("the recorder left") ? New(50.001, "hid", "-", "LightningLine", Session.N(lineX), Session.N(lineY))
                        : New(50.001, "cos", "9100", "LightningLine", Session.N(lineX), Session.N(lineY), "-", "-", "-", "-"));
                    side.Add(New(50.035, "turn", "a9000", turn, "1.00"));
                    foreach (var e in side.Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                    var sorted = side.OrderBy(e => e.T).ToList();
                    side.Clear();
                    side.AddRange(sorted);
                }
                var found = Compare(s).Mismatches.Where(m => m.Kind == "atk").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // The same run, 320.9 s, and spells-fire 2027-01-01_16-26-20, 103.3 s: where a homing missile set off, by its sound, and where the one stood at whom it went.
        [Test]
        private static void AHomingMissileSetsOffAtOneCloseByWhereEachScreenShowsHim()
        {
            foreach (var (what, who, fromX, fromY, guestX, guestY, atX, atY, guestAtX, there, here, shot, clean) in new[]
            {
                ("as recorded", "w1", 23.78, -11.63, 23.90, -12.06, 24.88, -12.38, 24.86, "5", "29", "HomingMissile", true),
                ("0.2 units away", "e901", -4.27, 39.08, -4.29, 39.15, -4.45, 38.00, -4.45, "-156", "-137", "HomingMissile", true),
                ("the guest's points past him", "w1", 23.78, -11.63, 23.90, -12.06, 24.88, -12.38, 24.86, "5", "45", "HomingMissile", false),
                ("the host's points past him", "w1", 23.78, -11.63, 23.90, -12.06, 24.88, -12.38, 24.86, "-10", "29", "HomingMissile", false),
                ("it set off much too far from the host's", "w1", 23.78, -11.63, 24.88, -13.00, 24.88, -12.38, 24.88, "5", "90", "HomingMissile", false),
                ("he is far away", "w1", 23.78, -11.63, 23.90, -12.06, 30.88, -12.38, 30.86, "1", "29", "HomingMissile", false),
                ("another shot", "w1", 23.78, -11.63, 23.90, -12.06, 24.88, -12.38, 24.86, "5", "29", "Fireball", false),
            })
            {
                var s = new Session(0);
                foreach (var (side, x, y, itsX, way) in new[] { (s.Host, fromX, fromY, atX, there), (s.Guest, guestX, guestY, guestAtX, here) })
                {
                    side.RemoveAll(r => r.Kind == "wiz" && r.Key == "1");
                    for (int i = -40; i <= 40; i++)
                        side.Add(who[0] == 'w' ? New(50 + i * 0.1, "wiz", "1", Session.N(itsX), Session.N(atY), "450", "Hurt", "2") : New(50 + i * 0.1, "ene", "901", Session.N(itsX), Session.N(atY), "150", "Hurt", "3", "Hurt"));
                    side.Add(New(49.7, "prj", "9000", "w0", shot, "22.00", "-12.00"));
                    side.Add(New(50, "snd", "9200", "HomingMissile", Session.N(x), Session.N(y), "1", "0", "0", "-1.00", "1.00"));
                    side.Add(New(50.018, "turn", "p9000", way, "1.00", "cut"));
                    var sorted = side.OrderBy(e => e.T).ToList();
                    side.Clear();
                    side.AddRange(sorted);
                }
                var found = Compare(s).Mismatches.Where(m => m.Kind == "prj").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // spells-fire 2027-01-01_19-27-02, 32.4 s: ten set off in one picture, and the sound of this one is not in the recording.
        [Test]
        private static void AMissileWithoutASoundSetsOffFromItsCircle()
        {
            foreach (var (what, there, here, atX, guestAtX, cut, clean) in new[]
            {
                ("as recorded", "144", "161", -4.42, -4.41, true, true), ("the guest's went far past him", "144", "-60", -4.42, -4.41, true, false),
                ("he stands across the circle, and it went another way", "144", "161", -6.42, -6.41, true, false), ("nobody was met", "144", "161", -4.42, -4.41, false, false),
                ("he is out of the circle", "0", "20", -2.50, -2.49, true, false),
            })
            {
                var s = new Session(0);
                foreach (var (side, itsX, way) in new[] { (s.Host, atX, there), (s.Guest, guestAtX, here) })
                {
                    side.RemoveAll(r => r.Kind == "wiz" && r.Key == "0");
                    for (int i = -40; i <= 40; i++)
                    {
                        side.Add(New(50 + i * 0.1, "wiz", "0", "-6.25", "38.00", "450", "Idle", "2"));
                        side.Add(New(50 + i * 0.1, "ene", "901", Session.N(itsX), "38.00", "150", "Hurt", "3", "Hurt"));
                    }
                    side.Add(New(49.7, "prj", "9000", "w0", "HomingMissile", "-7.00", "38.00"));
                    side.Add(cut ? New(50.018, "turn", "p9000", way, "1.00", "cut") : New(50.018, "turn", "p9000", way, "1.00"));
                    var sorted = side.OrderBy(e => e.T).ToList();
                    side.Clear();
                    side.AddRange(sorted);
                }
                var found = Compare(s).Mismatches.Where(m => m.Kind == "prj").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // spells-air 2026-12-29_03-10-53, 256.0 s: both arrows of a sentry begin at 8.40, 39.14, and the enemy that is being thrown stands at 9.20, 37.25 on the host, at 8.45, 37.70 here.
        [Test]
        private static void AnArrowOfASentryFliesAtItsEnemyWhereEachScreenShowsIt()
        {
            foreach (string who in new[] { "e901", "w2" })
            foreach (var (what, says, there, here, x, y, other, cameFrom, clean) in new[]
            {
                ("as recorded", true, "-66.7", "-88", 8.45, 37.70, false, 0.0, true), ("the guest's flies past it", true, "-66.7", "-125", 8.45, 37.70, false, 0.0, false),
                ("the host's flies past it", true, "-10", "-88", 8.45, 37.70, false, 0.0, false), ("no sentry's", false, "-66.7", "-88", 8.45, 37.70, false, 0.0, false),
                ("the guest's is much too far from the host's", true, "-66.7", "-152.5", 6.40, 38.10, false, 0.0, false), ("at another one that is there too", true, "-66.7", "-88", 8.45, 37.70, true, 0.0, false),
                // spells-air 2027-01-01_19-53-02, 34.0 s: 0.064 units from the sentry, where the two digits of a place say 129 degrees for 122
                ("as good as on it", true, "55.2", "122", 8.36, 39.19, false, 0.0, true), ("as good as on it, and past it", true, "55.2", "100", 8.36, 39.19, false, 0.0, false),
                // 04-18-39: 1.9 apart at 122.6 s, thrown at 20 units a second, and 0.4 units from the sentry at 254.9 s
                ("the host's was there a moment ago", true, "-66.7", "-152.5", 6.40, 38.10, false, 20.0, true), ("close by", true, "55.2", "166", 8.04, 39.23, false, 0.0, true), ("it aimed two pictures before", true, "-66.7", "-88", 8.45, 37.70, false, 0.0, false),
            })
            {
                if (who[0] == 'w' && other) continue; // a wizard has one name
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(r => r.Kind == "wiz" && r.Key == "2");
                foreach (var (side, itsX, itsY, at, way) in new[] { (s.Host, y > 39 ? 8.65 : 9.20, y > 39 ? 39.50 : 37.25, 50.0, there), (s.Guest, x, y, 49.98, here) })
                {
                    for (int i = -40; i <= 40; i++)
                    {
                        string itX = Session.N(other && side == s.Guest ? 10.4 : side == s.Host && i > -5 && i <= 0 ? itsX + i * 0.1 * cameFrom : itsX), itY = Session.N(other && side == s.Guest ? 38.9 : itsY);
                        side.Add(who[0] == 'w' ? New(50 + i * 0.1, "wiz", "2", itX, itY, "100", "Hurt", "3") : New(50 + i * 0.1, "ene", "901", itX, itY, "150", "Hurt", "3", "Hurt"));
                        if (other) side.Add(New(50 + i * 0.1, "ene", "902", Session.N(8.45), Session.N(37.70), "150", "Hurt", "3", "Hurt"));
                    }
                    side.Add(New(at, "atk", "9000", "w0", "UseAirSentry", "8.40", "39.14"));
                    if (says) side.Add(New(what.StartsWith("it aimed") ? at - 0.033 : at, "aims", other && side == s.Guest ? "e902" : who, "8.40", "39.14", Session.N(itsX), Session.N(itsY)));
                    side.Add(New(at, "prj", "9000", "w0", "Arrow", "8.40", "39.14", "4-4-4-2", "Effect"));
                    side.Add(New(at + 0.03, "turn", "p9000", way, "1.00"));
                    // It flies on to a wall. Every way leads elsewhere, further apart than an effect may be.
                    side.Add(New(at + (side == s.Host ? 0.43 : 0.25), "went", "p9000", side == s.Host ? "13.00" : "9.20", "29.00"));
                    side.Add(New(at + 0.25, "cos", "9100", "WindWallHitEffect", side == s.Host ? "13.00" : "9.20", "29.00", "1.00", "90", "4-4-4-4", "Effect"));
                    foreach (var e in side.Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                    var sorted = side.OrderBy(e => e.T).ToList();
                    side.Clear();
                    side.AddRange(sorted);
                }
                var c = Compare(s);
                var found = c.Mismatches.Where(m => m.Kind is "prj" or "cos").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{who}, {what}: clean should be {clean}: {string.Join(" | ", found)}");
                T.Check(clean || found.Count == 3, $"{what}: the way, its burst and its end are all told, not {found.Count}");
                foreach (string rule in new[] { "AimsAtTheEnemyAsShownHere", "WhereSuchAnArrowEnds" })
                    T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: {rule} counted");
            }
        }

        // attack-meets-2 2026-12-29_12-01-23, 199.5 s: the air boss's rail arrow, 100 units a second.
        [Test]
        private static void AFastArrowBurstsWhereItIsInThatFrame()
        {
            foreach (var (what, x, y, way, owner, speed, clean) in new[]
            {
                ("as recorded", 67.43, -28.51, "-48", "e901", 1.0, true), ("two frames on", 68.80, -30.03, "-48", "e901", 1.0, false), ("beside its way", 67.53, -26.31, "-48", "e901", 1.0, false),
                ("another way", 67.43, -28.51, "-52", "e901", 1.0, false), ("another one's", 67.43, -28.51, "-48", "e902", 1.0, false), ("a slow one", 67.43, -28.51, "-48", "e901", 3.0, false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool here = side == s.Guest;
                    // All of it 60 units further left and 30 up, or it would be out of everybody's sight.
                    const double Left = 60, Up = 30;
                    double began = 52 - speed, goneX = (here ? x - 1.35 : 65.75) - Left, goneY = (here ? y + 1.49 : -26.66) + Up;
                    side.Add(New(began, "atk", "9511", "-", "AirBossAirRail", Session.N((here ? -0.47 : -0.81) - Left), Session.N((here ? 46.26 : 46.63) + Up)));
                    side.Add(New(began, "prj", "9190", here ? owner : "e901", "WindArcherChargedArrow", Session.N(55.45 - Left), Session.N(70.27 + Up), "4-4-4-4", "Effect"));
                    side.Add(New(began + 0.03, "turn", "p9190", here ? way : "-48", "1.00"));
                    foreach (string kind in new[] { "WindBurstEffect", "WindWallHitEffect" })
                        side.Add(New(52, "cos", kind == "WindBurstEffect" ? "9600" : "9601", kind, Session.N((here ? x : 66.42) - Left), Session.N((here ? y : -27.40) + Up), "4.00", "90", "4-4-4-2", "Effect"));
                    side.Add(New(52.002, "went", "a9511", Session.N(goneX), Session.N(goneY)));
                    side.Add(New(52.002, "went", "p9190", Session.N(goneX), Session.N(goneY)));
                    foreach (var e in side.Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                    side.ByTime();
                }
                var c = Compare(s);
                var found = c.Mismatches.Where(m => m.Kind == "cos").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                T.Check(c.Excused.Any(e => e.Rule == "EndOfAShotAsFastAsAFrame") == clean, what + ": counted");
            }
        }

        // attack-meets-2 2026-12-29_12-25-38, 365.4 s, 100 units further down.
        [Test]
        private static void TheLastCrackleOfAFlightLiesBeforeItsEnd()
        {
            foreach (var (what, x, y, endsAfter, clean) in new[]
            {
                ("as recorded", -16.95, 5.80, 0.118, true), ("beyond the end", -17.70, 3.60, 0.118, false), ("beside the way", -18.10, 5.90, 0.118, false), ("it flew on much longer", -16.95, 5.80, 0.5, false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool here = side == s.Guest;
                    side.Add(New(52, "cos", "9700", "ChaosLightningBurst", here ? Session.N(x) : "-16.39", here ? Session.N(y) : "7.36", "2.00", "90", "4-4-4-2", "Effect"));
                    side.Add(New(52 + endsAfter, "went", "p9404", "-17.43", "4.54"));
                    foreach (var e in side.Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                    side.ByTime();
                }
                var c = Compare(s);
                var found = c.Mismatches.Where(m => m.Kind == "cos").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)} {string.Join(" | ", c.Excused.Select(e => e.Rule))}");
                T.Check(c.Excused.Any(e => e.Rule == "BetweenItsLastOneAndItsEnd") == clean, what + ": counted");
            }
        }

        // attack-meets-4 2026-12-30_22-20-18, 192.2 and 192.9 s, the marks and ends as recorded, 100 units further down: two balls fly at once, and each screen marks both ways at moments of its own.
        [Test]
        private static void MarksOfTwoBallsAreNotOneOfThemElsewhere()
        {
            foreach (var (what, ball, off, marks, clean) in new[]
            {
                ("as recorded", "ChaosBall", 0.0, true, true), ("beside the way", "ChaosBall", 3.0, true, false), ("another shot", "Test", 0.0, true, false), ("a ball without marks on the guest", "ChaosBall", 0.0, false, false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool here = side == s.Guest;
                    int id = 9700;
                    void Shot(string key, double at, double x, double y, double until, double toX, double toY)
                    {
                        side.Add(New(at, "prj", key, "-", ball, Session.N(x), Session.N(y - 100), "4-4-4-4", "Effect"));
                        side.Add(New(until, "went", "p" + key, Session.N(toX), Session.N(toY - 100)));
                    }
                    void Mark(double at, double x, double y) =>
                        side.Add(New(at, "cos", (id++).ToString(), "ChaosLightningBurst", Session.N(x), Session.N(y - 100), "2.00", "90", "4-4-4-2", "Trail"));
                    Shot("9124", here ? 50.648 : 50.498, 0.54, 153.55, here ? 52.699 : 52.56, here ? -17.53 : -17.32, here ? 104.26 : 104.82);
                    Shot("9148", here ? 51.130 : 50.981, 0.54, 153.55, here ? 53.171 : 52.997, here ? -17.53 : -17.43, here ? 104.26 : 104.54);
                    Shot("9160", here ? 51.394 : 51.241, 1.21, 154.04, here ? 53.418 : 53.26, 17.89, 104.26);
                    if (here)
                    {
                        Mark(52.315, -8.86, 127.92);
                        if (marks) Mark(52.315, -13.92, 114.12);
                        if (marks) Mark(53.135, 15.32 + off, 111.94);
                        Mark(53.135, -17.32, 104.82);
                        if (marks) Mark(53.284, 16.75 + off, 107.67);
                    }
                    else
                    {
                        Mark(52.071, -8.03, 130.17);
                        Mark(52.231, -9.68, 125.67);
                        Mark(52.559, -13.19, 116.09);
                        if (marks) Mark(52.880, -16.39, 107.36); // else the last one of the guest would be its partner
                        Mark(53.242, 17.89, 104.26);
                    }
                    foreach (var e in side.Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                    side.ByTime();
                }
                var c = Compare(s);
                var found = c.Mismatches.Where(m => m.Kind == "cos").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)} {string.Join(" | ", c.Excused.Select(e => e.Rule))}");
                if (clean) T.Check(c.Excused.Any(e => e.Rule == "EachOnTheWayOfABallOfBoth"), what + ": counted");
            }
        }

        // attack-meets-4 2027-01-01_10-03-34, 296.8 s: the guest's ball left a mark in its last picture, just past where both balls were seen last.
        [Test]
        private static void TheLastMarkOfABallLiesAPictureAhead()
        {
            foreach (var (what, past, ms, toX, clean) in new[]
            {
                ("as recorded", 0.0, 1, -39.48, true), ("far past the end", 1.5, 1, -39.48, false), ("the ball was still under way", 0.0, 90, -39.48, false), ("the guest's ball ended elsewhere", 0.0, 1, -45.0, false),
            })
            {
                var s = new Session(0);
                int id = 9700;
                void Ball(List<Ev> side, double at, double until, double x, params (double At, double X, double Y)[] marks)
                {
                    side.Add(New(at, "prj", "9252", "-", "ChaosBall", "-1.22", "147.82", "4-4-4-4", "Effect"));
                    side.Add(New(until, "went", "p9252", Session.N(x), "102.38"));
                    foreach (var m in marks) side.Add(New(m.At, "cos", (id++).ToString(), "ChaosLightningBurst", Session.N(m.X), Session.N(m.Y), "2.00", "90", "4-4-4-2", "Trail"));
                }
                Ball(s.Host, 50.193, 52.826, -39.48, (52.609, -35.81, 106.74), (52.774, -38.90, 103.07));
                Ball(s.Guest, 50.217, 52.966 + ms / 1000.0, toX, (52.800, -36.77, 105.60), (52.966, -39.87 - 0.644 * past, 101.92 - 0.765 * past));
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    foreach (var e in side.Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                    side.ByTime();
                }
                var c = Compare(s);
                var found = c.Mismatches.Where(m => m.Kind == "cos").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)} {string.Join(" | ", c.Excused.Select(e => e.Rule))}");
                if (clean) T.Check(c.Excused.Any(e => e.Rule == "EachOnTheWayOfABallOfBoth"), what + ": counted");
            }
        }

        // attack-meets-2 2026-12-29_12-01-23, 556.4 s: the guest's own wizard is put 3.4 units off on that screen alone.
        [Test]
        private static void TheOwnWizardThatATestPutsElsewhereOnTheGuestAlone()
        {
            foreach (var (what, slot, back, clean) in new[] { ("as recorded", "1", 0.12, true), ("another wizard is named", "0", 0.12, false), ("nothing is said", "", 0.12, false), ("it never comes back", "1", 1.0, false) })
            {
                var s = new Session(0);
                foreach (var row in s.Guest.Where(r => r.Kind == "wiz" && r.Key == "1" && r.T >= Session.T0 + 50000 && r.T < Session.T0 + 50000 + back * 1000))
                {
                    row.F = row.F.ToArray();
                    row.F[1] = Session.N(row.Num(1) + 3.4);
                }
                var first = s.Guest.First(r => r.Kind == "wiz" && r.Key == "1" && r.T >= Session.T0 + 50000);
                if (slot != "") s.Guest.Add(New(49.99, "apart", "wizard", slot, "1", "0.00", "0.00", first.F[0], first.F[1]));
                s.Guest.ByTime();
                var c = Compare(s);
                T.Check(c.Mismatches.All(m => m.Kind != "wiz") == clean, $"{what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // On the host each of its kind lies still, on the guest one was turning.
        [Test]
        private static void WhatTurnsOnTheGuestOnlyIsTold()
        {
            foreach (string kind in new[] { "prj", "atk" })
                foreach (var (what, host, guest, another, blow, clean, others) in new[]
                {
                    ("it lies still on both", "90", "90", "90", 0.0, true, 2), ("it turns on the guest", "90", "-", "90", 0.0, false, 2),
                    ("the host had too few to say so", "90", "-", "90", 0.0, true, 1), ("others turn on the host too", "90", "-", "-", 0.0, true, 2), ("it turns on the host only", "-", "90", "90", 0.0, true, 2),
                    // playthrough-loop 2026-12-28_07-03-33, 1362.4 s: a mage was struck as its next fireball came, and that ended at once.
                    ("a blow stopped its maker between the two looks", "90", "-", "90", 50.1, true, 2), ("a blow before it", "90", "-", "90", 50.05, false, 2), ("a blow after it", "90", "-", "90", 50.2, false, 2),
                })
                {
                    var s = new Session();
                    foreach (var (side, at, says) in new[] { (s.Host, 50.0, host), (s.Guest, 50.09, guest) })
                    {
                        side.Add(New(45, "esp", "900", "SkeletonMage", "1.00", "2.00"));
                        side.Add(New(at, kind, "9000", "e900", "EnemyFireball", "1.00", "2.00"));
                        side.Add(New(at + 0.03, "turn", kind[0] + "9000", says, "1.00"));
                        for (int i = 1; i <= others; i++)
                        {
                            side.Add(New(at + 3 * i, kind, "900" + i, "e900", "EnemyFireball", "1.00", "2.00"));
                            side.Add(New(at + 3 * i + 0.03, "turn", kind[0] + "900" + i, another, "1.00"));
                        }
                        if (blow > 0) side.Add(New(blow, "est", "900", "Hurt"));
                        side.ByTime();
                    }
                    var c = Compare(s);
                    T.Check(c.Mismatches.Count(m => m.Kind == kind && m.Text.Contains("went on turning on the guest")) == (clean ? 0 : 1),
                        $"{kind}, {what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
                    T.Check((c.TurnUnsaid.GetValueOrDefault(kind).One > 0) == (host == "-" != (guest == "-")), $"{kind}, {what}: counted");
                }
        }

        // moments-random 2026-12-28_22-49-51, 64.0 s: each flame of the host touched somebody 16 ms after its throw, and so had a way. Of the guest's one touched nobody yet, and turned as they do.
        [Test]
        private static void AShotThatMetSomethingDoesNotTellThatItsKindLiesStill()
        {
            foreach (var (what, hostCut, others, clean) in new[] { ("all of the host's were cut short", true, "90", true), ("only the others", false, "cut", true), ("only this one", true, "still", true), ("none", false, "still", false) })
            {
                var s = new Session();
                foreach (var (side, late) in new[] { (s.Host, 0.0), (s.Guest, 0.02) })
                {
                    for (int i = 0; i < 4; i++)
                    {
                        side.Add(New(50 + 3 * i + late, "prj", "900" + i, "w1", "FlameReturner", "1.00", "2.00"));
                        bool cut = side == s.Host && (i == 0 ? hostCut : others != "still");
                        side.Add(cut ? New(50.034 + 3 * i, "turn", "p900" + i, "90", "1.00", "cut") : New(50.034 + 3 * i + late, "turn", "p900" + i, side == s.Guest && i == 0 ? "-" : "90", "1.00"));
                    }
                    side.ByTime();
                }
                var told = Compare(s).Mismatches.FindAll(m => m.Text.Contains("went on turning on the guest"));
                T.Check(told.Count == (clean ? 0 : 1), $"{what}: {string.Join(" | ", told.Select(m => m.Text))}");
            }
        }

        // attack-meets-4 2026-12-29_15-09-22, 179.3 s: small Chaos Balls that the host's screen had sent off before the looks and the guest's had not. Nor does one without a way tell anything of its kind.
        [Test]
        private static void AShotThatIsNotSentOffYetDoesNotGoOnTurning()
        {
            foreach (var (what, guest, othersUnsent, clean) in new[] { ("not sent off yet", "unsent", false, true), ("it turns", null, false, false), ("it turns, and one of the host's had no way", null, true, false) })
            {
                var s = new Session();
                foreach (var (side, late) in new[] { (s.Host, 0.0), (s.Guest, 0.02) })
                {
                    for (int i = 0; i < 5; i++)
                    {
                        side.Add(New(50 + 3 * i + late, "prj", "900" + i, "w1", "ChaosBall", "1.00", "2.00"));
                        string? mark = side == s.Guest && i == 0 ? guest : side == s.Host && i == 4 && othersUnsent ? "unsent" : null;
                        string way = side == s.Guest && i == 0 || mark != null ? "-" : "90";
                        side.Add(mark != null ? New(50.034 + 3 * i + late, "turn", "p900" + i, way, "1.00", mark) : New(50.034 + 3 * i + late, "turn", "p900" + i, way, "1.00"));
                    }
                    side.ByTime();
                }
                var told = Compare(s).Mismatches.FindAll(m => m.Text.Contains("went on turning on the guest"));
                T.Check(told.Count == (clean ? 0 : 1), $"{what}: {string.Join(" | ", told.Select(m => m.Text))}");
            }
        }

        // TurnRecorder writes a second record of a shot that was still in the hand at its looks, once it is thrown: that one counts, on either screen.
        [Test]
        private static void AShotThrownFromTheHandIsJudgedByItsSecondRecord()
        {
            foreach (var (what, hostHeld, guestHeld, guestWay, clean) in new[]
            {
                ("both held it", true, true, "92", true), ("both held it, thrown another way", true, true, "150", false),
                ("the host had thrown it by then", false, true, "92", true), ("and another way", false, true, "150", false),
            })
            {
                var s = new Session();
                foreach (var (side, late) in new[] { (s.Host, 0.0), (s.Guest, 0.02) })
                {
                    bool held = side == s.Host ? hostHeld : guestHeld;
                    string way = side == s.Host ? "90" : guestWay;
                    side.Add(New(50 + late, "prj", "9001", "w1", "ChaosBall", "1.00", "2.00"));
                    if (held) side.Add(New(50.034 + late, "turn", "p9001", "-", "1.00", "unsent"));
                    side.Add(New((held ? 50.8 : 50.034) + late, "turn", "p9001", way, "1.00"));
                    side.ByTime();
                }
                var told = Compare(s).Mismatches.FindAll(m => m.Text.Contains("degrees another way"));
                T.Check(told.Count == (clean ? 0 : 1), $"{what}: {string.Join(" | ", told.Select(m => m.Text))}");
            }
        }

        // moments-random 2026-12-28_13-31-11, 86.6 s, and spells-air 2026-12-29_02-43-39, 235.3 s: the game bends their way in each step of its physics.
        [Test]
        private static void AShotThatFliesAnArcLiesStillOnlyByChance()
        {
            foreach (var (name, guest, clean) in new[] { ("ShockDragon", "-", true), ("SwordThrow", "-", true), ("Arrow", "-", false), ("ShockDragon", "-90", false), ("SwordThrow", "-90", false) })
            {
                var s = new Session();
                foreach (var (side, late) in new[] { (s.Host, 0.0), (s.Guest, 0.02) })
                {
                    for (int i = 0; i < 4; i++)
                    {
                        side.Add(New(50 + 3 * i + late, "prj", "900" + i, "w1", name, "1.00", "2.00"));
                        side.Add(New(50.034 + 3 * i + late, "turn", "p900" + i, side == s.Guest && i == 0 ? guest : "-138", "1.00"));
                    }
                    side.ByTime();
                }
                var told = Compare(s).Mismatches.FindAll(m => m.Kind == "prj");
                T.Check(told.Count == 0 == clean, $"{name} {guest}: {string.Join(" | ", told.Select(m => m.Text))}");
            }
        }

        // ground-aims 2026-12-29_21-19-48, 78.2 s: of the ice boss's three lances the first said no way on either screen, and the last lay at -158 degrees on the host and at -159 on the guest.
        [Test]
        private static void AShotThatSaysNoWayIsNotTakenForItsNeighbour()
        {
            foreach (string kind in new[] { "prj", "atk" })
                foreach (var (what, last, clean) in new[] { ("as recorded", "-159", true), ("ten degrees", "-168", true), ("the last one really turns", "-", false), ("the last one flies elsewhere", "-100", false) })
                {
                    var s = new Session();
                    foreach (var (side, late) in new[] { (s.Host, 0.0), (s.Guest, 0.076) })
                    {
                        side.Add(New(45, "esp", "900", "IceBoss", "1.00", "2.00"));
                        for (int moment = 0; moment < 4; moment++)
                            for (int i = 0; i < 3; i++)
                            {
                                string id = (9000 + 10 * moment + i).ToString();
                                bool guest = side == s.Guest && moment == 0;
                                side.Add(New(50 + 3 * moment + late, kind, id, "e900", "IceLance", "1.00", "2.00"));
                                string way = i == 0 && moment == 0 ? "-" : i == 2 ? guest ? last : "-158" : i == 1 ? "129" : "90";
                                if (i == 0 && moment == 0) side.Add(New(50.8 + late, "turn", kind[0] + id, way, "1.00", "cut"));
                                else side.Add(New(50.8 + 3 * moment + late, "turn", kind[0] + id, way, "1.00"));
                            }
                        side.ByTime();
                    }
                    var told = Compare(s).Mismatches.FindAll(m => m.Kind == kind);
                    T.Check(told.Count == 0 == clean, $"{kind}, {what}: {string.Join(" | ", told.Select(m => m.Text))}");
                }
        }

        // The same, and moments-random 2026-12-29_04-32-57, 206.5 s: the guest's four outer beams say no way, and the first of the host's was taken for the second of the guest's.
        [Test]
        private static void TheOuterBeamsOfAFanAreToldApartByTheirOrder()
        {
            foreach (var (what, moved, clean) in new[] { ("as recorded", 0.0, true), ("the guest's fan began elsewhere", 0.4, false) })
            {
                var s = new Session();
                foreach (var (side, late) in new[] { (s.Host, 0.0), (s.Guest, 0.019) })
                {
                    for (int moment = 0; moment < 4; moment++)
                        for (int i = 0; i < 5; i++)
                        {
                            var (px, py, turn) = new[] { (1.70, "36.45", "-161"), (2.15, "35.82", "-126"), (2.89, "35.58", "-90"), (3.62, "35.82", "-55"), (4.08, "36.45", "-19") }[i];
                            string id = (9000 + 10 * moment + i).ToString();
                            bool first = side == s.Guest && moment == 0;
                            side.Add(New(48 + 1.5 * moment + late, "atk", id, "w2", "UseAquaBeam", Session.N(px + (first ? moved : 0)), py));
                            side.Add(New(48.035 + 1.5 * moment + late, "turn", "a" + id, first && i != 2 ? "-" : turn, "1.00"));
                        }
                    side.ByTime();
                }
                var told = Compare(s).Mismatches.FindAll(m => m.Text.Contains("went on turning on the guest"));
                T.Check(told.Count == 0 == clean, $"{what}: {string.Join(" | ", told.Select(m => m.Text))}");
            }
        }

        // moments-random 2026-12-29_01-55-47, 30.2 s: its places
        [Test]
        private static void TheFanOfAquaBeamsClosesByItself()
        {
            foreach (var (what, name, beam, x, clean) in new[]
            {
                ("the outer one as recorded", "UseAquaBeam", 0, "3.37", true), ("the other outer one", "UseAquaBeam", 4, "1.40", true), ("the middle one", "UseAquaBeam", 2, "2.87", false),
                ("it began elsewhere", "UseAquaBeam", 0, "3.90", false), ("another arcana", "UseChaosBeam", 0, "3.37", false),
            })
            {
                var s = new Session();
                foreach (var (side, late) in new[] { (s.Host, 0.0), (s.Guest, 0.012) })
                {
                    for (int moment = 0; moment < 4; moment++)
                        for (int i = 0; i < 5; i++)
                        {
                            var (px, py, turn) = new[] { ("3.37", "37.30", "-15"), ("3.34", "38.07", "21"), ("2.87", "38.68", "56"), ("2.13", "38.90", "91"), ("1.40", "38.64", "126") }[i];
                            string id = (9000 + 10 * moment + i).ToString();
                            bool it = side == s.Guest && moment == 0 && i == beam;
                            side.Add(New(48 + 1.5 * moment + late, "atk", id, "w2", name, it ? x : px, py));
                            side.Add(New(48.035 + 1.5 * moment + late, "turn", "a" + id, it ? "-" : turn, "1.00"));
                        }
                    side.ByTime();
                }
                var told = Compare(s).Mismatches.FindAll(m => m.Text.Contains("went on turning on the guest"));
                T.Check(told.Count == (clean ? 0 : 1), $"{what}: {string.Join(" | ", told.Select(m => m.Text))}");
            }
        }

        // playthrough-loop 2026-12-28_08-48-59, 300.3 s: single shurikens lay still on every host, those of a volley turned on some. Only volleys tell of a volley.
        [Test]
        private static void SingleShotsDoNotTellHowAVolleyLies()
        {
            foreach (var (what, volleys, clean) in new[] { ("two single ones and a volley", 0, true), ("three volleys", 2, false) })
            {
                var s = new Session();
                foreach (var (side, at, says) in new[] { (s.Host, 50.0, "90"), (s.Guest, 50.04, "-") })
                {
                    for (int moment = 0; moment < 4; moment++)
                        for (int shot = 0; shot < (moment == 0 || moment <= volleys ? 2 : 1); shot++)
                        {
                            string id = (9000 + 10 * moment + shot).ToString();
                            side.Add(New(at + 3 * moment, "prj", id, "-", "FireShuriken", "1.00", "2.00"));
                            side.Add(New(at + 3 * moment + 0.03, "turn", "p" + id, moment == 0 ? says : "90", "1.00"));
                        }
                    side.ByTime();
                }
                var told = Compare(s).Mismatches.FindAll(m => m.Text.Contains("went on turning on the guest"));
                T.Check(told.Count == (clean ? 0 : 2), $"{what}: {string.Join(" | ", told.Select(m => m.Text))}");
            }
        }

        // versus-match-air 2026-12-28_07-14-23, 223.8 s: the host's game stood still for 139 ms, and a friend's copy made the next stroke of its combo by itself.
        [Test]
        private static void AStrokeMadeWhileTheHostStoodStillMayGoElsewhere()
        {
            foreach (var (what, who, frameMs, begunAt, clean) in new[]
            {
                ("as recorded", "w0", 139, 50.0, true), ("the guest's own", "w1", 139, 50.0, false), ("no long frame", "w0", 60, 50.0, false),
                ("the host's had begun", "w0", 139, 49.9, false), ("an enemy's", "e900", 139, 50.0, false),
            })
            {
                var s = new Session();
                foreach (var (side, at, way) in new[] { (s.Host, 50.05, "-92"), (s.Guest, 49.98, "88") })
                {
                    side.Add(New(at, "atk", "9000", who, "Stroke", "1.00", "2.00"));
                    side.Add(New(at + 0.001, "turn", "a9000", way, "1.00"));
                }
                if (what == "as recorded") foreach (var (side, at) in new[] { (s.Host, 50.15), (s.Guest, 50.08) }) // the next stroke of the series
                {
                    side.Add(New(at, "atk", "9001", who, "Stroke", "1.00", "2.00"));
                    side.Add(New(at + 0.001, "turn", "a9001", "-92", "1.00"));
                }
                s.Host.RemoveAll(e => e.Kind == "wst" && e.Key == who[1..] && Math.Abs(e.T - Session.T0 - 50000) < 60);
                s.Host.Add(New(begunAt, "wst", who[1..], "Stroke", "Stroke"));
                s.Host.Add(New(begunAt - 0.014, "feel", "-", "hitchMs", frameMs.ToString()));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                T.Check(Compare(s).Mismatches.Exists(m => m.Text.Contains("degrees")) != clean, $"{what}: clean should be {clean}");
            }
        }

        // attack-meets 2026-12-28_07-00-00: the arrows of a fan open 14 degrees from one to the next, less than the limit.
        [Test]
        private static void OfAFanTheOneThatIsTurnedAlikeIsMeant()
        {
            foreach (string kind in new[] { "prj", "atk" })
            {
                var s = new Session();
                for (int i = 0; i < 5; i++)
                    foreach (var (side, at, way) in new[] { (s.Host, 50 + i * 0.001, 14 * i), (s.Guest, 50.08 + i * 0.001, 14 * (4 - i)) })
                    {
                        side.Add(Thing(at, kind, (9000 + i).ToString(), "w0", "Fan"));
                        side.Add(New(at + 0.03, "turn", kind[0] + (9000 + i).ToString(), way.ToString(), "1.00"));
                    }
                var c = Compare(s);
                T.Check(c.Mismatches.Count == 0 && c.TurnedBy[kind].Count == 5 && c.TurnedBy[kind].TrueForAll(off => off == 0), $"{kind}: {string.Join(", ", c.TurnedBy[kind])}");
            }
        }

        // Five leave in one moment, and each screen writes them down in its own order.
        [Test]
        private static void AFanIsTheSameInAnyOrder()
        {
            foreach (string kind in new[] { "prj", "atk" })
                foreach (var (what, ways, wrong) in new[]
                {
                    ("another order", new[] { 40, 0, -40, 20, -20 }, 0), ("one the wrong way", new[] { 40, 0, -40, 20, 100 }, 1), ("all the wrong way", new[] { 130, 150, 170, 190, 210 }, 5)
                })
                {
                    var s = new Session();
                    for (int i = 0; i < 5; i++)
                        foreach (var (side, at, way) in new[] { (s.Host, 50 + i * 0.001, -40 + 20 * i), (s.Guest, 50.08 + i * 0.001, ways[i]) })
                        {
                            side.Add(Thing(at, kind, (9000 + i).ToString(), "w0", "Fan"));
                            side.Add(New(at + 0.03, "turn", kind[0] + (9000 + i).ToString(), Session.N(way), "1.00"));
                        }
                    var c = Compare(s);
                    T.Check(c.Mismatches.Count == wrong && c.TurnedBy[kind].Count == 5, $"{kind}, {what}: {c.Mismatches.Count} mismatches, {c.TurnedBy[kind].Count} compared: {c.Mismatches.FirstOrDefault()?.Text}");
                }
        }

        // One that fits its partner keeps it, whichever comes first.
        [Test]
        private static void OnlyTheOneThatIsTurnedIsNamed()
        {
            var s = new Session();
            foreach (var (side, at, first) in new[] { (s.Host, 50.0, "90"), (s.Guest, 50.08, "0") })
            {
                side.Add(New(at, "prj", "9000", "w0", "Pair", "1.00", "2.00"));
                side.Add(New(at + 0.03, "turn", "p9000", first, "1.00"));
                side.Add(New(at + 0.01, "prj", "9001", "w0", "Pair", "1.00", "2.00"));
                side.Add(New(at + 0.04, "turn", "p9001", "90", "1.00"));
            }
            var c = Compare(s);
            T.Check(c.Mismatches.Count == 1 && c.Mismatches[0].Text.Contains("90 degrees"), string.Join(" | ", c.Mismatches.Select(m => m.Text)));
        }

        // helpers-1 2026-12-30_09-10-51, 20.6 s: the test lets the guest's water minion shoot 30 degrees aside, and the host's word turns the five shots back a frame later.
        [Test]
        private static void AShotThatATestSendsAsideMustGoTheHostsWayAfterTheWord()
        {
            const int Aside = 30;
            foreach (var (what, seenAside, after, whose, says, clean) in new[]
            {
                ("turned back", Aside, 0, "e16392", true, true), ("the word turned nothing", Aside, Aside, "e16392", true, false), ("turned back too far", Aside, -Aside, "e16392", true, false),
                ("nothing says where it went", Aside, 0, "e16392", false, false), ("another's shot", Aside, 0, "e16400", true, false),
                ("it flew elsewhere from the first", 2 * Aside, 0, "e16392", true, false), ("turned away though it had begun well", 0, -Aside, "e16392", true, false),
            })
            {
                var s = new Session();
                for (int i = 0; i < 5; i++)
                {
                    string key = (9000 + i).ToString();
                    int way = -37 + 15 * i;
                    s.Host.Add(Thing(50, "prj", key, "e16392", "WaterMinionProjectile"));
                    s.Host.Add(New(50.05, "turn", "p" + key, way.ToString(), "1.00", "cut"));
                    s.Guest.Add(Thing(50.08, "prj", key, "e16392", "WaterMinionProjectile"));
                    s.Guest.Add(New(50.13, "turn", "p" + key, (way + seenAside).ToString(), "1.00", "cut"));
                    if (says) s.Guest.Add(New(50.1, "apart", "went", key, (way + after).ToString(), Aside.ToString(), whose, "3"));
                }
                var found = Compare(s).Mismatches.FindAll(m => m.Kind == "prj");
                T.Check(clean ? found.Count == 0 : found.Count > 0 && found.All(m => m.Text.Contains("another way")), $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
            // One that the test does not name, of the same enemy and at the same moment.
            foreach (bool named in new[] { true, false })
            {
                var s = new Session();
                foreach (var (key, name, way) in new[] { ("9000", "FireMinionProjectile", 10), ("9001", "Fireball", 100) })
                {
                    s.Host.Add(Thing(50, "prj", key, "e16392", name));
                    s.Host.Add(New(50.05, "turn", "p" + key, way.ToString(), "1.00", "cut"));
                    s.Guest.Add(Thing(50.08, "prj", key, "e16392", name));
                    s.Guest.Add(New(50.13, "turn", "p" + key, (way + Aside).ToString(), "1.00", "cut"));
                    if (named || key == "9000") s.Guest.Add(New(50.1, "apart", "went", key, way.ToString(), Aside.ToString(), "e16392", "3"));
                }
                var found = Compare(s).Mismatches.FindAll(m => m.Kind == "prj");
                T.Check(named ? found.Count == 0 : found.Count == 1 && found[0].Text.Contains("Fireball"), $"both named: {named}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        [Test]
        private static void ATurnThatIsNoNumberIsABadFile()
        {
            var s = new Session();
            s.Host.Add(New(50, "turn", "p1", "left", "1.00"));
            bool refused = false;
            try { Compare(s); }
            catch (BadInputException) { refused = true; }
            T.Check(refused, "it was read");
        }
    }
}

// Aspects.cs: the sides of a thing that its own rule does not look at.
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class AspectsTests
    {
        private static Ev New(double sec, string kind, string key, params string[] f) => new Ev { T = Session.T0 + (long)(sec * 1000), Kind = kind, Key = key, F = f };

        private static Comparer Compare(System.Action<Session> change)
        {
            var s = new Session(0);
            change(s);
            s.Host.ByTime();
            s.Guest.ByTime();
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load(), null);
        }

        [Test]
        private static void AnEffectThatStaysOnOneScreenIsTold()
        {
            foreach (bool onHost in new[] { false, true })
                foreach (var (until, told) in new[] { (53.0, false), (58.0, true) })
                {
                    var c = Compare(s =>
                    {
                        s.Host.Add(New(44, "lit", "Flame", "1")); // both screens have records of the kind
                        s.Guest.Add(New(44, "lit", "Flame", "1"));
                        s.Host.Add(New(50, "lit", "Flame", onHost ? "1" : "0"));
                        s.Guest.Add(New(50, "lit", "Flame", onHost ? "0" : "1"));
                        s.Host.Add(New(until, "lit", "Flame", "0"));
                        s.Guest.Add(New(until, "lit", "Flame", "0"));
                    });
                    T.Check(c.Mismatches.Count(m => m.Kind == "lit") == (told ? 1 : 0), $"on the {(onHost ? "host" : "guest")} until {until}");
                }
        }

        [Test]
        private static void TheWayOfAPhantomKnightIsReadAndNotCompared()
        {
            var c = Compare(s =>
            {
                s.Host.Add(New(50, "knt", "w0.3.2", "hits", "-0.34", "39.50", "2", "e7"));
                s.Guest.Add(New(50, "knt", "w0.3.2", "hits", "-1.78", "38.26", "2", "e7"));
            });
            T.Check(c.Mismatches.Count == 0, string.Join(" | ", c.Mismatches.Select(m => m.Text)));
            bool refused = false;
            try { Compare(s => s.Host.Add(New(50, "knt", "w0.3.2", "hits", "-", "39.50", "2", "e7"))); }
            catch (BadInputException) { refused = true; }
            T.Check(refused, "a place is a number");
        }

        [Test]
        private static void TwoFlamesWhereTheOtherHasOneAreTold()
        {
            foreach (var (until, wrong) in new[] { (53.0, false), (58.0, true) })
            {
                var c = Compare(s =>
                {
                    s.Host.Add(New(44, "lit", "Flame", "1"));
                    s.Guest.Add(New(44, "lit", "Flame", "1"));
                    s.Guest.Add(New(50, "lit", "Flame", "2"));
                    s.Guest.Add(New(until, "lit", "Flame", "1"));
                });
                T.Check(c.Mismatches.Any(m => m.Kind == "lit" && m.Text.Contains("1 times on the host and 2 times on the guest")) == wrong, $"until {until}");
            }
        }

        // As many on both screens, and yet not the same: of two flames the one goes out on the host and the other on the guest.
        [Test]
        private static void AnEffectThatGoesOnOnAnotherBodyIsTold()
        {
            foreach (var (host, guest, until, told, excused, what) in new[]
                     {
                         ("e7", "w0", 58.0, "on the host on enemy 7|on the guest on wizard in slot 0", false, "on an enemy, on a wizard"), ("e7", "w0", 53.0, "", false, "not for long"),
                         ("e7", "e7", 58.0, "", false, "on the same enemy"), ("e7 w0", "e7 w0", 58.0, "", false, "two and two"),
                         ("e7 w0", "e7 w1", 58.0, "on the host on wizard in slot 0|on the guest on wizard in slot 1", false, "one of two"),
                         ("w0 w0", "w0 w1", 58.0, "2 times on the host on wizard in slot 0|on the guest on wizard in slot 1", false, "two on one wizard, one on each"),
                         ("?", "w0", 58.0, "", true, "on nobody, on a wizard"), ("? e7", "? w0", 58.0, "", true, "each may be the one on nobody"),
                         ("e7 e7", "? w0", 58.0, "on the host on enemy 7|on the guest on wizard in slot 0", false, "more than the one on nobody"),
                         ("e7 e8", "e7", 58.0, "2 times on the host and 1 times on the guest", false, "another number is told as before, and once"),
                         (null, "w0", 58.0, "", false, "a recording from before"),
                     })
            {
                var c = Compare(s =>
                {
                    foreach (var (side, on) in new[] { (s.Host, host), (s.Guest, guest) })
                    {
                        side.Add(New(44, "lit", "Flame", "0", ""));
                        side.Add(on == null ? New(50, "lit", "Flame", "1") : Lit(50, on));
                        side.Add(New(until, "lit", "Flame", "0", ""));
                    }
                });
                AreTold(c, told, what);
                T.Check(c.Excused.Any(e => e.Rule == "MayBeOneOnNobody") == excused, what + ": counted");
            }
        }

        // attack-meets-2 2026-12-31_13-57-59, 101.3 s: "went on on the host on - for longer than 5.0 s". Each screen looks once a second, and only the host's look met the first one.
        [Test]
        private static void OneThatOnlyOneScreensLookMetIsNoneOnNobody()
        {
            foreach (bool onHost in new[] { true, false })
                foreach (double until in new[] { 51.0, 57.0 }) // it is told if it goes on
                {
                    var c = Compare(s =>
                    {
                        var (met, missed) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                        met.Add(Lit(50, "e7"));
                        met.Add(New(until, "lit", "Flame", "0", "-"));
                        foreach (var side in new[] { met, missed })
                        {
                            side.Add(Lit(82, "e7"));
                            side.Add(New(83, "lit", "Flame", "0", "-"));
                        }
                    });
                    AreTold(c, until > 55 ? $"on the {(onHost ? "host" : "guest")} for longer" : "", $"{(onHost ? "host" : "guest")} until {until}");
                }
        }

        private static Ev Lit(double at, string on) => New(at, "lit", "Flame", on.Split(' ').Length.ToString(), on);

        private static void AreTold(Comparer c, string told, string what)
        {
            var (lines, wanted) = (c.Mismatches.Where(m => m.Kind == "lit").Select(m => m.Text).ToList(), told.Split('|').Where(w => w.Length > 0).ToList());
            T.Check(lines.Count == wanted.Count && wanted.All(w => lines.Any(l => l.Contains(w))), $"{what}: {string.Join(" | ", lines)}");
        }

        // spells-lightning 2026-12-31_04-03-52, with one aura of the guest's put on another enemy by hand: auras came and went on six others, every second another number of them, and the first
        // form of the rule, which laid all of a name side by side, said nothing. In the last three rows some hang on nobody.
        [Test]
        private static void WhileOthersComeAndGoAnotherBodyIsTold()
        {
            const string Seven = "on the host on enemy 7|on the guest on enemy 9";
            foreach (var (others, told, what) in new[]
                     {
                         (new[] { "e1 e2", "e2 e3 e4", "e4", "e1 e5 e6 w0" }, Seven, "others on bodies"), (new[] { "e1 ?", "e2", "e4 ? ?", "e1 e5" }, Seven, "at some looks one on nobody"),
                         (new[] { "e1 ?", "e2 ?", "? ?", "e1 e5 ?" }, "", "at every look one on nobody"),
                     })
                foreach (bool same in new[] { true, false })
                {
                    var c = Compare(s =>
                    {
                        foreach (var (side, late, mine) in new[] { (s.Host, 0.0, "e7"), (s.Guest, 0.45, same ? "e7" : "e9") })
                        {
                            side.Add(New(44, "lit", "Flame", "0", ""));
                            for (int look = 0; look < 9; look++) side.Add(Lit(50 + look + late, others[look % others.Length] + " " + mine));
                            side.Add(New(59 + late, "lit", "Flame", "0", ""));
                        }
                    });
                    AreTold(c, same ? "" : told, $"{what}, {(same ? "the same" : "another")}");
                }
        }

        private static void IsTold(Comparer c, string kind, string about, string told, string what)
        {
            var judged = c.Mismatches.Where(m => m.Kind == kind).Select(m => m.Text).ToList();
            var warned = c.Warnings.Where(w => w.Contains(about)).ToList();
            var (right, other) = told.StartsWith('~') ? (warned, judged) : (judged, warned);
            T.Check(other.Count == 0 && (told == "" ? right.Count == 0 : right.Count == 1 && right[0].Contains(told.TrimStart('~'))), $"{what}: {string.Join(" | ", judged)} ~ {string.Join(" | ", warned)}");
        }

        [Test]
        private static void ACoinThatGoesToAnotherWizardIsTold()
        {
            foreach (var (host, guest, told) in new[]
                     {
                         ("w0", "w0", ""), ("w1", "w0", "went to the wizard in slot 1 on the host, to the wizard in slot 0 on the guest"), ("w0", "w2", "went to the wizard in slot 0 on the host, to the wizard in slot 2 on the guest"),
                         ("w0", "w1", "~went to the wizard in slot 0 on the host, to the wizard in slot 1 on the guest"), // its own wizard, which takes at once
                         ("w1", "-", "~went to the wizard in slot 1 on the host, to nobody on the guest"), ("-", "w0", "~to nobody on the host, to the wizard in slot 0"),
                         ("-", "-", ""), (null, "w1", ""), ("w1", null, ""), // a recording from before says nothing
                     })
            {
                var c = Compare(s =>
                {
                    foreach (var (side, who, at) in new[] { (s.Host, host, 52.0), (s.Guest, guest, 52.3) })
                    {
                        side.Add(New(50, "loot", "190", "Gold", "5", "3.00", "4.00"));
                        side.Add(who == null ? New(at, "lgon", "190") : New(at, "lgon", "190", who));
                    }
                });
                IsTold(c, "loot", "drop 190", told, $"{host} and {guest}");
            }
        }

        // The game names a helper after the wizard that it follows, in the same call in which it says whom (UseBaseMinion.SummonMinion, UseSeekers.CreateSeeker), and never changes either.
        [Test]
        private static void AHelperOfAnotherWizardIsTold()
        {
            foreach (string guest in new[] { "WindMinionPlayer0", "WindMinionPlayer1" })
            {
                var c = Compare(s =>
                {
                    s.Host.Add(New(50, "min", "900", "WindMinionPlayer0", "3.00", "4.00"));
                    s.Guest.Add(New(50, "min", "900", guest, "3.00", "4.00"));
                });
                T.Check(c.Mismatches.Any(m => m.Kind == "min") == (guest == "WindMinionPlayer1"), $"{guest}: {string.Join(" | ", c.Mismatches.Where(m => m.Kind == "min").Select(m => m.Text))}");
            }
        }

        [Test]
        private static void HowLongAndWhereItEndsIsJudged()
        {
            foreach (var (gone, x, colour, told) in new[] { (63.2, "105.00", "4-4-4-4", ""), (64.0, "105.00", "4-4-4-4", "was there for 1.0 s on the host and for 2.0 s on the guest"),
                         (63.0, "109.00", "4-4-4-4", "4.0 units away on the guest"), (62.94, "109.00", "4-4-4-4", ""), (62.94, "112.00", "4-4-4-4", "7.0 units away on the guest"), (62.85, "109.00", "4-4-4-4", "4.0 units away on the guest"), // younger by so much, a fast one is that far behind
                         (63.0, "105.00", "4-0-0-4", "had the colour 4-4-4-4 on the host and 4-0-0-4 on the guest") })
            {
                string all = Shot(s => { }, gone, x, colour);
                T.Check(told == "" ? all == "" : all.Contains(told), $"{gone} {x} {colour}: {all}");
            }
        }

        // Clear of the slow motion that Session has at 50.2 and 57 s.
        private static string Shot(System.Action<Session> also, double gone = 64, string x = "105.00", string colour = "4-4-4-4")
        {
            var c = Compare(s =>
            {
                s.Host.Add(New(62, "prj", "900", "w0", "Test", "100.00", "100.00", "4-4-4-4", "Air"));
                s.Guest.Add(New(62, "prj", "901", "w0", "Test", "100.00", "100.00", colour, "Air"));
                s.Host.Add(New(63, "went", "p900", "105.00", "100.00"));
                s.Guest.Add(New(gone, "went", "p901", x, "100.00"));
                also(s);
            });
            return string.Join(" | ", c.Mismatches.Where(m => m.Kind == "prj").Select(m => m.Text));
        }

        // Each of these made two different things, or one picture stretched, look like a fault in the runs of 30 and 31 December.
        [Test]
        private static void WhatIsNotSurelyTheSameThingIsNotJudged()
        {
            void Judged(bool yes, string what, System.Action<Session> also) => T.Check(Shot(also).Contains("was there for") == yes, what + ": " + Shot(also));
            Judged(true, "alone", s => { });
            Judged(false, "another one near it", s => { foreach (var g in new[] { s.Host, s.Guest }) g.Add(New(62.8, "prj", "902", "w0", "Test", "100.00", "100.00", "4-4-4-4", "Air")); });
            Judged(true, "one of another wizard near it", s => { foreach (var g in new[] { s.Host, s.Guest }) g.Add(New(62.8, "prj", "902", "w1", "Test", "100.00", "100.00", "4-4-4-4", "Air")); });
            Judged(false, "slow motion", s => { foreach (var g in new[] { s.Host, s.Guest }) { g.Add(New(63.2, "slow", "-", "1")); g.Add(New(63.6, "slow", "-", "0")); } });
            Judged(false, "a long picture", s => s.Guest.Add(New(63.5, "feel", "-", "hitchMs", "400")));
            Judged(false, "after a step that set the screens apart", s => s.Host.Add(New(57, "apart", "step", "1", "1", "late")));
            Judged(true, "long after such a step", s => s.Host.Add(New(42, "apart", "step", "1", "1", "late")));
        }

        // helpers-2 2026-12-30_07-24-00, 87.8 s: five shots of a water minion from one place, compared with one and the same of the guest's.
        [Test]
        private static void EachShotOfAVolleyIsComparedWithItsOwn()
        {
            foreach (var (off, there, told) in new[] { (0.0, 3, 0), (4.0, 3, 1), (4.0, 2, 0) }) // the last shot ends elsewhere; the guest has one less, and which one is not known: that it lacks one is told by the rule for what is missing
            {
                var c = Compare(s =>
                {
                    for (int i = 0; i < 3; i++)
                    {
                        s.Host.Add(New(50, "prj", "90" + i, "e16409", "Fan", "100.00", "100.00", "4-4-4-4", "Air"));
                        s.Host.Add(New(50.26, "went", "p90" + i, "106.00", Session.N(100 + 3.2 * i)));
                        if (i >= there) continue;
                        s.Guest.Add(New(50.07, "prj", "91" + i, "e16409", "Fan", "100.00", "100.00", "4-4-4-4", "Air"));
                        s.Guest.Add(New(50.33, "went", "p91" + i, "106.00", Session.N(100 + 3.2 * i + (i == 2 ? off : 0))));
                    }
                });
                int found = c.Mismatches.Count(m => m.Text.Contains("projectile Fan of e16409 ended at"));
                T.Check(found == told, $"{off} {there}: {found}");
            }
        }

        [Test]
        private static void WhereAStrikeEndsIsJudged()
        {
            foreach (var (x, told) in new[] { ("106.00", false), ("109.00", true) })
            {
                var c = Compare(s =>
                {
                    s.Host.Add(New(50, "atk", "900", "-", "TestTornado", "100.00", "100.00"));
                    s.Guest.Add(New(50, "atk", "901", "-", "TestTornado", "100.00", "100.00"));
                    s.Host.Add(New(51, "went", "a900", "105.00", "100.00"));
                    s.Guest.Add(New(51, "went", "a901", x, "100.00"));
                });
                T.Check(c.Mismatches.Any(m => m.Text.Contains("attack TestTornado ended at (105.00, 100.00) on the host, 4.0 units away")) == told, $"{x}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // rooms-fire-2 at 120 pictures a second, 2026-12-31_16-17-24, 212.7 s: two rooms' zones began in one moment, on the guest in the other order.
        [Test]
        private static void StrikesOfOneMomentArePairedByTheirPlace()
        {
            foreach (var (what, first, second, end, told) in new[]
            {
                ("the other order", "110.00", "100.00", "100.00", false), ("the other order, and one ended elsewhere", "110.00", "100.00", "104.00", true),
                ("one stands where the host has none", "130.00", "100.00", "100.00", true),
            })
            {
                var c = Compare(s =>
                {
                    s.Host.Add(New(50, "atk", "900", "-", "TestZone", "100.00", "100.00"));
                    s.Host.Add(New(50.01, "atk", "901", "-", "TestZone", "110.00", "100.00"));
                    s.Guest.Add(New(50, "atk", "902", "-", "TestZone", first, "100.00"));
                    s.Guest.Add(New(50.01, "atk", "903", "-", "TestZone", second, "100.00"));
                    s.Host.Add(New(51, "went", "a900", "100.00", "100.00"));
                    s.Host.Add(New(51.01, "went", "a901", "110.00", "100.00"));
                    s.Guest.Add(New(51, "went", "a902", first, "100.00"));
                    s.Guest.Add(New(51.01, "went", "a903", end, "100.00"));
                });
                T.Check(c.Mismatches.Any(m => m.Text.Contains("attack TestZone ended at")) == told, $"{what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // rooms-fire-1 at 120 pictures a second, 2026-12-31_16-14-23, 161.1 s: which pieces of a wall the recorder sees switched off is by the frame.
        [Test]
        private static void HowLongAPieceOfAFireWallWasThereSaysNothing()
        {
            foreach (var (name, told) in new[] { ("HazardFireWall", false), ("TestTornado", true) })
            {
                var c = Compare(s =>
                {
                    s.Host.Add(New(62, "atk", "900", "-", name, "100.00", "100.00"));
                    s.Guest.Add(New(62, "atk", "901", "-", name, "100.00", "100.00"));
                    s.Host.Add(New(63.2, "went", "a900", "100.00", "100.00"));
                    s.Guest.Add(New(62.01, "went", "a901", "100.00", "100.00"));
                });
                T.Check(c.Mismatches.Any(m => m.Text.Contains($"attack {name} was there for")) == told, $"{name}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // at-rest-4 at 120 pictures a second, 2027-01-01_09-30-35, 32.6 s, with its times: one look fell before the first piece of the wave came up and one after it.
        [Test]
        private static void APieceOfAWaveThatWasSeenOffBeforeItCameUpIsNotMissing()
        {
            foreach (var (what, hostsIsShort, up, number, by, away, gone, told) in new[]
            {
                ("as recorded", false, 62.014, "1", "w1", 0.0, 62.006, false), ("the other way round", true, 62.014, "1", "w1", 0.0, 62.006, false),
                ("it never came up", false, -1.0, "1", "w1", 0.0, 62.006, true), ("another piece came up", false, 62.014, "2", "w1", 0.0, 62.006, true),
                ("another wizard's", false, 62.014, "1", "w0", 0.0, 62.006, true), ("elsewhere", false, 62.014, "1", "w1", 4.0, 62.006, true),
                ("it was there and went at once", false, 62.006, "1", "w1", 0.0, 62.03, true), ("it was there for a while", false, 62.014, "1", "w1", 0.0, 62.2, true),
            })
            {
                var c = Compare(s =>
                {
                    var (small, big) = hostsIsShort ? (s.Host, s.Guest) : (s.Guest, s.Host);
                    big.Add(New(62, "atk", "900", "w1", "TestWave", "100.00", "100.00"));
                    small.Add(New(62, "atk", "901", "w1", "TestWave", "100.00", "100.00"));
                    big.Add(New(62.006, "again", "900", "w1", "TestWave", "100.00", "100.00", "1"));
                    if (up > 0) small.Add(New(up, "again", "901", by, "TestWave", Session.N(100 + away), "100.00", number));
                    big.Add(New(63.26, "went", "a900", "100.00", "100.00"));
                    small.Add(New(gone, "went", "a901", "100.00", "100.00"));
                });
                T.Check(c.Mismatches.Any(m => m.Text.Contains("attack TestWave of w1 was there for")) == told, $"{what}: told should be {told}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // memory-rounds 2026-12-31_14-47-09, 57.9 s: its own ball met the friend here, whom the host's missed.
        [Test]
        private static void AnOwnShotThatMetSomebodyHereOnlyEndsSooner()
        {
            foreach (var (what, victim, by, atHosts, told) in new[] { ("met him here only", "w0", "w1", -1.0, false), ("nobody was met", "w0", "w0", -1.0, true), ("the host's met him too", "w0", "w1", 62.4, true) })
            {
                var c = Compare(s =>
                {
                    s.Host.Add(New(62, "prj", "900", "w1", "Test", "100.00", "100.00", "4-4-4-4", "Air"));
                    s.Guest.Add(New(62, "prj", "901", "w1", "Test", "100.00", "100.00", "4-4-4-4", "Air"));
                    s.Guest.Add(New(62.3, "hit", victim, "50", "0", by));
                    if (atHosts > 0) s.Host.Add(New(atHosts, "hit", victim, "50", "0", by));
                    s.Guest.Add(New(62.4, "went", "p901", "101.00", "100.00"));
                    s.Host.Add(New(63.4, "went", "p900", "112.00", "100.00"));
                });
                T.Check(c.Mismatches.Any(m => m.Kind == "prj" && m.Text.Contains("was there for 1.4 s on the host and for 0.4 s on the guest")) == told, $"{what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // The ice boss's last pieces of ice came up 4 units from the host's, and the recording had none of them (playthrough-rush 2026-12-28_17-59-04).
        [Test]
        private static void APieceOfAWaveElsewhereIsJudged()
        {
            foreach (var (what, name, y, pieces, blow, told) in new[]
            {
                ("the same", "Ice", "101.00", 5, false, ""), ("one elsewhere", "Ice", "104.00", 5, false, "wave Ice of w0: piece 3 came up 4.0 units from the host's"), ("one that hunts", "SummonIceWave", "104.00", 5, false, ""),
                ("one piece less", "Ice", "100.00", 4, false, ""), ("two less", "Ice", "100.00", 3, false, "wave Ice of w0 had 5 pieces on the host and 3 on the guest"), ("two less by a blow", "Ice", "100.00", 3, true, ""),
            })
            {
                var c = Compare(s =>
                {
                    foreach (var (list, count) in new[] { (s.Host, 5), (s.Guest, pieces) })
                    {
                        for (int i = 1; i <= count; i++)
                            list.Add(New(62 + i * 0.1, "again", (900 + i).ToString(), "w0", name, Session.N(100 + i), i == 3 && list == s.Guest ? y : "100.00", i.ToString()));
                        if (blow) list.Add(New(62.35, "blow", "0", "900", "stuns"));
                    }
                });
                string all = string.Join(" | ", c.Mismatches.Where(m => m.Kind == "again").Select(m => m.Text));
                T.Check(told == "" ? all == "" : all.Contains(told), $"{what}: {all}");
            }
        }

        // rooms-ice-1 at 120 pictures a second, 2026-12-31_22-57-55, 172.6 s: two lancers struck at one moment, their waves cross, and one piece of each was seen switched off on one screen only.
        [Test]
        private static void ALancersWaveIsJudgedAsAWhole()
        {
            const string Of = "wave FrostLancerIceWave ";
            foreach (var (what, last, made, shift, slower, told) in new[]
            {
                ("the same", 7, true, 0.0, 0, ""), ("the last piece less", 6, true, 0.0, 0, ""), ("cut short", 4, true, 0.0, 0, Of + "had 7 pieces on the host and 4 on the guest"),
                ("made and never seen", 0, true, 0.0, 0, Of + "had 7 pieces on the host and 0 on the guest"), ("one piece elsewhere", 7, true, -4.0, 0, "wave FrostLancerIceWave: piece 3 came up 4.0 units from the host's"),
                ("too slow", 7, true, 0.0, 60, Of + "went on for 0.4 s on the host and for 0.7 s on the guest"), ("not made there", 0, false, 0.0, 0, "FrostLancerIceWave"),
            })
            {
                var c = Compare(s =>
                {
                    foreach (var list in new[] { s.Host, s.Guest })
                    {
                        bool guest = list == s.Guest;
                        var rows = new List<(double T, Ev Row)>();
                        for (int wave = 0; wave < 2; wave++)
                        {
                            // The first is the one that differs; the other comes from the other side and goes through it.
                            bool odd = guest && wave == 0;
                            double x = wave == 0 ? 100 : 106, y = 100 + wave, way = wave == 0 ? 1 : -1, t = 62 + wave * 0.05;
                            if (odd && !made) continue;
                            for (int i = 0; i < 6; i++)
                            {
                                string id = (900 + wave * 10 + i).ToString();
                                rows.Add((t, New(t, "atk", id, "-", "FrostLancerIceWave", Session.N(x), Session.N(y))));
                                double off = i == 0 && (wave == 0) == guest ? t + 1.6 : t + 0.01;
                                rows.Add((off, New(off, "went", "a" + id, Session.N(x), Session.N(y))));
                            }
                            for (int i = 1; i <= (odd ? last : 7); i++)
                            {
                                double at = t + 0.005 + (i - 1) * (odd ? 0.06 + slower * 0.001 : 0.06);
                                rows.Add((at, New(at, "again", (900 + wave * 10 + i).ToString(), "-", "FrostLancerIceWave", Session.N(x + way * i), Session.N(y + (odd && i == 3 ? shift : 0)), i.ToString())));
                            }
                        }
                        foreach (var row in rows.OrderBy(r => r.T)) list.Add(row.Row);
                    }
                });
                string all = string.Join(" | ", c.Mismatches.Where(m => m.Text.Contains("FrostLancerIceWave")).Select(m => m.Text));
                T.Check(told == "" ? all == "" : all.Contains(told), $"{what}: {all}");
            }
        }

        // Two Dragon Stomps in a row, 1.507 s of silence between them on the host and 1.500 on the guest (spells-earth+fps120 2026-12-31_21-57-32, 219.4 s).
        [Test]
        private static void TwoCastsInARowAreTwoWaves()
        {
            foreach (var (what, silence, pieces, told) in new[]
            {
                ("as recorded", 1.500, 12, ""), ("alike", 1.507, 12, ""), ("the second one lacks two", 1.500, 10, "had 12 pieces on the host and 10 on the guest"), ("the second one has two more", 1.500, 14, "had 12 pieces on the host and 14 on the guest"),
            })
            {
                var c = Compare(s =>
                {
                    foreach (var (list, gap, count) in new[] { (s.Host, 1.507, 12), (s.Guest, silence, pieces) })
                    {
                        for (int i = 0; i < 10; i++) list.Add(New(60 + i * 0.08, "again", (900 + i).ToString(), "w0", "UseDragonStomp", Session.N(100 + i), "100.00", (i + 1).ToString()));
                        for (int i = 0; i < count; i++) list.Add(New(60.72 + gap + i * 0.08, "again", (920 + i).ToString(), "w0", "UseDragonStomp", Session.N(100 + i), "100.00", (i + 1).ToString()));
                    }
                });
                string all = string.Join(" | ", c.Mismatches.Where(m => m.Kind == "again").Select(m => m.Text));
                T.Check(told == "" ? all == "" : all.Contains(told), $"{what}: {all}");
            }
        }

        // A super lancer's hundred lances (playthrough-rush 2026-12-28_17-59-04, 354.2 s): each thrust is near some thrust of the host's.
        [Test]
        private static void AQuickSeriesIsComparedInOrder()
        {
            foreach (var (swapped, cut, told) in new[] { (false, false, false), (true, false, true), (true, true, false) })
            {
                var c = Compare(s =>
                {
                    for (int i = 0; i < 6; i++)
                    {
                        string Across(int nth) => Session.N(100 + nth % 2 * 2.4);
                        s.Host.Add(New(50 + i * 0.05, "atk", (900 + i).ToString(), "-", "TestLances", Across(i), "100.00"));
                        if (cut && i == 5) continue; // a blow
                        s.Guest.Add(New(50 + i * 0.05, "atk", (900 + i).ToString(), "-", "TestLances", Across(swapped && i > 3 ? i + 1 : i), "100.00"));
                    }
                });
                string? line = c.Warnings.Find(w => w.Contains("quick series"));
                T.Check(told ? line != null && line.Contains("TestLances 1x (6 strikes, one 2.4 units apart") : line == null, $"{swapped} {cut}: {line}");
            }
        }

        // A lightning boss's drums (attack-meets 2026-12-28_04-33-27, 479.1 s): two at one moment, in another order.
        [Test]
        private static void ManyStreamsAtOnceAreNoSeries()
        {
            var c = Compare(s =>
            {
                for (int i = 0; i < 40; i++)
                {
                    s.Host.Add(New(50 + i / 2 * 0.05, "atk", (900 + i).ToString(), "-", "TestDrum", Session.N(100 + i % 2 * 14), "100.00"));
                    s.Guest.Add(New(50 + i / 2 * 0.05, "atk", (900 + i).ToString(), "-", "TestDrum", Session.N(114 - i % 2 * 14), "100.00"));
                }
            });
            T.Check(!c.Warnings.Any(w => w.Contains("quick series")), "their order says nothing");
        }

        [Test]
        private static void HowLoudAndHowHighIsJudged()
        {
            // The game rolls a pitch from 0.8 to 1.2, and of two in one moment nobody knows which is which.
            foreach (var (loud, high, another, told) in new[] { ("-1.00", "1.10", false, ""), ("0.30", "1.00", false, "loudness"), ("-1.00", "1.60", false, "pitch"), ("-", "-", false, ""), ("-1.00", "1.20", false, ""), ("0.30", "1.00", true, "") })
            {
                var c = Compare(s =>
                {
                    s.Host.Add(New(50, "snd", "900", "Test", "100.00", "100.00", "1", "0", "0", "-1.00", "0.90"));
                    s.Guest.Add(New(50, "snd", "900", "Test", "100.00", "100.00", "1", "0", "0", loud, high));
                    if (another) foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(50.4, "snd", "901", "Test", "100.00", "100.00", "1", "0", "0", "-1.00", "0.90"));
                });
                string line = string.Join(" | ", c.Mismatches.Where(m => m.Text.Contains("sound Test had")).Select(m => m.Text));
                T.Check(told == "" ? line == "" : line.Contains("had the " + told), $"{loud} {high} {another}: {line}");
            }
        }

        // Two wizards that arrive in one frame on the guest, and in two on the host: the guest's recorder leaves the second effect out and says so (kind "hid").
        [Test]
        private static void WhatTheRecorderLeftOutCounts()
        {
            foreach (bool leftOut in new[] { true, false })
            {
                var c = Compare(s =>
                {
                    for (int i = 0; i < 8; i++)
                    {
                        double t = 45 + 1.5 * i;
                        s.Host.Add(New(t, "cos", (900 + i).ToString(), "TeleportEffect", "24.00", "-22.00", "1.00", "90", "4-4-4-4", "OverlayDoodad"));
                        s.Host.Add(New(t + 0.2, "cos", (920 + i).ToString(), "TeleportEffect", "25.00", "-22.00", "1.00", "90", "4-4-4-4", "OverlayDoodad"));
                        s.Guest.Add(New(t + 0.25, "cos", (900 + i).ToString(), "TeleportEffect", "24.00", "-22.00", "1.00", "90", "4-4-4-4", "OverlayDoodad"));
                        if (leftOut) s.Guest.Add(New(t + 0.25, "hid", "-", "TeleportEffect", "25.00", "-22.00"));
                    }
                });
                T.Check(c.Mismatches.Any(m => m.Text.Contains("times on the host")) != leftOut, $"left out {leftOut}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // last-shots-1 at 120 pictures a second, 2026-12-31_15-15-40, 81.2 s: three throws, 7 sounds each on the host and 5 on the guest, whose boomerang was held back and ended with the host's.
        [Test]
        private static void ABoomerangThatWasHeldBackSoundsLessOften()
        {
            foreach (var (what, state, later, endsLater, spins, another, wrong) in new[]
            {
                ("as recorded", "FlameArcherFireBoomerang", 0.21, 0.014, 5, false, false), ("it was not held", "", 0.21, 0.014, 5, false, true), ("another state was held", "Attack", 0.21, 0.014, 5, false, true),
                ("it began with the host's", "FlameArcherFireBoomerang", 0.0, 0.014, 5, false, true), ("it ended later, so it had the time", "FlameArcherFireBoomerang", 0.21, 0.21, 5, false, true),
                ("it sounded less than it had time for", "FlameArcherFireBoomerang", 0.21, 0.014, 3, false, true), ("another one flew too", "FlameArcherFireBoomerang", 0.21, 0.014, 5, true, true),
            })
            {
                var c = Compare(s =>
                {
                    for (int i = 0; i < 3; i++)
                    {
                        double t = 45 + 3 * i;
                        string shot = (950 + i).ToString(), archer = (30 + i).ToString();
                        if (state != "") s.Guest.Add(New(t - 0.4, "held", archer, state));
                        foreach (var (side, began, ended, sounds) in new[] { (s.Host, t, t + 1.048, 7), (s.Guest, t + later, t + 1.048 + endsLater, spins) })
                        {
                            side.Add(New(began, "prj", shot, "e" + archer, "FireBoomerang", "24.00", "-22.00", "4-4-4-4", "Effect"));
                            for (int n = 0; n < sounds; n++) side.Add(New(began + 0.009 + 0.171 * n, "snd", (960 + 10 * i + n).ToString(), "FireSpinLoop", "24.00", "-22.00", "1", "0", "0", "-1.00", "1.00"));
                            side.Add(New(ended, "went", "p" + shot, "24.00", "-22.00"));
                            if (!another) continue;
                            side.Add(New(began + 0.1, "prj", "99" + i, "e40", "FireBoomerang", "24.00", "-22.00", "4-4-4-4", "Effect"));
                            side.Add(New(ended + 0.1, "went", "p99" + i, "24.00", "-22.00"));
                        }
                    }
                });
                T.Check(c.Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("FireSpinLoop") && m.Text.Contains("times on the host")) == wrong, $"{what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // last-shots-1 at 120 pictures a second, 2026-12-31_16-08-43, 298.2 s: three times a super rogue hid and called two rogues above a pit, which hid for 5 ms and fell.
        [Test]
        private static void RoguesThatFellAsTheyHidAreNotMissing()
        {
            foreach (var (what, hidMs, guestHeardOfIt, madeAt, wrong) in new[]
            {
                ("as recorded", 5, false, 34.0, false), ("they hid for long", 400, false, 34.0, true), ("the guest heard that they hid", 5, true, 34.0, true), ("they were made elsewhere", 5, false, 60.0, true),
            })
            {
                var c = Compare(s =>
                {
                    for (int i = 0; i < 3; i++)
                    {
                        double t = 45 + 3.7 * i;
                        foreach (var side in new[] { s.Host, s.Guest })
                        {
                            side.Add(New(t, "snd", (900 + 10 * i).ToString(), "RogueStealth", "24.00", "-22.00", "1", "0", "0", "-1.00", "1.00"));
                            for (int k = 0; k < 2; k++)
                            {
                                string rogue = (60 + 2 * i + k).ToString(), y = k == 0 ? "-22.00" : "-10.00";
                                side.Add(New(t + 0.002, "esp", rogue, "Rogue", Session.N(madeAt), y));
                                side.Add(New(t + 0.002, "est", rogue, "Idle"));
                                if (side == s.Host || guestHeardOfIt) side.Add(New(t + 0.010, "est", rogue, "Stealth"));
                                if (side == s.Host) side.Add(New(t + 0.010, "snd", (901 + 10 * i + k).ToString(), "RogueStealth", "34.00", y, "1", "0", "0", "-1.00", "1.00"));
                                side.Add(New(t + 0.010 + hidMs / 1000.0, "est", rogue, "Fall"));
                            }
                        }
                    }
                });
                T.Check(c.Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("RogueStealth") && m.Text.Contains("times on the host")) == wrong, $"{what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // Twenty bursts of lightning on the guest where the host had none (arcana-meets-1 2026-12-28_16-59-22), and a guest that shows two of eight.
        [Test]
        private static void HowManyIsJudged()
        {
            foreach (var (what, kind, hosts, guests, apartMs, wrong) in new[]
            {
                ("as many", "cos", 8, 8, 1500, false), ("two of ten missing", "cos", 10, 8, 1500, false), ("most missing", "cos", 10, 2, 1500, true), ("shown twice", "snd", 8, 16, 1500, true),
                ("one for three in a frame", "snd", 24, 8, 0, false), // three cries of one moment
            })
            {
                var c = Compare(s =>
                {
                    Fill(s.Host, hosts);
                    Fill(s.Guest, guests);
                });
                T.Check(c.Mismatches.Any(m => m.Kind == kind && m.Text.Contains("times on the host")) == wrong, $"{what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");

                // Eight moments, 1.5 s from one to the next. What is beyond them stands beside them, or in the same moment.
                void Fill(System.Collections.Generic.List<Ev> screen, int count)
                {
                    for (int i = 0; i < count; i++)
                    {
                        double at = 40 + i % 10 * 1.0 + (i >= 10 ? 0.5 : 0);
                        if (apartMs == 0) at = 40 + i % 8 * 1.5;
                        string key = (900 + i).ToString();
                        screen.Add(kind == "cos" ? New(at, kind, key, "Test", "100.00", "100.00") : New(at, kind, key, "Test", "100.00", "100.00", "1", "0", "0", "-1.00", "1.00"));
                    }
                }
            }
        }

        // versus-match-chaos 2027-01-01_06-12-12, 45.9 s: eight casts that both have, and four that only the guest's screen threw, three puffs each.
        [Test]
        private static void PuffsOfShotsThatWereTakenBackAreNotCounted()
        {
            foreach (var (what, taken, wrong) in new[] { ("as recorded", 4, false), ("nothing was taken back", 0, true), ("one of them was", 1, true) })
            {
                var c = Compare(s =>
                {
                    for (int cast = 0; cast < 12; cast++)
                    {
                        double at = 40 + cast * 1.5, x = 100 + cast * 10;
                        for (int i = 0; i < 3; i++)
                        {
                            string place = (x + 1.7 * i).ToString(System.Globalization.CultureInfo.InvariantCulture);
                            foreach (var screen in cast < 8 ? new[] { s.Host, s.Guest } : new[] { s.Guest })
                            {
                                screen.Add(New(at, "atk", (9000 + cast * 3 + i).ToString(), "w1", "UseIceChakram", place, "100.00"));
                                screen.Add(New(at, "cos", (9500 + cast * 3 + i).ToString(), "SnowEmitter", place, "100.00", "1.00", "90", "4-4-4-3", "Actor"));
                            }
                            if (cast >= 12 - taken) s.Guest.Add(New(at + 0.002, "gone", "w1", "IceChakramPlayer1", "UseIceChakram", "0.00", "1"));
                        }
                    }
                });
                T.Check(c.Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("times on the host")) == wrong, $"{what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // helpers-1 2026-12-30_06-37-20, 104.1 s: the host's five shots met the enemy in one frame, those of the guest's minion, which the test had held up, one after the other.
        [Test]
        private static void AVolleyThatTheTestHeldUpIsHeardShotByShot()
        {
            foreach (var (what, told, guestsBlows, guestsSounds, wrong) in new[]
                { ("as recorded", true, 4, 3, false), ("the test says nothing", false, 4, 3, true), ("more blows than on the host", true, 6, 3, true), ("sounds without a blow", true, 2, 3, true) })
            {
                var c = Compare(s =>
                {
                    for (int volley = 0; volley < 8; volley++)
                    {
                        double at = 40 + volley * 1.5;
                        if (told) s.Guest.Add(New(at - 0.2, "apart", "step", "1", "1", "the minion strikes later"));
                        for (int i = 0; i < 5; i++) s.Host.Add(New(at, "hit", "e3", "7", "0", "w1"));
                        for (int i = 0; i < guestsBlows; i++) s.Guest.Add(New(at + 0.2 + i * 0.12, "hit", "e3", "7", "0", "w1"));
                        Sound(s.Host, at, volley * 10);
                        for (int i = 0; i < guestsSounds; i++) Sound(s.Guest, at + 0.2 + i * 0.12, volley * 10 + i);
                    }
                    void Sound(System.Collections.Generic.List<Ev> screen, double at, int nr) =>
                        screen.Add(New(at, "snd", (900 + nr).ToString(), "ImpactWater", "100.00", "100.00", "1", "0", "0", "-1.00", "1.00"));
                });
                T.Check(c.Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("times on the host")) == wrong, $"{what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // feel-100 2026-12-31_04-41-14: both wizards dash nine times, 270 ms apart on the host; on the guest the second one's comes the given time after the first's.
        [Test]
        private static void TheGameSoundsNothingTwiceInOneMoment()
        {
            foreach (var (what, kind, apart, hasAttack, sounds, firstSounds, wrong) in new[]
            {
                ("a sound in the game's silence", "snd", 0.048, true, false, true, false),
                ("an effect of the same moment", "cos", 0.048, true, false, true, false),
                ("after the silence, and it sounds", "snd", 0.080, true, true, true, false),
                ("after the silence, without a sound", "snd", 0.090, true, false, true, true),
                ("the guest never had that dash", "snd", 0.048, false, false, true, true),
                ("neither of them sounds", "snd", 0.048, true, false, false, true),
                ("far apart", "snd", 0.270, true, false, true, true),
            })
            {
                var c = Compare(s =>
                {
                    for (int i = 0; i < 9; i++)
                    {
                        double at = 40 + 1.5 * i;
                        Dash(s.Host, at, "w0", i * 4, true);
                        Dash(s.Host, at + 0.27, "w1", i * 4 + 1, true);
                        Dash(s.Guest, at + 0.1, "w0", i * 4, firstSounds || i == 0);
                        if (hasAttack) Dash(s.Guest, at + 0.1 + apart, "w1", i * 4 + 1, sounds);
                    }
                    void Dash(System.Collections.Generic.List<Ev> screen, double at, string who, int nr, bool shown)
                    {
                        screen.Add(New(at, "atk", (900 + nr).ToString(), who, "Dash", "100.00", "100.00"));
                        if (shown) screen.Add(kind == "cos" ? New(at, kind, (900 + nr).ToString(), "Test", "100.00", "100.00") : New(at, kind, (900 + nr).ToString(), "Test", "100.00", "100.00", "1", "0", "0", "-1.00", "1.00"));
                    }
                });
                T.Check(c.Mismatches.Any(m => m.Kind == kind && m.Text.Contains("times on the host")) == wrong, $"{what}: {string.Join(" | ", c.Mismatches.Where(m => m.Kind == kind).Select(m => m.Text))}");
            }
        }

        // own-hud-4p at 120 pictures a second 2026-12-31_17-13-11, 16.2 s: the arcs of four wizards at one enemy.
        [Test]
        private static void EndsOfShotsThatFallTogetherSoundOnce()
        {
            foreach (var (what, apart, ends, wrong) in new[]
                { ("in the game's silence", 0.040, true, false), ("the other screen has no such end", 0.040, false, true), ("after the silence, and it sounds not", 0.090, true, true) })
            {
                var c = Compare(s =>
                {
                    for (int i = 0; i < 9; i++)
                    {
                        double at = 40 + 1.5 * i;
                        End(s.Guest, at, "w0", i * 2, true);
                        End(s.Guest, at + 0.2, "w1", i * 2 + 1, true);
                        End(s.Host, at + 0.1, "w0", i * 2, true);
                        if (ends) End(s.Host, at + 0.1 + apart, "w1", i * 2 + 1, false);
                    }
                    void End(System.Collections.Generic.List<Ev> screen, double at, string who, int nr, bool sounds)
                    {
                        string id = (900 + nr).ToString();
                        screen.Add(New(at - 0.4, "prj", id, who, "Arc", "100.00", "104.00", "4-4-4-4", "Effect"));
                        screen.Add(New(at, "went", "p" + id, "100.00", "100.00"));
                        if (sounds) screen.Add(New(at, "snd", id, "TestEnd", "100.00", "100.00", "1", "0", "0", "-1.00", "1.00"));
                    }
                });
                T.Check(c.Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("times on the host")) == wrong, $"{what}: {string.Join(" | ", c.Mismatches.Where(m => m.Kind == "snd").Select(m => m.Text))}");
            }
        }

        // feel-100 2026-12-29_22-46-06, 19.7 s: the recorder writes an effect of one name at one spot once in 0.1 s, and says "hid" of the next. The flames of a series of
        // fire arcs came 105 ms after each other on the host, and 99 on the guest.
        [Test]
        private static void AFlameThatTheRecorderLeftOutIsCounted()
        {
            foreach (var (what, guestsMs, told, thrown, wrong) in new[]
                { ("as it was played", 99, true, 12, false), ("the recording does not say it", 99, false, 12, true), ("half of them were missing", 105, true, 6, true), ("half were missing, fast", 99, true, 6, true) })
            {
                var c = Compare(s =>
                {
                    for (int row = 0; row < 4; row++)
                        for (int i = 0; i < 12; i++)
                        {
                            Burst(s.Host, 40 + 5 * row + i * 0.105, row * 12 + i, false);
                            if (i < thrown) Burst(s.Guest, 40 + 5 * row + i * guestsMs / 1000.0, row * 12 + i, guestsMs < 100 && i % 2 == 1);
                        }

                    void Burst(System.Collections.Generic.List<Ev> screen, double at, int nr, bool leftOut)
                    {
                        if (!leftOut) screen.Add(New(at, "cos", (900 + nr).ToString(), "Test", "100.00", "100.00"));
                        else if (told) screen.Add(New(at, "hid", "-", "Test", "100.00", "100.00"));
                    }
                });
                T.Check(c.Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("times on the")) == wrong, $"{what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // spells-lightning 2026-12-29_18-37-24: a blow every 0.1 s. By one frame the host's cries were many moments and the guest's one.
        [Test]
        private static void ARhythmAtTheEdgeOfAMomentIsNoDifference()
        {
            foreach (var (what, hostsMs, guestsMs, everyOther, wrong) in new[]
                { ("as recorded", 104, 99, false, false), ("the other way round", 99, 104, false, false), ("every other one is missing", 104, 104, true, true), ("half as many, slower", 160, 160, true, true) })
            {
                var c = Compare(s =>
                {
                    for (int row = 0; row < 3; row++)
                        for (int i = 0; i < 12; i++)
                        {
                            Cry(s.Host, 40 + 5 * row + i * hostsMs / 1000.0, row * 12 + i);
                            Cry(s.Host, 40.002 + 5 * row + i * hostsMs / 1000.0, 100 + row * 12 + i); // two blows of one frame cry twice there
                            if (!everyOther || i % 2 == 0) Cry(s.Guest, 40 + 5 * row + i * guestsMs / 1000.0, row * 12 + i);
                        }
                });
                T.Check(c.Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("times on the")) == wrong, $"{what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }

            // The guard for every rhythm: the same blows, a frame earlier or later, are never too many.
            var told = new System.Collections.Generic.List<int>();
            foreach (int every in new[] { 33, 50, 67, 83, 100, 117, 133, 150, 200 })
            {
                var c = Compare(s =>
                {
                    for (int row = 0; row < 3; row++)
                        for (int i = 0; i < 12; i++)
                        {
                            for (int twice = 0; twice < 2; twice++) Cry(s.Host, 40 + 5 * row + i * (every + 3) / 1000.0 + twice * 0.002, 100 * twice + row * 12 + i);
                            Cry(s.Guest, 40 + 5 * row + i * (every - 2) / 1000.0, row * 12 + i);
                        }
                });
                if (c.Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("times on the"))) told.Add(every);
            }
            T.Check(told.Count == 0, $"told at a rhythm of {string.Join(", ", told)} ms");

            static void Cry(System.Collections.Generic.List<Ev> screen, double at, int i) =>
                screen.Add(New(at, "snd", (900 + i).ToString(), "Test", "100.00", "100.00", "1", "0", "0", "-1.00", "1.00"));
        }

        // hit-count 2026-12-28_21-51-09: a guest hears a blow of the host's 0.15 s later. Where a stage begins to load between the two, only one of them is asked.
        [Test(Long = true)]
        private static void TheEdgeOfAStageCutsNoPairApart()
        {
            foreach (bool also in new[] { true, false })
            {
                int wrong = 0;
                for (double at = 58; at < 69; at += 0.1)
                {
                    var c = Compare(s =>
                    {
                        for (int i = 0; i < 8; i++)
                        {
                            string x = (100 + 5 * i).ToString() + ".00";
                            s.Guest.Add(New(at - 0.15, "snd", (900 + i).ToString(), "Test", x, "100.00", "1", "0", "0", "-1.00", "1.00"));
                            if (also) s.Host.Add(New(at, "snd", (900 + i).ToString(), "Test", x, "100.00", "1", "0", "0", "-1.00", "1.00"));
                            else if (i == 0) s.Host.Add(New(at, "snd", "900", "Test", "100.00", "100.00", "1", "0", "0", "-1.00", "1.00"));
                        }
                    });
                    if (c.Mismatches.Any(m => m.Text.Contains("times on the host"))) wrong++;
                }
                T.Check(also ? wrong == 0 : wrong > 20, $"also on the host {also}: {wrong} of 110 times");
            }
        }

        // held-casts 2026-12-29_04-33-05: the guest's arm comes up 0.35 s later in each cast, as the test wants it, and a ball crackles only in a raised arm.
        [Test]
        private static void ABallCracklesLaterInASlowedArm()
        {
            foreach (var (what, says, later, wrong) in new[]
                { ("as recorded", true, 0.35, false), ("nobody slowed it", false, 0.35, true), ("it never crackled there", true, 9.0, true), ("fewer after it was up too", true, -0.35, true) })
            {
                var c = Compare(s =>
                {
                    foreach (var screen in new[] { s.Host, s.Guest }) screen.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T >= Session.T0 + 43000 && e.T <= Session.T0 + 52000); // what it does otherwise
                    for (int cast = 0; cast < 5; cast++)
                        foreach (var screen in new[] { s.Host, s.Guest })
                        {
                            double at = 44 + 1.5 * cast;
                            bool guest = screen == s.Guest;
                            screen.Add(New(at, "wst", "1", "ShootBallLightning", "ShootBallLightning"));
                            screen.Add(New(at + 1.1, "wst", "1", "Idle", ""));
                            if (guest && says) screen.Add(New(at, "apart", "arm", "1", "1"));
                            for (double t = 0.15; t < 0.95; t += 0.12)
                                if (!guest || (later > 0 ? t >= 0.15 + later : t < 0.95 + later))
                                    screen.Add(New(at + t, "snd", (1000 + 100 * cast + (int)(100 * t)).ToString(), "BallLightningLoop", "100.00", "100.00", "1", "0", "0", "-1.00", "1.00"));
                        }
                });
                T.Check(c.Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("times on the host") || m.Text.Contains("none on the guest") || m.Text.Contains("on the guest not")) == wrong, $"{what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text).Take(4))}");
            }
        }

        // spells-lightning 2026-12-29_14-41-11, 60.9 s.
        [Test]
        private static void AClaymoreHumsOnceUntilTheWordIsThere()
        {
            foreach (var (what, hum, guestStrikes, hostStrikes, hostCasts, wrong) in new[]
                { ("as recorded", 0.015, 0.019, 0.016, true, false), ("a little later", 0.016, 0.050, 0.016, true, false), ("it never strikes", 0.015, 9.0, 0.016, true, true),
                  ("it hums long after it was made", 0.2, 0.22, 0.016, true, true), ("the host's flew on and hummed nowhere", 0.015, 0.019, 0.4, true, true), ("the host cast none", 0.015, 0.019, 0.016, false, true) })
            {
                var c = Compare(s =>
                {
                    s.Guest.Add(New(45, "prj", "9001", "w0", "BoltClaymore", "100.00", "100.00"));
                    s.Guest.Add(New(45 + hum, "snd", "9002", "BallLightningLoop", "100.10", "100.00", "1", "0", "0", "-1.00", "1.00"));
                    s.Guest.Add(New(45 + guestStrikes, "snd", "9003", "BoltClaymore", "100.10", "100.00", "1", "0", "0", "-1.00", "1.00"));
                    if (hostCasts) s.Host.Add(New(45, "prj", "9001", "w0", "BoltClaymore", "100.00", "100.00"));
                    s.Host.Add(New(45 + hostStrikes, "snd", "9003", "BoltClaymore", "100.10", "100.00", "1", "0", "0", "-1.00", "1.00"));
                });
                T.Check(c.Mismatches.Any(m => m.Text.Contains("sound BallLightningLoop")) == wrong, $"{what}: {string.Join(" | ", c.Mismatches.Select(c.Sentence))}");
            }
        }

        // spells-lightning 2027-01-01_21-37-41, 222.4 s: the guest's own wizard was 46 ms ahead of the host's, so its claymore stood that much longer before the word could come.
        [Test]
        private static void AnOwnClaymoreAheadOfTheHostsHumsUntilTheWordIsThere()
        {
            foreach (var (what, owner, hostMakes, hostStrikes, guestHums, guestStrikes, wrong) in new[]
                { ("as recorded", "w1", 0.046, 0.062, 0.016, 0.066, false), ("the word was long there", "w1", 0.046, 0.062, 0.016, 0.262, true), ("as late as the word can be", "w1", 0.046, 0.062, 0.016, 0.180, false), ("a friend's is not ahead", "w0", 0.046, 0.062, 0.016, 0.180, true),
                  ("the host's had its first picture too", "w1", 0.046, 0.146, 0.016, 0.150, true), ("it hummed again", "w1", 0.146, 0.162, 0.120, 0.166, true) })
            {
                var c = Compare(s =>
                {
                    s.Guest.Add(New(45, "prj", "9001", owner, "BoltClaymore", "100.00", "100.00"));
                    s.Guest.Add(New(45 + guestHums, "snd", "9002", "BallLightningLoop", "100.10", "100.00", "1", "0", "0", "-1.00", "1.00"));
                    s.Guest.Add(New(45 + guestStrikes, "snd", "9003", "BoltClaymore", "100.10", "100.00", "1", "0", "0", "-1.00", "1.00"));
                    s.Host.Add(New(45 + hostMakes, "prj", "9001", owner, "BoltClaymore", "100.00", "100.00"));
                    s.Host.Add(New(45 + hostStrikes, "snd", "9003", "BoltClaymore", "100.10", "100.00", "1", "0", "0", "-1.00", "1.00"));
                });
                T.Check(c.Mismatches.Any(m => m.Text.Contains("sound BallLightningLoop")) == wrong, $"{what}: {string.Join(" | ", c.Mismatches.Select(c.Sentence))}");
            }
        }

        // rooms-lightning-2 2026-12-28_15-05-25, 27.4 s: the test killed the orbs in the frame after they had begun to load.
        [Test]
        private static void WhatDiedAsItBeganIsNotMissing()
        {
            foreach (bool dies in new[] { false, true })
            {
                var c = Compare(s =>
                {
                    for (int i = 0; i < 9; i++)
                    {
                        string enemy = (900 + i).ToString();
                        s.Host.Add(New(45 + i, "est", enemy, "Attack"));
                        s.Host.Add(New(45 + i, "snd", enemy, "Test", "100.00", "100.00", "1", "0", "0", "-1.00", "1.00"));
                        if (dies) s.Host.Add(New(45.015 + i, "est", enemy, "Dead"));
                    }
                });
                T.Check(c.Mismatches.Any(m => m.Text.Contains("9 times on the host")) != dies, $"dies {dies}");
            }
        }

        // playthrough-hard 2026-12-28_18-30-35, 1082.6 s: seven erasers in one frame, on one guest without a flicker until all began in one frame.
        [Test]
        private static void ErasersWhoseClockAnotherHasAreMute()
        {
            foreach (var (what, muted, again, wrong) in new[]
            {
                ("all as on the host", 0, true, false), ("all mute, and then all at once", 7, true, false),
                ("four of them mute beside three that are not", 4, true, true), ("mute for good", 7, false, true)
            })
            {
                foreach (string kind in new[] { "snd", "cos" })
                {
                    var c = Compare(s =>
                    {
                        foreach (var screen in new[] { s.Host, s.Guest })
                            for (int n = 0; n < 7; n++)
                            {
                                string x = (100 + 5 * n).ToString() + ".00";
                                screen.Add(New(50, "prj", (800 + n).ToString(), "e900", "ChaosEraser", x, "100.00"));
                                for (int i = 0; i < 20; i++)
                                {
                                    double at = 50.016 + 0.125 * i;
                                    bool mute = screen == s.Guest && n < muted && (!again || at < 51.5);
                                    if (mute) continue;
                                    int id = 1000 + 100 * n + i;
                                    screen.Add(New(at, "snd", id.ToString(), "ChaosLightningCrackle", x, "100.00", "1", "0", "0", "-1.00", "1.00"));
                                    screen.Add(New(at, "cos", id.ToString(), "ChaosLightningBurst", x, "100.00"));
                                }
                            }
                    });
                    T.Check(c.Mismatches.Any(m => m.Kind == kind && m.Text.Contains("times on the host")) == wrong, $"{kind}, {what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text).Take(3))}");
                }
            }
        }

        [Test]
        private static void ATestThatSetsThingsApartIsOnlyTold()
        {
            foreach (string scenario in new[] { "arcana-meets-1", "floors" })
            {
                var c = Compare(s =>
                {
                    s.Scenario = scenario;
                    for (int i = 0; i < 10; i++) s.Host.Add(New(45 + i, "cos", (900 + i).ToString(), "Test", "100.00", "100.00"));
                    for (int i = 0; i < 2; i++) s.Guest.Add(New(45 + i, "cos", (900 + i).ToString(), "Test", "100.00", "100.00"));
                });
                bool judged = c.Mismatches.Any(m => m.Text.Contains("times on the host"));
                T.Check(judged == (scenario == "floors") && judged != c.Warnings.Any(w => w.Contains("one screen had more of")), scenario);
            }
        }

        [Test]
        private static void ABigTextStandsAsLong()
        {
            foreach (var (gone, wrong) in new[] { (53.2, false), (51.0, true), (56.0, true) })
            {
                var c = Compare(s =>
                {
                    foreach (var screen in new[] { s.Host, s.Guest })
                    {
                        screen.Add(New(50, "cos", "900", "Text", "0.00", "0.00"));
                        screen.Add(New(screen == s.Host ? 53 : gone, "went", "c900", "0.00", "0.00"));
                    }
                });
                T.Check(c.Mismatches.Any(m => m.Kind == "cos" && m.Text.StartsWith("text Text stood")) == wrong, $"until {gone}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // tutorial-path-3p 2026-12-29_16-18-09, 84.3 s. Four notes at once every 2 s, each for a second, and each screen looks once a second at a moment of its own.
        [Test]
        private static void ShortNotesSeenAtOtherMomentsAreNoDifference()
        {
            foreach (var (what, stuck, lost, clean) in new[] { ("as recorded", 0, false, true), ("two stay on the guest", 2, false, false), ("one never came", 0, true, false) })
            {
                var c = Compare(s =>
                {
                    for (int round = 0; round < 8; round++)
                    {
                        double at = 44 + 2 * round;
                        foreach (var side in new[] { s.Host, s.Guest })
                            for (int i = 0; i < 4; i++)
                                if (!(lost && side == s.Guest && round == 3 && i == 1)) side.Add(New(at + 0.1 * i, "cos", (900 + 4 * round + i).ToString(), "Note", 3 * i + ".00", "2.00"));
                        s.Host.Add(New(at + 0.2, "lit", "Note", "3"));
                        s.Host.Add(New(at + 1.2, "lit", "Note", "1"));
                        s.Guest.Add(New(at + 0.9, "lit", "Note", (4 + stuck).ToString()));
                        s.Guest.Add(New(at + 1.9, "lit", "Note", stuck.ToString()));
                    }
                    s.Host.Add(New(60.2, "lit", "Note", "0"));
                });
                T.Check(c.Mismatches.Any(m => m.Kind == "lit") == !clean, $"{what}: {string.Join(" | ", c.Mismatches.Where(m => m.Kind == "lit").Select(m => m.Text))}");
                if (!lost) T.Check(c.Excused.Any(e => e.Rule == "ShortOnesSeenAtOtherMoments") == clean, what + ": counted"); // else the stretches beside it still are
            }
        }

        // swing-turn 2026-12-31_09-42-46, 134.4 s. Two fields a second for eight seconds; the guest looks just after they began, the host always between them, and so its recording has no look at all.
        [Test]
        private static void AScreenWhoseLooksSawNoneSaysNothing()
        {
            foreach (var (what, stays, lost, clean) in new[] { ("as recorded", false, false, true), ("one stays on the guest", true, false, false), ("one never came on the host", false, true, false) })
            {
                var c = Compare(s =>
                {
                    s.Host.Add(New(43, "lit", "Other", "0")); // it records such looks
                    for (int round = 0; round < 8; round++)
                        foreach (var side in new[] { s.Host, s.Guest })
                            for (int i = 0; i < 2; i++)
                                if (!(lost && side == s.Host && round == 3 && i == 1)) side.Add(New(44 + round + 0.02 * i, "cos", (900 + 2 * round + i).ToString(), "Field", 3 * i + ".00", "2.00"));
                    s.Guest.Add(New(44.01, "lit", "Field", "1"));
                    s.Guest.Add(New(48.03, "lit", "Field", stays ? "3" : "2"));
                    s.Guest.Add(New(52.05, "lit", "Field", stays ? "1" : "0"));
                });
                T.Check(c.Mismatches.Any(m => m.Kind == "lit") == !clean, $"{what}: {string.Join(" | ", c.Mismatches.Where(m => m.Kind == "lit").Select(m => m.Text))}");
            }
        }

        // attack-meets-4 2027-01-01_17-16-21, 185.4 s. The step lets each state of the last boss and his orbs begin 0.2 s later on the guest, and so do their glows, 0.26 s with the line; and an
        // eraser that took its wizard there after 0.07 s never lit the glow that the host's had after 0.17 s.
        [Test]
        private static void GlowsAfterAStateThatTheTestHeldBackBeganAllTheSame()
        {
            foreach (var (what, held, later, age, aside, stays, clean) in new[]
            {
                ("as recorded", true, 0.0, 0.07, 0.0, false, true), ("no state was held", false, 0.0, 0.07, 0.0, false, false), ("one came later after its state than the host's", true, 0.1, 0.07, 0.0, false, false),
                ("the guest's eraser flew on and lit none", true, 0.0, 0.25, 0.0, false, false), ("the glow lies beside the eraser's way", true, 0.0, 0.07, 1.5, false, false),
                ("two stay on the guest", true, 0.0, 0.07, 0.0, true, false)
            })
            {
                var c = Compare(s =>
                {
                    s.Host.Add(New(43, "lit", "Other", "0")); // it records such looks
                    for (int round = 0; round < 8; round++)
                    {
                        double at = 44 + round, there = at + 0.264;
                        string state = round % 2 == 0 ? "Attack" : "Idle";
                        s.Host.Add(New(at, "est", "900", state));
                        if (held) s.Guest.Add(New(at + 0.06, "held", "900", state));
                        s.Guest.Add(New(there, "est", "900", state));
                        s.Host.Add(New(at, "cos", (900 + round).ToString(), "Glow", "3.00", "2.00"));
                        s.Guest.Add(New(there + (round == 3 ? later : 0), "cos", (900 + round).ToString(), "Glow", "3.00", "2.00"));
                    }
                    foreach (var (side, off, end) in new[] { (s.Host, 47.0, 0.24), (s.Guest, 47.264, age) })
                    {
                        side.Add(New(off, "atk", "950", "-", "Eraser", "9.00", "9.00"));
                        side.Add(New(off + end, "went", "a950", "9.00", "6.00"));
                    }
                    s.Host.Add(New(47.165, "cos", "950", "Glow", (9 + aside).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), "7.00"));
                    s.Guest.Add(New(44.3, "lit", "Glow", stays ? "3" : "1"));
                    s.Guest.Add(New(52.3, "lit", "Glow", stays ? "2" : "0"));
                });
                T.Check(c.Mismatches.Any(m => m.Kind == "lit") == !clean, $"{what}: {string.Join(" | ", c.Mismatches.Where(m => m.Kind == "lit").Select(m => m.Text))}");
            }
        }

        // spells-fire 2026-12-31_02-10-42, 39.0 s. Two minions shoot side by side, 66 ms apart on the host and in one picture on the guest; the recorder writes the host's second puff as left out
        // ("hid") and the guest's not at all. Each screen looks once a second, and here the host's looks always find one and the guest's none.
        [Test]
        private static void PuffsThatTheRecorderLeftOutBeganAllTheSame()
        {
            foreach (var (what, leftOut, missing, elsewhere, stays, clean) in new[]
            {
                ("as recorded", true, -1, false, false, true), ("the host never said that it left them out", false, -1, true, false, false), ("three volleys never came on the guest", true, 8, false, false, false),
                ("the second ones lie elsewhere on the host", true, -1, true, false, false), ("one stays on the host", true, -1, false, true, false)
            })
            {
                var c = Compare(s =>
                {
                    for (int i = 0; i < 24; i++)
                    {
                        double at = 44 + 0.5 * i;
                        s.Host.Add(New(at, "cos", (900 + i).ToString(), "Puff", "3.00", "2.00"));
                        if (leftOut) s.Host.Add(New(at + 0.066, "hid", "-", "Puff", elsewhere ? "4.20" : "3.00", "2.00"));
                        if (missing < 0 || i < missing || i > missing + 2) s.Guest.Add(New(at + 0.15, "cos", (900 + i).ToString(), "Puff", "3.00", "2.00"));
                        if (!leftOut && elsewhere) s.Guest.Add(New(at + 0.216, "hid", "-", "Puff", "4.20", "2.00"));
                    }
                    s.Host.Add(New(44.1, "lit", "Puff", stays ? "6" : "1"));
                    s.Host.Add(New(stays ? 56.2 : 51.2, "lit", "Puff", "0"));
                    s.Guest.Add(New(43.5, "lit", "Puff", "1"));
                    s.Guest.Add(New(44.05, "lit", "Puff", "0"));
                    s.Guest.Add(New(46.2, "lit", "Puff", "2"));
                    s.Guest.Add(New(47.2, "lit", "Puff", "0"));
                });
                T.Check(c.Mismatches.Any(m => m.Kind == "lit") == !clean, $"{what}: {string.Join(" | ", c.Mismatches.Where(m => m.Kind == "lit").Select(m => m.Text))}");
            }
        }

        // attack-meets-1 2026-12-29_17-54-13, 226.0 s: the summoner walked on for 116 ms and was killed. Its copy began to walk 0.2 s later and died 15 ms after that.
        [Test]
        private static void ACopyThatDiedAsItBeganItsLastStateIsNoDifference()
        {
            foreach (var (what, state, late, left, next, clean) in new[]
            {
                ("as recorded", "Chase", 0.204, 0.015, "Dead", true), ("never", "", 0.204, 0.015, "Dead", false), ("another one", "Roam", 0.204, 0.015, "Dead", false),
                ("hit instead", "Chase", 0.204, 0.015, "Hurt", false), ("too late", "Chase", 0.560, 0.015, "Dead", false)
            })
            {
                var c = Compare(s =>
                {
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        side.Add(New(48, "esp", "900", "EarthSummoner", "3.00", "4.00"));
                        side.Add(New(48, "est", "900", "Idle"));
                    }
                    s.Host.Add(New(49, "est", "900", "EarthSummonerMinion"));
                    s.Host.Add(New(50.037, "est", "900", "Chase"));
                    s.Host.Add(New(50.153, "est", "900", "Dead"));
                    s.Host.Add(New(50.154, "edie", "900"));
                    s.Guest.Add(New(49.2, "est", "900", "EarthSummonerMinion"));
                    if (state != "") s.Guest.Add(New(50.037 + late, "est", "900", state));
                    s.Guest.Add(New(50.037 + late + left, "est", "900", next));
                    if (next != "Dead") s.Guest.Add(New(50.1 + late + left, "est", "900", "Dead"));
                    s.Guest.Add(New(50.11 + late + left, "edie", "900"));
                });
                T.Check(!c.Mismatches.Any(m => m.Kind == "est") == clean, $"{what}: {string.Join(" | ", c.Mismatches.Where(m => m.Kind == "est").Select(m => m.Text))}");
                T.Check(c.Excused.Any(e => e.Rule == "CutShortByItsDeath") == clean, what + ": counted");
            }
        }
    }
}

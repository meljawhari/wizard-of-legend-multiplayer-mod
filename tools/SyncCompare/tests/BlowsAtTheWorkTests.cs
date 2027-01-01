// BlowsAtTheWork.cs: a blow ends a cast in the frame in which it does its work, on one screen just before and on the other just after it.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class BlowsAtTheWorkTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static void Check(string what, bool clean, Session s, string rule, string kind)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == kind).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: {rule} counted, of {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
        }

        // The friend's wizard stands at 3, 2. Its arcana Probe needs 200 ms for its work, 1.5 units on; a blow comes there after 190 ms on the host and after 205 on the guest.
        private const double At = 90, X = 3, Y = 2, Beside = 1.5;
        private const string Slot = "0";

        private sealed class Case
        {
            internal string What = "", Kind = "cos";
            internal bool Clean;
            internal int Needed = 200, HostRan = 190, GuestRan = 205, Others = 6, OthersWithIt = 6, OthersNeeded = 200, GoneAfter = 20;
            internal string HealthHere = "70"; // of the one that it struck, a moment later
            internal bool StunsHere, AnotherDart, Stood, StrikesLater;
            internal double Away = Beside;
            internal bool NumberThere = true, SameNumber = true, StrikesHere, StrikesThere, HostSaysHit = true;
            internal string Ends = "Hurt", Arcana = "UseProbe", Name = "ProbeRing";
        }

        private static Ev Thing(Case c, double t, string id, double away) => c.Kind switch
        {
            "cos" => New(t, "cos", id, c.Name, Session.N(X + away), Session.N(Y), "1.00", "0", "4-4-4-4", "Effect"),
            "snd" => New(t, "snd", id, c.Name, Session.N(X + away), Session.N(Y), "1", "0", "0", "-1.00", "1.00"),
            "prj" => New(t, "prj", id, "w" + Slot, c.Name, Session.N(X + away), Session.N(Y), "4-4-4-4", "Air"),
            "atk" => New(t, "atk", id, "w" + Slot, c.Name, Session.N(X + away), Session.N(Y)),
            _ => throw new ArgumentException(c.Kind),
        };

        private static Session Build(Case c)
        {
            var s = new Session(0);
            foreach (var side in new[] { s.Host, s.Guest })
            {
                side.RemoveAll(e => e.T > Session.T0 + 71000 && (e.Key is "0" or "1" && e.Kind is "wst" or "wiz" or "prj" or "cos" or "atk" || e.Kind is "pic" or "move" or "prj" or "cos"));
                for (double t = 71; t < 98; t += 0.1) side.Add(New(t, "wiz", Slot, Session.N(X), Session.N(Y), "100", "Idle", "1"));
                side.Add(New(71, "wst", Slot, "Idle", "-"));
                for (int i = 0; i < c.Others; i++)
                {
                    double from = 74 + i * 2;
                    side.Add(New(from, "wst", Slot, "UseProbe", "UseProbe"));
                    if (i < c.OthersWithIt)
                    {
                        side.Add(Thing(c, from + c.OthersNeeded / 1000.0, "80" + i, Beside));
                        if (c.Kind is "prj" or "atk") side.Add(New(from + c.OthersNeeded / 1000.0 + 0.3, "went", c.Kind[..1] + "80" + i, "4", "2"));
                    }
                    side.Add(New(from + 0.6, "wst", Slot, "Idle", "-"));
                }
            }
            void Ends(List<Ev> side, int ran, string number)
            {
                double blow = At + ran / 1000.0;
                side.Add(New(At, "wst", Slot, c.Arcana, c.Arcana));
                if (number != "") side.Add(New(blow, "blow", Slot, number, "stuns"));
                side.Add(New(blow, "wst", Slot, c.Ends, "-"));
                side.Add(New(blow + 0.3, "wst", Slot, "Idle", "-"));
            }
            Ends(s.Host, c.HostRan, c.NumberThere ? "900" : "");
            Ends(s.Guest, c.GuestRan, c.NumberThere ? c.SameNumber ? "900" : "901" : "");
            if (c.HostSaysHit) s.Host.Add(New(At + c.HostRan / 1000.0, "hit", "w" + Slot, "5", "0", "e900"));
            s.Guest.Add(Thing(c, At + c.Needed / 1000.0, "899", c.Away));
            if (c.Kind is "prj" or "atk") s.Guest.Add(New(At + (c.GuestRan + c.GoneAfter) / 1000.0, "went", c.Kind[..1] + "899", c.Stood ? Session.N(X + c.Away) : "4", "2"));
            if (c.StrikesLater) s.Guest.Add(New(At + (c.GuestRan + 120) / 1000.0, "hit", "e900", "5", "0", "w" + Slot));
            foreach (var side in new[] { s.Host, s.Guest })
            {
                side.Add(New(80, "esp", "900", "Archer", "4.50", "2.00"));
                side.Add(New(80.1, "est", "900", "Stand"));
                side.Add(New(80.1, "hp", "e900", "70"));
                for (double t = 80.1; t < 98; t += 0.1) side.Add(New(t, "ene", "900", "4.50", "2.00", side == s.Host || t < At + 0.3 ? "70" : c.HealthHere, "Stand"));
            }
            if (c.HealthHere != "70") s.Guest.Add(New(At + 0.3, "hp", "e900", c.HealthHere));
            if (c.StunsHere) s.Guest.Add(New(At + c.Needed / 1000.0 + 0.01, "est", "900", "Hurt"));
            if (c.AnotherDart)
            {
                s.Guest.Add(New(At + (c.GuestRan - 2) / 1000.0, "prj", "898", "w" + Slot, "AirDart", Session.N(X + Beside), Session.N(Y), "4-4-4-4", "Air"));
                s.Guest.Add(New(At + (c.GuestRan + 250) / 1000.0, "went", "p898", "4", "2"));
            }
            if (c.StrikesHere) s.Guest.Add(New(At + c.Needed / 1000.0, "hit", "e900", "5", "0", "w" + Slot));
            if (c.StrikesThere) s.Host.Add(New(At + c.Needed / 1000.0 - 0.02, "hit", "e900", "5", "0", "w" + Slot));
            return s;
        }

        // soak-versus-4p 2026-12-29_22-02-09: 90 of its 236 moments.
        [Test]
        private static void TheWorkOfACastThatABlowEndedInThatFrame()
        {
            foreach (string kind in new[] { "cos", "snd", "prj", "atk" })
                foreach (var c in new[]
                {
                    new Case { What = "as in the runs", Clean = true }, new Case { What = "ice, by the host's record of the hit", NumberThere = false, Ends = "Frozen", Clean = true },
                    new Case { What = "one in three of its other casts leaves it", OthersWithIt = 2, Clean = true }, new Case { What = "struck on both screens", StrikesHere = true, StrikesThere = true, Clean = true },
                    new Case { What = "another blow", SameNumber = false }, new Case { What = "ice, and the host knows of no hit", NumberThere = false, Ends = "Frozen", HostSaysHit = false },
                    new Case { What = "the host's cast had run for longer than it needed", HostRan = 260, GuestRan = 275 }, new Case { What = "no other cast leaves it", OthersWithIt = 0 },
                    new Case { What = "one cast alone", Others = 1, OthersWithIt = 1 }, new Case { What = "others leave it at another moment", OthersNeeded = 320 },
                    new Case { What = "others leave it at another place", Away = 5 }, new Case { What = "a spark here only, nothing stays", StrikesHere = true, Clean = true }, new Case { What = "it hurt somebody here only", StrikesHere = true, HealthHere = "65" },
                    new Case { What = "it stunned somebody here only", StrikesHere = true, StunsHere = true },
                    new Case { What = "no cast at all", Arcana = "Run" }, new Case { What = "of another arcana", Arcana = "UseOther" },
                    new Case { What = "the blow came much later", GuestRan = 500, HostRan = 490 },
                })
                {
                    c.Kind = kind;
                    if (kind is "prj" or "atk") c.Ends = "Frozen"; // with "Hurt" the older rule Interrupted takes a shot and a stroke first: AShotThatTheBlowMetInTheHand
                    Check($"{kind}, {c.What}", c.Clean, Build(c), "AtItsWorkAsTheBlowCame", kind);
                }
        }

        // stun-edge 2026-12-30_15-59-14, 43.9 and 50.7 s: the player's own swing had struck, the others' copies parried just before theirs.
        [Test]
        private static void TheWorkOfACastThatAParryEnded()
        {
            foreach (var (c, slowed) in new[]
            {
                (new Case { What = "as in the run", Clean = true }, false), (new Case { What = "the host's cast had run for longer than it needed", HostRan = 260, GuestRan = 275 }, false),
                (new Case { What = "the test had slowed the host's", HostRan = 260, GuestRan = 275, Clean = true }, true), (new Case { What = "it hurt somebody here only", StrikesHere = true, HealthHere = "65" }, true),
                (new Case { What = "it goes on", GoneAfter = 200 }, true), (new Case { What = "no other cast leaves it", OthersWithIt = 0 }, true),
            })
            {
                (c.Kind, c.Ends, c.NumberThere, c.HostSaysHit) = ("atk", "PlayerParry", false, false);
                var s = Build(c);
                if (slowed) foreach (var (at, on) in new[] { (0.0, "1"), (c.HostRan / 1000.0 + 0.02, "0") }) s.Host.Add(New(At + at, "apart", "cast", Slot, on));
                Check($"parry, {c.What}", c.Clean, s, "AtItsWorkAsTheBlowCame", "atk");
            }
            // 2026-12-30_16-33-01, 46.8 s: two copies, both slowed. One struck two ms before its parry, the other's parry was there first.
            foreach (bool bothSlowed in new[] { true, false })
            {
                var s = Build(new Case { Kind = "atk", Ends = "PlayerParry", NumberThere = false, HostSaysHit = false, Needed = 262, HostRan = 265, GuestRan = 265 });
                foreach (var side in bothSlowed ? new[] { s.Host, s.Guest } : new[] { s.Host })
                    foreach (var (at, on) in new[] { (0.0, "1"), (0.285, "0") }) side.Add(New(At + at, "apart", "cast", Slot, on));
                Check($"parry, struck late, both slowed: {bothSlowed}", bothSlowed, s, "AtItsWorkAsTheBlowCame", "atk");
            }
            var alone = Build(new Case { Kind = "atk", Ends = "PlayerParry", NumberThere = false, HostSaysHit = false });
            alone.Host.RemoveAll(e => e.Kind == "wst" && e.F[0] == "PlayerParry");
            Check("parry, the host's wizard never did", false, alone, "AtItsWorkAsTheBlowCame", "atk");
        }

        // soak-versus-4p 2026-12-30_08-25-10: 862.7 (the smoke of a blast), 973.4 (the last breath of a whirl) and 1069.3 s (the thump at the end of a dash).
        // The other casts of Probe last 600 ms, and what they leave comes as they end.
        [Test]
        private static void WhatACastLeavesAsItEnds()
        {
            foreach (string kind in new[] { "cos", "snd" })
                foreach (var c in new[]
                {
                    new Case { What = "the host's had not come that far", Clean = true }, new Case { What = "two of the others leave it", OthersWithIt = 2, Clean = true },
                    new Case { What = "only one of the others leaves it", OthersWithIt = 1 }, new Case { What = "none of the others leaves it", OthersWithIt = 0 },
                    new Case { What = "the others leave it before they end", OthersNeeded = 450 }, new Case { What = "at another place", Away = 5 },
                    new Case { What = "before the frame of the blow", Needed = 130 }, new Case { What = "after the frame of the blow", Needed = 290 },
                    new Case { What = "the host's had run for longer", HostRan = 230 }, new Case { What = "another blow", SameNumber = false },
                    new Case { What = "of another arcana", Arcana = "UseOther" }, new Case { What = "a phantom, which would strike", Name = "PhantomRogue.0" },
                })
                {
                    c.Kind = kind;
                    (c.Needed, c.OthersNeeded) = (c.Needed == 200 ? c.GuestRan : c.Needed, c.OthersNeeded == 200 ? 600 : c.OthersNeeded);
                    Check($"{kind}, {c.What}", c.Clean, Build(c), "LeftAsItsCastEnded", kind);
                }
        }

        [Test]
        private static void WhatGoesOnAfterTheBlowIsADifference()
        {
            foreach (string kind in new[] { "prj", "atk" })
                Check(kind + " that stays", false, Build(new Case { Kind = kind, GoneAfter = 200, Ends = "Frozen" }), "AtItsWorkAsTheBlowCame", kind);
            Check("a phantom that nobody took back", false, Build(new Case { Name = "PhantomRogue.0" }), "AtItsWorkAsTheBlowCame", "cos");
            var s = Build(new Case { Name = "PhantomRogue.0" });
            s.Guest.Add(New(At + 0.21, "gone", "w" + Slot, "PhantomRogue", "UseProbe", "0.01", "1"));
            Check("a phantom that the host's word took", true, s, "OfAStoppedCast", "cos"); // the word itself is asked first (WentWithItsThing)
        }

        // The older rule, for a shot or stroke within 50 ms before "Hurt" or "Dead". It asked only for the two states.
        [Test]
        private static void AShotThatTheBlowMetInTheHand()
        {
            foreach (string kind in new[] { "prj", "atk" })
                foreach (var c in new[]
                {
                    new Case { What = "gone with the blow", Clean = true }, new Case { What = "a spark, nothing stays", StrikesHere = true, Clean = true }, new Case { What = "it flew on", GoneAfter = 200 },
                    new Case { What = "it hurt somebody here only", StrikesHere = true, HealthHere = "65" }, new Case { What = "it stunned somebody here only", StrikesHere = true, StunsHere = true },
                    new Case { What = "another blow", SameNumber = false },
                })
                {
                    c.Kind = kind;
                    c.OthersWithIt = 0; // so that the newer rule says nothing
                    Check($"{kind}, {c.What}", c.Clean, Build(c), "Interrupted", kind);
                }
            foreach (var c in new[]
            {
                new Case { What = "its box stood until its time was over", Stood = true, Name = "UseProbe", Clean = true }, new Case { What = "it moved on", Name = "UseProbe" },
                new Case { What = "of another arcana than the one that the blow ended", Stood = true }, new Case { What = "a later spark", Stood = true, Name = "UseProbe", StrikesLater = true, Clean = true },
                new Case { What = "it struck again later here only", Stood = true, Name = "UseProbe", StrikesLater = true, HealthHere = "65" },
            })
            {
                (c.Kind, c.GoneAfter, c.OthersWithIt) = ("atk", 200, 0);
                Check($"stroke, {c.What}", c.Clean, Build(c), "Interrupted", "atk");
            }
            foreach (var c in new[]
            {
                new Case { What = "the dart that broke with the blow", GoneAfter = 253, Clean = true }, new Case { What = "a dart that flew on", GoneAfter = 330 },
                new Case { What = "another shot for as long", GoneAfter = 253, Name = "ProbeRing" }, new Case { What = "a dart before the last one", GoneAfter = 253, AnotherDart = true },
                new Case { What = "it hurt somebody here only", GoneAfter = 253, StrikesHere = true, HealthHere = "65" },
            })
            {
                c.Kind = "prj";
                if (c.Name == "ProbeRing" && !c.What.StartsWith("another shot")) c.Name = "AirDart";
                c.OthersWithIt = 0;
                Check($"dart, {c.What}", c.Clean, Build(c), c.AnotherDart ? "-" : "Interrupted", "prj"); // the last one is excused there
            }
        }

        [Test]
        private static void SparksThatPromisedNothingAreCounted()
        {
            foreach (var (what, target, hits, never, clean) in new[]
            {
                ("as many as were seen, on wizards", "w0", 300, 13, true), ("too many, on wizards", "w0", 300, 19, false), ("as many as were seen, on enemies", "e900", 300, 13, true),
                ("too many, on enemies", "e900", 300, 30, false), ("just over the limit, on enemies", "e900", 300, 19, false), ("few hits", "e900", 100, 30, true),
            })
            {
                var s = new Session(0);
                for (int i = 0; i < hits; i++)
                {
                    bool kept = i >= never;
                    double t = (kept ? 74 : 90) + i * 0.02;
                    s.Guest.Add(New(t, "hit", target, "5", "0", "w1"));
                    if (kept) s.Host.Add(New(t + 0.02, "hit", target, "5", "0", "w1"));
                }
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "hit").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // versus-match 2026-12-30_18-37-54, slot 2: the host struck this wizard before its cast could hit there. 300 hits, 40 of them never on the host.
        [Test]
        private static void ASparkBeforeTheBlowOnItsOwnWizardIsNotCounted()
        {
            foreach (var (what, target, blowMs, state, told, clean) in new[]
            {
                ("struck just then", "w0", 5, "Hurt", true, true), ("frozen just then", "w0", 5, "Frozen", true, true), ("struck long before", "w0", -400, "Hurt", true, false),
                ("struck long after", "w0", 300, "Hurt", true, false), ("the guest shows no such blow", "w0", 5, "Hurt", false, false), ("a fall is no blow", "w0", 5, "Fall", true, false),
                // one spin among many enemies, versus-match-chaos 2027-01-01_06-46-31, slot 1
                ("on an enemy, struck just then", "e900", 5, "Hurt", true, true), ("on an enemy, struck long before", "e900", -400, "Hurt", true, false),
                ("on an enemy, struck long after", "e900", 300, "Hurt", true, false), ("on an enemy, the guest shows no such blow", "e900", 5, "Hurt", false, false),
                ("on an enemy, a fall is no blow", "e900", 5, "Fall", true, false),
            })
            {
                var s = new Session(0);
                s.Host.RemoveAll(e => e.Kind == "wst" && e.Key == "1");
                s.Guest.RemoveAll(e => e.Kind == "wst" && e.Key == "1");
                for (int i = 0; i < 260; i++)
                {
                    s.Guest.Add(New(74 + i * 0.02, "hit", target, "5", "0", "w1"));
                    s.Host.Add(New(74.02 + i * 0.02, "hit", target, "5", "0", "w1"));
                }
                for (int i = 0; i < 40; i++)
                {
                    double t = 82 + i;
                    s.Guest.Add(New(t, "hit", target, "5", "0", "w1"));
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        if (side == s.Guest && !told) continue;
                        double at = t + blowMs / 1000.0 + (side == s.Guest ? 0.01 : 0);
                        side.Add(New(at, "wst", "1", state, "-"));
                        if (state == "Hurt") side.Add(New(at, "blow", "1", (i + 1).ToString(), "stuns"));
                        side.Add(New(at, "hit", "w1", "5", "0", "w0"));
                        side.Add(New(at + 0.15, "wst", "1", "Idle", "-"));
                    }
                }
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "hit" && m.Text.Contains("never were one", StringComparison.Ordinal)).Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // The same run, slot 3, 212.3 s: stuns of 50 ms, by the clock 50 on the host and 48 on the guest, so on the limit of a glimpse. All of it is there on both sides and in the same order.
        [Test]
        private static void ABlowAfterTheOwnCastIsNotLeftOver()
        {
            foreach (var (what, missing, clean) in new[] { ("as in the run", false, true), ("the guest lacks a long stun", true, false) })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > Session.T0 + 85000);
                    var steps = host ? new[] { (0, "ShockTouchBasic"), (33, "Hurt"), (82, "Idle"), (131, "Hurt"), (181, "Idle"), (231, "Hurt"), (281, "Idle"), (331, "Hurt"), (381, "Idle"), (463, "Hurt"), (512, "Idle"), (596, "Run"), (712, "Idle") }
                        : new[] { (-39, "ShockTouchBasic"), (46, "Hurt"), (93, "Idle"), (144, "Hurt"), (192, "Idle"), (243, "Hurt"), (292, "Idle"), (343, "Hurt"), (391, "Idle"), (476, "Hurt"), (525, "Idle"), (574, "Run"), (689, "Idle") };
                    side.Add(New(89, "wst", "1", "Idle", "-"));
                    int blow = 0;
                    foreach (var (ms, state) in steps)
                    {
                        side.Add(New(90 + ms / 1000.0, "wst", "1", state, state == "ShockTouchBasic" ? state : "-"));
                        if (state == "Hurt") side.Add(New(90 + ms / 1000.0, "blow", "1", (++blow).ToString(), "stuns"));
                    }
                    if (missing && host) { side.Add(New(92, "wst", "1", "Hurt", "-")); side.Add(New(92.4, "wst", "1", "Idle", "-")); }
                }
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // playthrough-earth 2026-12-29_20-50-34, 577.8 s
        [Test]
        private static void APhantomStruckOneThatHadDiedOnTheHost()
        {
            foreach (var (what, deadThere, deadHere, phantom, hits, x, clean) in new[]
            {
                ("as in the run", 89.78, 89.896, 89.68, false, 4.0, true), ("it knew of it only after the stroke", 89.89, 90.06, 89.95, false, 4.0, false), ("dead here later than the stroke", 89.89, 90.03, 89.8, false, 4.0, true),
                ("nobody died", 0, 0, 89.68, false, 4.0, false), ("the phantom came after the death", 89.6, 89.7, 89.75, false, 4.0, false), ("it hurt somebody", 89.78, 89.896, 89.68, true, 4.0, false),
                ("who died was far away", 89.78, 89.896, 89.68, false, 14.0, false), ("alive on the host still", 90.3, 90.35, 89.68, false, 4.0, false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(88, "esp", "900", "Blob", Session.N(x), "2.00"));
                    double dead = side == s.Host ? deadThere : deadHere;
                    for (double t = 88.1; t < (dead > 0 ? dead : 92); t += 0.1) side.Add(New(t, "ene", "900", Session.N(x), "2.00", "31", "Stand"));
                    if (dead > 0) side.Add(New(dead, "edie", "900"));
                    side.Add(New(phantom, "cos", "898", "PhantomRogue.0", "3.00", "1.00", "1.00", "90", "2-2-4-2", "Actor"));
                }
                s.Guest.Add(New(90, "atk", "899", "w0", "UsePhantomRoguesBasic", "5.00", "2.00"));
                if (hits) s.Guest.Add(New(90.005, "hit", "e901", "5", "0", "w0"));
                Check(what, clean, s, "PhantomStruckOneThatHadDied", "atk");
            }
        }

        // playthrough-earth 2026-12-29_20-50-34, 724.0 s; soak-versus-4p 2026-12-29_22-02-09, 289.1 s
        [Test]
        private static void APictureThatABlowEndedInItsFirstFrame()
        {
            foreach (var (what, hostMs, guestMs, began, ends, late, clean) in new[]
            {
                ("as in the runs", 17, 33, 0, "Dead", 0, true), ("longer on the host", 60, 33, 0, "Dead", 0, false), ("longer here", 17, 60, 0, "Dead", 0, false), ("began at another moment", 17, 33, 120, "Dead", 0, false),
                ("ice there, death here", 17, 33, 0, "Frozen", 0, false), ("no blow ended it", 17, 33, 0, "Idle", 0, false), ("the blow came after it", 17, 33, 0, "Dead", 90, false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.RemoveAll(e => e.Kind == "pic" || e.Kind == "wst" && e.Key == "0" && e.T > Session.T0 + 89000);
                    double from = 90 + (host ? 0 : 0.008 + began / 1000.0), end = from + (host ? hostMs : guestMs) / 1000.0;
                    side.Add(New(from, "wst", "0", "Hurt", "-"));
                    side.Add(New(from, "pic", "w0", "RunRight", "0.00", "1.00", "480", "480", "1.00", "480"));
                    side.Add(New(end - 0.002 + late / 1000.0, "wst", "0", host || ends != "Frozen" ? ends == "Frozen" ? "Dead" : ends : "Frozen", "-"));
                    side.Add(New(end, "pic", "w0", "HurtRight", "0.00", "0.10", host ? "0" : "17", (host ? hostMs : guestMs).ToString(), host ? "1.00" : "0.00", "250"));
                    side.Add(New(end + 1, "pic", "w0", "DeadDown", "0.00", "1.00", "1000", "1000", "0.00", "250"));
                }
                Check(what, clean, s, "CutByABlowInItsFirstFrame", "pic");
            }
        }

        // soak-versus-4p 2026-12-29_22-02-09, 683.1 and 188.7 s: which blow a picture belongs to says its number. Pictures: ms, mirrored. Blow 11 is that of the guest's picture.
        [Test]
        private static void APictureOfABlowIsJudgedByThatOfTheSameBlow()
        {
            foreach (var (what, elevenAt, twelveAt, hostSide, hostMs, mirrored, frame, number, clean) in new[]
            {
                ("the picture beside it is of the blow before", 16, 67, "HurtRight", 51, "0.50", 0, "11", true), ("the host's looked the other way at that blow", 16, 67, "HurtRight", 51, "0.00", 0, "11", false),
                ("for a shorter time", 16, 67, "HurtRight", 51, "0.10", 0, "11", false), ("the host never had that blow", 16, 67, "HurtRight", 51, "0.50", 0, "19", false),
                ("two blows in one frame of the host's", 0, 127, "", 0, "", 157, "11", true), ("the host had the time to draw it", 0, 127, "", 0, "", 0, "11", false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "pic" && e.Key == "w0" || e.Kind == "wst" && e.Key == "0" && e.T > Session.T0 + 89000);
                void Blow(List<Ev> side, double ms, string n)
                {
                    side.Add(New(90 + ms / 1000, "wst", "0", "Hurt", "-"));
                    side.Add(New(90 + ms / 1000, "blow", "0", n, "stuns"));
                }
                void Pic(List<Ev> side, double ends, string clip, int ms, string left) => side.Add(New(90 + ends / 1000, "pic", "w0", clip, "0.00", "0.00", ms.ToString(), ms.ToString(), left, "250"));
                // The guest: blow 11 at 0, to the left, then blow 12.
                Pic(s.Guest, 0, "RunRight", 400, "1.00");
                Blow(s.Guest, 0, number);
                Pic(s.Guest, 45, "HurtRight", 45, "1.00");
                Blow(s.Guest, 45, "12");
                Pic(s.Guest, 245, hostMs > 0 || frame > 0 ? "HurtDown" : "HurtUp", 200, "0.00");
                Pic(s.Guest, 1245, "IdleDown", 1000, "0.00");
                if (hostMs > 0)
                {
                    Pic(s.Host, 0, "RunRight", 400, "1.00");
                    Blow(s.Host, 0, "10");
                    Pic(s.Host, elevenAt, "HurtDown", elevenAt, "0.00");
                }
                Blow(s.Host, elevenAt, "11");
                Pic(s.Host, twelveAt, hostSide.Length > 0 ? hostSide : "RunRight", hostMs > 0 ? hostMs : 400, hostMs > 0 ? mirrored : "1.00");
                Blow(s.Host, twelveAt, "12");
                if (hostMs == 0)
                {
                    Pic(s.Host, twelveAt + 53, "HurtDown", 53, "0.00");
                    Blow(s.Host, twelveAt + 53, "13");
                }
                Pic(s.Host, twelveAt + 200, "HurtDown", hostMs == 0 ? 147 : 200, "0.00");
                Pic(s.Host, twelveAt + 1200, "IdleDown", 1000, "0.00");
                if (frame > 0) s.Host.Add(New(90 + (twelveAt + 5) / 1000.0, "feel", "-", "hitchMs", frame.ToString()));
                Check(what, clean, s, "AsAtTheSameBlow", "pic");
            }
        }

        // at-rest-8-versus at 120 pictures a second 2027-01-01_09-36-12, 66.8 s: twelve blows in 65 ms. Right at the second on both screens, left from the sixth on the host. The guest heard the third to the ninth
        // in one frame, and the one drawing that it had for them was the last of that picture, whose side is not on record. ms: what the recorder had counted of the guest's 49.
        [Test]
        private static void TheLastDrawingOfAPictureIsToNoKnownSide()
        {
            foreach (var (what, ms, others, heardAt, mirrored, clean) in new[]
            {
                ("as recorded", 35, "6", 23, "0.57", true), ("no blow came in the frame before the last drawing", 35, "", 23, "0.57", false), ("a blow that the host never had", 35, "77", 23, "0.57", false),
                ("the blow was there a drawing earlier", 35, "6", 8, "0.57", false), ("the side of all of it is on record", 49, "6", 23, "0.57", false), ("the host's looked to the left from the first", 35, "6", 23, "1.00", false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "pic" && e.Key == "w0" || e.Kind == "wst" && e.Key == "0" && e.T > Session.T0 + 89000);
                void Blow(List<Ev> side, double at, string n)
                {
                    side.Add(New(90 + at / 1000, "wst", "0", "Hurt", "-"));
                    side.Add(New(90 + at / 1000, "blow", "0", n, "stuns"));
                }
                void Pic(List<Ev> side, double ends, string clip, int drawn, int shown, string left) => side.Add(New(90 + ends / 1000, "pic", "w0", clip, "0.00", "0.00", drawn.ToString(), shown.ToString(), left, "250"));
                Pic(s.Host, 0, "RunRight", 400, 400, "0.00");
                Blow(s.Host, -6, "2");
                Blow(s.Host, 17, "6");
                Blow(s.Host, 52, "12");
                Pic(s.Host, 52, "HurtRight", 57, 52, mirrored);
                Pic(s.Host, 252, "HurtDown", 200, 200, "0.00");
                Pic(s.Host, 1252, "IdleDown", 1000, 1000, "0.00");
                Pic(s.Guest, 26, "RunRight", 400, 400, "0.00");
                Blow(s.Guest, 15, "2");
                if (others != "") Blow(s.Guest, 26 + heardAt, others);
                s.Guest.Add(New(90.071, "feel", "-", "slowMs", "33"));
                Blow(s.Guest, 74, "12");
                Pic(s.Guest, 75, "HurtRight", ms, 49, "0.00");
                Pic(s.Guest, 275, "HurtDown", 200, 200, "0.00");
                Pic(s.Guest, 1275, "IdleDown", 1000, 1000, "0.00");
                Check(what, clean, s, "AsAtTheSameBlow", "pic");
            }
        }

        // soak-versus-4p 2026-12-29_22-02-09, 849.7 s: a Thunder Fan that a guest showed 0.4 s late, beside the Lightning Fist that came after it on the host.
        [Test]
        private static void AStrokeAfterAStandstillIsNotJudgedByTheNextCast()
        {
            foreach (var (what, frame, fanSide, next, clean) in new[]
            {
                ("as in the run", 436, "1.00", "UseLightningFistBasic", true), ("the guest had not stood still", 0, "1.00", "UseLightningFistBasic", false),
                ("it stood still for less than it was late", 200, "1.00", "UseLightningFistBasic", false), ("the host's fan went the other way", 436, "0.00", "UseLightningFistBasic", false),
                ("the same cast on the host", 436, "1.00", "UseThunderFan", false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "pic" && e.Key == "w0" || e.Kind == "wst" && e.Key == "0" && e.T > Session.T0 + 89000);
                void Pic(List<Ev> side, int ends, string clip, int ms, string left) => side.Add(New(90 + ends / 1000.0, "pic", "w0", clip, "0.15", "0.50", ms.ToString(), ms.ToString(), left, "500"));
                void Casts(List<Ev> side, int at, string cast) => side.Add(New(90 + at / 1000.0, "wst", "0", cast, cast));
                Casts(s.Host, 0, "UseThunderFan");
                Pic(s.Host, 193, "BackhandRight", 193, fanSide);
                Pic(s.Host, 645, "ForehandRight", 452, "1.00");
                Casts(s.Host, 658, next);
                Pic(s.Host, 660, "IdleRight", 15, "1.00");
                Pic(s.Host, 870, "BackhandUp", 210, "0.00");
                Pic(s.Host, 1870, "IdleDown", 1000, "0.00");
                Casts(s.Guest, 387, "UseThunderFan");
                if (frame > 0)
                {
                    s.Guest.RemoveAll(e => e.T > Session.T0 + 90397 - frame && e.T < Session.T0 + 90380); // nothing is written meanwhile
                    s.Guest.Add(New(90.397, "feel", "-", "hitchMs", frame.ToString()));
                }
                Pic(s.Guest, 592, "BackhandRight", 188, "1.00");
                Pic(s.Guest, 796, "ForehandRight", 204, "1.00");
                Casts(s.Guest, 794, "UseLightningFistBasic");
                Pic(s.Guest, 1870, "IdleDown", 1000, "0.00");
                Check(what, clean, s, "HostsWasOfTheNextCast", "pic");
            }
        }

        // versus-match-chaos 2027-01-01_07-40-15, 174.8 s: the player's four swings and the host's two, which began 124 ms later. The third looked up and stood beside the host's first.
        [Test]
        private static void ASeriesThatWasTwoSwingsAheadOfTheBlow()
        {
            foreach (var (what, late, frame, blow, clean) in new[]
            {
                ("as recorded", 124, 133, 323, true), ("the host lost no time", 124, 0, 323, false), ("its third had its time and did not come", 124, 133, 345, false),
            })
            {
                var s = new Session(0) { TripMs = 8 };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.RemoveAll(e => (e.Kind == "pic" || e.Kind == "wst") && e.Key is "1" or "w1" && e.T > Session.T0 + 89000);
                    int begins = host ? late : 0, ends = host ? blow : blow + 11;
                    side.Add(New(90 - 0.016, "wst", "1", "Idle", "-"));
                    var swings = host ? new[] { "ForehandRight", "BackhandRight" } : new[] { "ForehandRight", "BackhandRight", "ForehandUp", "BackhandRight" };
                    for (int i = 0; i < swings.Length; i++)
                    {
                        int from = begins + (i == 3 ? 299 : 100 * i), until = i + 1 < swings.Length ? begins + (i == 2 ? 299 : 100 * i + 99) : ends + 1;
                        side.Add(New(90 + from / 1000.0, "wst", "1", "ShockTouchBasic", "ShockTouchBasic"));
                        side.Add(New(90 + until / 1000.0, "pic", "w1", swings[i], "0.25", "0.42", Math.Max(1, until - from - 17).ToString(), (until - from).ToString(), "0.00", "500"));
                    }
                    side.Add(New(90 + ends / 1000.0, "wst", "1", "Hurt", "-"));
                    if (host && frame > 0) side.Add(New(90.113, "feel", "-", "hitchMs", frame.ToString()));
                    side.Add(New(91, "pic", "w1", "IdleDown", "0.00", "1.00", "480", "480", "0.00", "17"));
                    side.ByTime();
                }
                Check(what, clean, s, "BlowEndedTheLaterSeries", "pic");
            }
        }

        // versus-match 2026-12-30_22-31-43, 189.2 s: the player's three swings and the host's two, which began 139 ms later.
        [Test]
        private static void ASeriesThatBeganLaterAndWasEndedByTheSameBlow()
        {
            foreach (var (what, late, frame, blow, before, clean) in new[]
            {
                ("as recorded", 139, 122, 254, "ShockTouchBasic", true), ("the host lost no time", 139, 0, 254, "ShockTouchBasic", false), ("it began later than its long frame explains", 139, 60, 254, "ShockTouchBasic", false),
                ("its third had its time and did not come", 139, 122, 350, "ShockTouchBasic", false), ("another attack before the blow", 139, 122, 254, "AirSpinBasic", false),
            })
            {
                var s = new Session(0) { TripMs = 8 }; // as in that run; with a longer one OwnLaterStroke knows it
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.RemoveAll(e => (e.Kind == "pic" || e.Kind == "wst") && e.Key is "1" or "w1" && e.T > Session.T0 + 89000);
                    int begins = host ? late : 0, ends = host ? blow : blow + 13;
                    side.Add(New(90 - 0.016, "wst", "1", "Idle", "-"));
                    var swings = host ? new[] { "ForehandDown", "BackhandDown" } : new[] { "ForehandDown", "BackhandDown", "ForehandRight" };
                    for (int i = 0; i < swings.Length; i++)
                    {
                        int from = begins + 100 * i, until = i + 1 < swings.Length ? from + 99 : ends + 1;
                        string state = host && i == 1 ? before : "ShockTouchBasic";
                        side.Add(New(90 + from / 1000.0, "wst", "1", state, state));
                        side.Add(New(90 + until / 1000.0, "pic", "w1", swings[i], "0.25", "0.42", (until - from - 17).ToString(), (until - from).ToString(), swings[i] == "ForehandRight" ? "1.00" : "0.00", "500"));
                    }
                    side.Add(New(90 + ends / 1000.0, "wst", "1", "Hurt", "-"));
                    if (host && frame > 0) side.Add(New(90.138, "feel", "-", "hitchMs", frame.ToString()));
                    side.Add(New(91, "pic", "w1", "IdleDown", "0.00", "1.00", "480", "480", "0.00", "17"));
                }
                Check(what, clean, s, "BlowEndedTheLaterSeries", "pic");
            }
        }

        // moments-versus 2026-12-30_22-00-37, 136.5 s: on its player's screen the swing had run for 32 ms at the blow, and the ice came a frame after that.
        [Test]
        private static void APictureThatIceEndedAFrameAfterItsBlow()
        {
            foreach (var (what, blow, lasts, ends, clean) in new[]
            {
                ("as recorded", 32, 50, "Frozen", true), ("no health was lost", -1, 50, "Frozen", false), ("the blow came in the third frame", 48, 66, "Frozen", false),
                ("the blow was long before the ice", 16, 66, "Frozen", false), ("death comes at once", 32, 50, "Dead", false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.RemoveAll(e => e.Kind == "pic" || e.Kind is "wst" or "hp" && e.Key is "0" or "w0" && e.T > Session.T0 + 89000);
                    double from = host ? 90.028 : 90, end = from + (host ? 16 : lasts) / 1000.0;
                    side.Add(New(from, "wst", "0", "UseFlameSwirl", "UseFlameSwirl"));
                    side.Add(New(from, "pic", "w0", "IdleRight", "0.00", "1.00", "480", "480", "0.00", "17"));
                    if (blow >= 0) side.Add(New(host ? from : from + blow / 1000.0, "hp", "w0", "90"));
                    side.Add(New(end - 0.003, "wst", "0", ends, "-"));
                    side.Add(New(end, "pic", "w0", "ForehandRight", "0.10", "0.17", host ? "0" : "33", host ? "16" : lasts.ToString(), host ? "1.00" : "0.00", "500"));
                    side.Add(New(end + 1, "pic", "w0", "DeadDown", "0.00", "1.00", "1000", "1000", "0.00", "250"));
                }
                Check(what, clean, s, "CutByABlowInItsFirstFrame", "pic");
            }
        }

        // moments-versus 2026-12-30_23-23-24, 120.0 s: the guest's own wizard dashed 36 ms before the host's copy of it, and the ice hit that in its first frame.
        [Test]
        private static void ThePictureOfTheOwnWizardLastsUntilTheNewsOfTheBlow()
        {
            foreach (var (what, key, ahead, blow, blowThere, lasts, ends, clean) in new[]
            {
                ("as recorded", "w1", 36, 47, 36, 65, "Frozen", true), ("a friend's copy is not ahead", "w0", 36, 47, 36, 65, "Frozen", false), ("no health was lost", "w1", 36, -1, 36, 65, "Frozen", false),
                ("the news came late", "w1", 36, 84, 36, 100, "Frozen", false), ("the host's took no health", "w1", 36, 47, -1, 65, "Frozen", false), ("no ice", "w1", 36, 47, 36, 65, "Hurt", false),
                ("begun long before", "w1", 70, 81, 70, 98, "Frozen", false), ("the ice came long after the blow", "w1", 36, 47, 36, 98, "Frozen", false),
            })
            {
                var s = new Session(0);
                string slot = key.Substring(1);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.RemoveAll(e => e.Kind == "pic" || e.Kind is "wst" or "hp" && e.Key == (e.Kind == "hp" ? key : slot) && e.T > Session.T0 + 89000);
                    double from = 90 + (host ? ahead / 1000.0 : 0), end = from + (host ? 17 : lasts) / 1000.0;
                    int hit = host ? blowThere : blow;
                    side.Add(New(from, "wst", slot, "ChaosDash", "ChaosDash"));
                    side.Add(New(from, "pic", key, "IdleRight", "0.00", "1.00", "480", "480", "0.00", "17"));
                    if (hit >= 0) side.Add(New(90 + hit / 1000.0, "hp", key, "90"));
                    side.Add(New(end - 0.003, "wst", slot, ends, "-"));
                    side.Add(New(end, "pic", key, "DashRight", "0.00", "3.00", host ? "0" : "50", host ? "17" : lasts.ToString(), host ? "1.00" : "0.00", "17"));
                    side.Add(New(end + 1, "pic", key, "DeadDown", "0.00", "1.00", "1000", "1000", "0.00", "250"));
                }
                Check(what, clean, s, "CutByABlowInItsFirstFrame", "pic");
            }
        }

        // playthrough-fire 2026-12-30_14-35-48, 435.5 s: two wizards struck a wind rogue 28 ms apart on the host, and the guest's made its next slash 52 ms after the first blow, 35 ms
        // before it heard of it.
        [Test]
        private static void ASlashBetweenTheFirstOfTwoBlowsAndItsNews()
        {
            foreach (var (what, first, second, attack, heard, host, guest, clean) in new[]
            {
                ("one blow", 0, 0, 24, 59, "Attack", "Attack", true), ("two blows", -28, 0, 24, 59, "Attack", "Attack", true), ("between the two", -28, 0, -10, 59, "Attack", "Attack", true),
                ("before both", -28, 0, -40, 59, "Attack", "Attack", false), ("the first is too long ago", -200, 0, 24, 59, "Attack", "Attack", false),
                ("the host's was at something else", -28, 0, 24, 59, "Chase", "Attack", false), ("up again between them", -100, 0, 24, 59, "Attack", "Attack", false)
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(48, "esp", "900", "WindRogue", "1.00", "2.00"));
                    side.Add(New(49, "est", "900", side == s.Host ? host : guest));
                    side.Add(New(56, "edie", "900"));
                }
                if (first != second) s.Host.Add(New(50 + first / 1000.0, "est", "900", "Hurt"));
                if (what == "up again between them") s.Host.Add(New(49.95, "est", "900", "Idle"));
                s.Host.Add(New(50 + second / 1000.0, "est", "900", "Hurt"));
                s.Guest.Add(New(50 + heard / 1000.0, "est", "900", "Hurt"));
                s.Guest.Add(New(50 + attack / 1000.0, "atk", "1886", "e900", "WindRogueSlicingBarrage", "1.50", "2.00"));
                Check(what, clean, s, "AfterItsEnd", "atk");
            }
        }

        // The shot of that slash: gone again after 33 ms, 1.2 units on. Only with the blow as its reason.
        [Test]
        private static void ASlashThatSetOutFastAndWasTakenBack()
        {
            foreach (var (what, flown, struck, clean) in new[] { ("as it was", "1.20", true, true), ("no blow on the host", "1.20", false, false), ("too far", "2.10", true, false), ("a slow one needs no reason", "0.60", false, true) })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(48, "esp", "900", "WindRogue", "1.00", "2.00"));
                    side.Add(New(49, "est", "900", "Attack"));
                    side.Add(New(56, "edie", "900"));
                }
                if (struck) foreach (double at in new[] { 49.972, 50 }) s.Host.Add(New(at, "est", "900", "Hurt"));
                s.Guest.Add(New(50.024, "prj", "1305", "e900", "WindSlash", "1.50", "2.00"));
                s.Guest.Add(New(50.057, "back", "e900", "WindSlash", "0.03", flown));
                if (struck) s.Guest.Add(New(50.059, "est", "900", "Hurt"));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var found = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load()).Mismatches.Where(m => m.Kind == "prj").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }
    }
}

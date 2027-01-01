// SaidByTheStep.cs: what a step says by name is left out, and its neighbours stay red.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class SaidByTheStepTests
    {
        private const string Why = "the minion strikes later";

        private static Ev New(double sec, string kind, string key, params string[] f) => new Ev { T = Session.T0 + (long)(sec * 1000), Kind = kind, Key = key, F = f };

        private static Comparer Compare(Action<Session> change)
        {
            var s = new Session(0);
            change(s);
            s.Host.ByTime();
            s.Guest.ByTime();
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load(), null);
        }

        private static void Says(List<Ev> screen, double from, double to, string more, string fewer = "-", string slot = "1")
        {
            for (double t = from; t < to; t++) screen.Add(New(t, "apart", "step", slot, "1", Why, more, fewer)); // once a second, as the recorder does
            screen.Add(New(to, "apart", "step", slot, "0", Why));
        }

        private static void Heard(List<Ev> screen, double at, int nr, string name = "ImpactAir") => screen.Add(New(at, "snd", (900 + nr).ToString(), name, "100.00", "100.00", "1", "0", "0", "-1.00", "1.00"));
        private static void Seen(List<Ev> screen, double at, int nr, string name = "Test") => screen.Add(New(at, "cos", (900 + nr).ToString(), name, "100.00", "100.00"));

        private static void Same(object wanted, object found, string what) => T.Check(Equals(wanted, found), $"{what}: {found} instead of {wanted}");

        private static string All(Comparer c) => string.Join(" | ", c.Mismatches.Select(m => m.Text).Concat(c.SaidBySteps));

        // helpers-1 2026-12-30_09-47-29, 19.7 s: 21 times on the host, 29 on the guest.
        [Test]
        private static void HowOftenItIsHeardMayDifferWhereTheStepSaysSo()
        {
            foreach (var (what, word, onHost, name, from, wrong) in new[]
            {
                ("as the step says", "snd/ImpactAir", false, "ImpactAir", 40.0, false),
                ("the step names nothing", "", false, "ImpactAir", 40.0, true),
                ("before the step", "snd/ImpactAir", false, "ImpactAir", 40.0, true),
                ("long after it", "snd/ImpactAir", false, "ImpactAir", 53.0, true),
                ("on the other screen", "snd/ImpactAir", true, "ImpactAir", 40.0, true),
                ("another sound", "snd/ImpactAir", false, "ImpactFire", 40.0, true),
                ("an effect of that name", "cos/ImpactAir", false, "ImpactAir", 40.0, true),
            })
            {
                var c = Compare(s =>
                {
                    if (word == "") s.Guest.Add(New(40, "apart", "step", "1", "1", Why));
                    else Says(s.Guest, what == "before the step" ? 47.5 : 40, 49, word);
                    for (int i = 0; i < 8; i++)
                    {
                        Heard(s.Host, from + i, i, name);
                        Heard(s.Guest, from + i, i, name);
                        Heard(onHost ? s.Host : s.Guest, from + i + 0.4, 100 + i, name);
                    }
                });
                T.Check(c.Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("times on the host")) == wrong, what + ": " + All(c));
                if (!wrong) Same($"Said by the step: snd/ImpactAir 8 more on slot 1 ({Why})", string.Join("; ", c.SaidBySteps), "counted in a line of its own");
                else if (word != "") T.Check(c.SaidBySteps.Single().Contains(" 0 more"), "not needed: " + All(c));
            }
        }

        // attack-meets-4 2027-01-01_04-53-04, 80.6 s: the stone hand crumbles on the guest after the long frame of the step, once, and never on the host.
        [Test]
        private static void OneMoreIsLeftOutOnlyInTheStep()
        {
            foreach (var (what, at, says, wrong) in new[]
            {
                ("in the step", 88.158, true, false), ("without the word", 88.158, false, true), ("before the step", 84.0, true, true), ("long after it", 93.0, true, true),
            })
            {
                var c = Compare(s =>
                {
                    Heard(s.Host, 75, 1, "EarthCrumble");
                    Heard(s.Guest, 75, 1, "EarthCrumble");
                    if (says) Says(s.Guest, 88.0, 88.378, "snd/EarthCrumble");
                    Heard(s.Guest, at, 2, "EarthCrumble");
                });
                T.Check(c.Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("EarthCrumble")) == wrong, what + ": " + All(c));
            }
        }

        // What lies beside the step is judged by itself: as many more without a word are as red as without the eight that have one.
        [Test]
        private static void TheOnesWithAWordDoNotCoverTheOthers()
        {
            foreach (var (others, wrong) in new[] { (6, false), (7, true) })
            {
                var c = Compare(s =>
                {
                    Says(s.Guest, 40, 49, "snd/ImpactAir");
                    for (int i = 0; i < 10; i++) { Heard(s.Host, 40 + i, i); Heard(s.Guest, 40 + i, i); }
                    for (int i = 0; i < 8; i++) Heard(s.Guest, 40.4 + i, 100 + i);
                    for (int i = 0; i < others; i++) Heard(s.Guest, 55 + i * 0.4, 200 + i);
                    Heard(s.Host, 56, 300); // for the rule that wants one; it takes one of them away here
                });
                T.Check(c.Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("times on the host")) == wrong, $"{others} others: {All(c)}");
            }
        }

        // One that the other screen never has within two seconds (ground-aims 2026-12-30_10-00-49, 114.3 s), sounds and effects, and on either screen.
        [Test]
        private static void OneAloneMayBeMissingWhereTheStepSaysSo()
        {
            foreach (string kind in new[] { "snd", "cos" })
                foreach (bool lonelyOnHost in new[] { true, false })
                    foreach (bool hostSays in new[] { false, true })
                        foreach (var (what, at, more, name, wrong) in new[]
                            { ("as said", 50.3, lonelyOnHost == hostSays, "Test", false), ("just after it", 53.0, lonelyOnHost == hostSays, "Test", false), ("before it", 49.5, lonelyOnHost == hostSays, "Test", true),
                              ("the other way", 50.3, lonelyOnHost != hostSays, "Test", true), ("another name", 50.3, lonelyOnHost == hostSays, "Other", true) })
                        {
                            var c = Compare(s =>
                            {
                                Says(hostSays ? s.Host : s.Guest, 50, 52, more ? kind + "/Test" : "-", more ? "-" : kind + "/Test", hostSays ? "0" : "1");
                                foreach (var screen in new[] { s.Host, s.Guest })
                                    if (kind == "snd") Heard(screen, 40, 1, name); else Seen(screen, 40, 1, name);
                                var lonely = lonelyOnHost ? s.Host : s.Guest;
                                if (kind == "snd") Heard(lonely, at, 2, name); else Seen(lonely, at, 2, name);
                            });
                            T.Check(c.Mismatches.Any(m => m.Kind == kind && m.Text.Contains(name)) == wrong, $"{kind}, only on the {(lonelyOnHost ? "host" : "guest")}, said by the {(hostSays ? "host" : "guest")}, {what}: {All(c)}");
                        }
        }

        [Test]
        private static void NothingIsLeftOutWithoutAnEnd()
        {
            var c = Compare(s =>
            {
                s.Guest.Add(New(50, "apart", "step", "1", "1", Why, "snd/Test", "-"));
                foreach (var screen in new[] { s.Host, s.Guest }) Heard(screen, 40, 1, "Test");
                Heard(s.Guest, 50.3, 2, "Test");
            });
            T.Check(c.Mismatches.Any(m => m.Text.Contains("sound Test")), All(c));
            T.Check(c.Warnings.Any(w => w.Contains("never said that it is over") && w.Contains(Why)), string.Join(" | ", c.Warnings));
        }

        [Test]
        private static void OnlyWholeNamesOfWhatPassesMayBeSaid()
        {
            foreach (string good in new[] { "snd/ImpactAir", "cos/HitSparkEmitter", "cos/Flash.e7" }) T.Check(Comparer.MayBeSaid(good), good);
            foreach (string bad in new[] { "*", "snd/*", "cos/Flash.*", "snd/", "ImpactAir", "", "wiz/1", "est/Attack", "atk/Spin", "prj/IceLance", "hp/w1", "cos/RoundTitle.ready", "snd/Impact Air" })
            {
                T.Check(!Comparer.MayBeSaid(bad), bad);
                if (bad == "") continue; // in a recording it is "-", nothing left out
                var c = Compare(s => Says(s.Guest, 50, 52, bad));
                T.Check(c.Mismatches.Any(m => m.Text.Contains("may not leave out")), $"\"{bad}\": {All(c)}");
            }
        }

        [Test]
        private static void ANameThatNoRunNeededIsTold()
        {
            string root = Path.Combine(Path.GetTempPath(), "wol-said-" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (var (run, lines) in new[]
                {
                    ("2026-12-30_01-00-00_L0_a", new[] { "Said by the step: snd/Old 0 more on slot 1 (before)" }),
                    ("2026-12-30_02-00-00_L0_a", new[] { "Said by the step: snd/A 0 more on slot 1 (x (y))", "Said by the step: snd/B 0 fewer on slot 1 (z)", "Said by the step: snd/B 2 more on slot 1 (z)" }),
                    ("2026-12-30_03-00-00_L0_a", new[] { "Said by the step: snd/A 3 more on slot 2 (x (y))" }),
                })
                {
                    Directory.CreateDirectory(Path.Combine(root, run));
                    File.WriteAllLines(Path.Combine(root, run, "compare.txt"), lines);
                }
                Directory.CreateDirectory(Path.Combine(root, "2026-12-30_04-00-00_L0_without"));
                Same("snd/B fewer (z)", string.Join("; ", Comparer.NeverNeeded(root, "2026-12-30_02")), "since the second run");
                var output = new StringWriter();
                Same(0, Program.Run(new[] { "never-needed", root }, output), "exit code");
                Same(2, output.ToString().Split('\n').Count(l => l.Contains("no run needed")), output.ToString());
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }
    }
}

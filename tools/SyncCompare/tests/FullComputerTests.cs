using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SyncCompare.Tests
{
    // A frame rate that fell because other programs had the processors is no fault and no pass: the run is played again. Every neighbour of it stays a fault.
    internal static class FullComputerTests
    {
        private static readonly Dictionary<string, Rule> Default = Rules.Load();
        private static Ev Feel(double t, params string[] f) => new Ev { T = CompareTests.At(t), Kind = "feel", Key = "-", F = f };

        // moments-1 2026-12-30_00-38-13, 128.8 s, host: 39 frames per second for 10 s, 13 long frames of 1246 ms in all, in which the main thread ran 188; computer 100 % busy; the mod 42 ms of each second.
        private sealed class Case
        {
            public double Busy = 100, Ran = 0.15, Mod = 42, ModElsewhere = 32, Test = 20;
            public int Frames = 40;
            public double From = 40, To = 60;
        }

        private static void Add(List<Ev> list, Case c, bool stretches = true)
        {
            foreach (var e in list.Where(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T >= CompareTests.At(c.From) && e.T < CompareTests.At(c.To))) e.F = new[] { "frameMs", "30.00" };
            var more = new List<Ev>();
            for (int i = 0; i < c.Frames; i++)
            {
                double t = c.From + 0.3 + i * (c.To - c.From) / Math.Max(1, c.Frames);
                more.AddRange(new[]
                {
                    Feel(t, "hitchMs", "96.00"), Feel(t, "hitchGc", "0", "300"), Feel(t, "hitchModMs", "9.00", "sync recorder", "3.00"), Feel(t, "hitchModCpuMs", "0.00"),
                    Feel(t, "hitchCpuMs", FormattableString.Invariant($"{96 * c.Ran:0.00}")), Feel(t, "hitchBusyPct", FormattableString.Invariant($"{c.Busy:0.00}"), "75"),
                });
            }
            if (stretches)
                for (int s = 10; s < 100; s += 10)
                {
                    double mod = s > c.From && s - 10 < c.To ? c.Mod : c.ModElsewhere;
                    more.Add(Feel(s + 0.01, "modMsPerSec", FormattableString.Invariant($"{mod + c.Test:0.00}"), FormattableString.Invariant($"enemy stream {mod - 1:0.0}, autotest {c.Test:0.0}")));
                }
            // Several of one moment keep their order.
            list.AddRange(more);
            var sorted = list.Select((e, i) => (e, i)).OrderBy(x => x.e.T).ThenBy(x => x.i).Select(x => x.e).ToList();
            list.Clear();
            list.AddRange(sorted);
        }

        private static (int Code, string Said) Run(Session s, string beside = "")
        {
            string folder = Path.Combine(Path.GetTempPath(), "synccompare-full-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string host = Path.Combine(folder, "rec_host_0.wolrec"), guest = Path.Combine(folder, "rec_client2_1.wolrec");
                File.WriteAllText(host, s.HostText());
                File.WriteAllText(guest, s.GuestText());
                var output = new StringWriter();
                return (Program.Run(beside == "" ? new[] { host, guest, "--all" } : new[] { host, guest, "--beside", beside, "--all" }, output), output.ToString());
            }
            finally { Directory.Delete(folder, true); }
        }

        private static Comparer Compare(Session s)
        {
            T.WithItselfDone = int.MaxValue / 2; // what is judged here is said of each game alone
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Default);
        }

        [Test]
        private static void AFullComputerIsNeitherGoodNorAFault()
        {
            foreach (bool onHost in new[] { true, false })
            {
                var s = new Session();
                Add(onHost ? s.Host : s.Guest, new Case());
                var c = Compare(s);
                T.Check(c.Mismatches.Count == 1 && c.OnlyTheComputer && c.Mismatches[0].Text.Contains("The computer was full: 100 % busy"), $"host {onHost}: " + string.Join(" | ", c.Mismatches.Select(m => m.Text)));
                var (code, said) = Run(s);
                T.Check(code == 3 && said.Contains("RESULT: COMPUTER TOO FULL"), $"host {onHost}: exit code {code}, {said.Split('\n').LastOrDefault(l => l.StartsWith("RESULT"))}");
            }
        }

        // rooms-fire-2 at 120, 2026-12-31_18-40-48, 76.3 s: 40 pictures a second for 10 s with a single frame over 50 ms, while the computer's owner played something else.
        [Test]
        private static void ARunBesideTheOwnersOwnGameIsPlayedAgain()
        {
            foreach (var (what, one, beside, code) in new[]
            {
                ("as recorded", new Case { Frames = 1 }, "Rounds 100 %", 3), ("nobody noted anything", new Case { Frames = 1 }, "", 1),
                ("the mod is dear in the stretch", new Case { Frames = 1, Mod = 160 }, "Rounds 100 %", 1), ("the mod is dearer in the whole run", new Case { Frames = 1, Mod = 95, ModElsewhere = 95 }, "Rounds 100 %", 1),
                ("the test's own script", new Case { Frames = 1, Test = 300 }, "Rounds 100 %", 1),
            })
            {
                var s = new Session();
                Add(s.Host, one);
                var (is_, said) = Run(s, beside);
                T.Check(is_ == code && (code != 3 || said.Contains("shared with Rounds 100 %")), $"{what}: exit code {is_}");
            }
            // Any other row stays a fault.
            var other = new Session();
            Add(other.Host, new Case { Frames = 1 });
            other.Guest.RemoveAll(e => e.Kind == "wst" && e.T >= CompareTests.At(70) && e.T < CompareTests.At(80));
            T.Check(Run(other, "Rounds 100 %").Code == 1, "something else differs too");
        }

        [Test]
        private static void WhatElseCanMakeAGameSlowStaysAFault()
        {
            foreach (var (what, one) in new[]
            {
                ("a computer with room", new Case { Busy = 67 }),
                ("the game's thread ran most of the frames: a patch or the game itself", new Case { Ran = 0.9 }),
                ("it ran six parts of ten", new Case { Ran = 0.6 }),
                ("the mod is dear in the stretch", new Case { Mod = 160 }),
                ("the mod is dearer in the whole run", new Case { Mod = 95, ModElsewhere = 95 }),
                ("the test's own script", new Case { Test = 300 }),
                ("too few long frames to tell", new Case { Frames = 9 }),
                ("no long frame at all", new Case { Frames = 0 }),
            })
            {
                var s = new Session();
                Add(s.Host, one);
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Text.Contains("frames per second")) && c.Mismatches.TrueForAll(m => !m.Computer), what + ": " + string.Join(" | ", c.Mismatches.Select(m => m.Text)));
                T.Check(Run(s).Code == 1, what + ": exit code");
            }
            var silent = new Session();
            Add(silent.Host, new Case(), stretches: false);
            T.Check(!Compare(silent).OnlyTheComputer, "a recording that does not say what the mod took");
        }

        [Test]
        private static void NothingHidesBehindTheComputer()
        {
            var s = new Session();
            Add(s.Host, new Case());
            foreach (var e in s.Guest.Where(e => e.Kind == "wiz" && e.Key == "0" && e.T >= CompareTests.At(70) && e.T <= CompareTests.At(72))) e.F[4] = "3";
            var c = Compare(s);
            T.Check(c.Mismatches.Any(m => m.Computer) && c.Mismatches.Any(m => !m.Computer) && !c.OnlyTheComputer, "a wizard that looks the other way: " + c.Mismatches.Count);
            T.Check(Run(s).Code == 1, "exit code beside another difference");

            // A later stretch in which the computer had room.
            var two = new Session();
            Add(two.Host, new Case { To = 52 });
            Add(two.Host, new Case { From = 70, To = 90, Busy = 60 }, stretches: false);
            var found = Compare(two).Mismatches;
            T.Check(found.Count == 1 && !found[0].Computer && found[0].T >= CompareTests.At(60), "the later one is told: " + string.Join(" | ", found.Select(m => (m.T - Session.T0) + " " + m.Text)));

            var cut = new Session();
            Add(cut.Host, new Case());
            cut.Guest.RemoveAll(e => e.Kind == "end");
            if (!Recording.Parse(cut.GuestText(), "guest").Complete) T.Check(Run(cut).Code != 3, "a recording that was cut short is never only the computer's");
        }
    }
}

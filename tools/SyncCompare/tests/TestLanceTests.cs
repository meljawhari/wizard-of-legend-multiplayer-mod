using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // The lance that the grid of moments throws on the host alone (TestLance.cs), as recorded in moments 2026-12-28_12-33-32 at 338.7 s.
    internal static class TestLanceTests
    {
        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + (long)ms, Kind = kind, Key = key, F = f };

        private static readonly Ev[] Lance =
        {
            New(0, "atk", "7130", "-", "FrostLancerIceLance", "0.00", "24.10"),
            New(0, "prj", "7035", "-", "IceLance", "0.00", "24.60"),
            New(1, "snd", "7357", "IceFormQuick", "0.00", "24.60", "1", "0", "0"),
            New(1, "cos", "7677", "IcicleFormEffect", "0.00", "24.60"),
            New(31, "snd", "7361", "ImpactNegate", "0.00", "23.92", "1", "0", "0"),
            New(33, "cos", "7681", "IcicleBreakEffect", "0.00", "24.00"),
            New(33, "snd", "7362", "IceExplode", "0.00", "24.00", "1", "0", "0"),
        };

        private static Comparer Run(bool said, params Ev[] more) => Run(said, new Ev[0], more);

        private static Comparer Run(bool said, Ev[] onGuest, params Ev[] more) => Run(said, onGuest, Lance, more);

        private static Comparer Run(bool said, Ev[] onGuest, Ev[] lance, Ev[] more, bool slow = true)
        {
            var s = new Session(0);
            if (!slow) foreach (var screen in new[] { s.Host, s.Guest }) screen.RemoveAll(e => e.Kind == "slow");
            foreach (var screen in new[] { s.Host, s.Guest }) screen.Add(New(-3000, "snd", "9", "Step", "0.00", "0.00", "1", "0", "0")); // else sounds are not compared
            if (said) s.Host.Add(New(0, "apart", "lance", "1", "1"));
            s.Host.AddRange(lance);
            s.Host.AddRange(more);
            s.Guest.AddRange(onGuest);
            foreach (var screen in new[] { s.Host, s.Guest })
            {
                var sorted = screen.OrderBy(e => e.T).ToList();
                screen.Clear();
                screen.AddRange(sorted);
            }
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
        }

        private static List<string> Told(Comparer c) => c.Mismatches.Where(m => Math.Abs(m.T - Session.T0 - 50000) < 2000).Select(m => $"{m.Kind} {m.Text}").ToList();

        [Test]
        private static void TheLanceOfTheTestIsLeftOut()
        {
            var c = Run(true);
            T.Check(Told(c).Count == 0, string.Join(" | ", Told(c)));
            T.Check(c.Lances.Thrown == 1 && c.Lances.LeftOut == Lance.Length, $"counted: {c.Lances}");
        }

        // moments-2 2026-12-28_13-30-48, 167.7 s: a signature began with it, and the lance flew for 944 ms.
        [Test]
        private static void InSlowMotionTheLanceFliesLonger()
        {
            foreach (bool slow in new[] { true, false })
            {
                var end = New(944, "cos", "7691", "IcicleBreakEffect", "0.00", "19.80"); // the session has 0.85 s of slow motion from 0.2 s on
                var lance = Lance.Where(e => e.F[0] != "IcicleBreakEffect").ToArray();
                var c = Run(true, new Ev[0], lance, new[] { end }, slow);
                T.Check(Told(c).Exists(t => t.Contains("IcicleBreakEffect")) != slow, $"slow {slow}: {string.Join(" | ", Told(c))}");
            }
        }

        // moments-random-versus 2026-12-29_21-38-30, 142.3 s: it carried a wizard into a wall, stood there and broke 583 ms after the throw. "went" is the recorder's word of its end.
        [Test]
        private static void OneThatStandsInAWallBreaksLater()
        {
            foreach (string shot in new[] { "p7035", "p7034" })
            {
                var lance = Lance.Where(e => e.F[0] is not ("IcicleBreakEffect" or "IceExplode" or "ImpactNegate")).ToArray();
                var c = Run(true, new Ev[0], lance, new[]
                {
                    New(583, "cos", "7691", "IcicleBreakEffect", "0.00", "20.55"), New(583, "snd", "7692", "IceExplode", "0.00", "20.55", "1", "0", "0"),
                    New(586, "went", shot, "0.00", "20.55"),
                }, slow: false);
                T.Check(Told(c).Exists(t => t.Contains("IceExplode")) != (shot == "p7035"), $"{shot} is gone: {string.Join(" | ", Told(c))}");
            }
        }

        // moments-random 2026-12-29_00-15-02, 290.7 s: a relic threw it back, and it broke 4 units above the place where it was thrown.
        [Test]
        private static void ThrownBackItBreaksElsewhere()
        {
            foreach (bool back in new[] { true, false })
            {
                var lance = Lance.Where(e => e.F[0] is not ("IcicleBreakEffect" or "IceExplode" or "ImpactNegate")).ToArray();
                var more = new List<Ev> { New(247, "cos", "7691", "IcicleBreakEffect", "-0.76", "28.74"), New(247, "snd", "7692", "IceExplode", "-0.76", "28.74", "1", "0", "0") };
                if (back) more.Add(New(32, "cos", "7682", "ReflectEffect", "0.11", "23.55"));
                if (back) more.Add(New(32, "snd", "7683", "ImpactReflect", "0.05", "23.55", "1", "0", "0"));
                var c = Run(true, new Ev[0], lance, more.ToArray());
                T.Check(Told(c).Count == 0 == back, $"back {back}: {string.Join(" | ", Told(c))}");
            }
        }

        [Test]
        private static void WhatTheGuestHadTooStays()
        {
            var both = Run(true, onGuest: new[] { New(20, "snd", "7375", "ImpactNegate", "0.00", "24.40", "1", "0", "0") });
            T.Check(Told(both).Count == 0 && both.Lances.LeftOut == Lance.Length - 1, $"{both.Lances}: {string.Join(" | ", Told(both))}");
        }

        [Test]
        private static void EveryOtherLanceIsTold()
        {
            var c = Run(false);
            T.Check(Told(c).Exists(t => t.Contains("IceLance")) && c.Lances.Thrown == 0, "the test did not say so: " + string.Join(" | ", Told(c)));
            foreach (var (what, ev) in new[]
            {
                ("a second burst", New(60, "cos", "7690", "IcicleBreakEffect", "0.00", "23.50")),
                ("a burst elsewhere", New(20, "cos", "7680", "IcicleBreakEffect", "6.00", "24.00")),
                ("a burst long after", New(900, "cos", "7691", "IcicleBreakEffect", "0.00", "24.00")),
                ("another effect", New(33, "cos", "7682", "FireExplosion", "0.00", "24.00")),
                ("another shot", New(1, "prj", "7036", "w1", "Fireball", "0.00", "24.60")),
            })
            {
                var told = Told(Run(true, ev));
                T.Check(told.Count > 0 && told.All(t => t.Contains(ev.F[ev.Kind == "prj" ? 1 : 0])), $"{what}: {string.Join(" | ", told)}");
            }
        }
    }
}

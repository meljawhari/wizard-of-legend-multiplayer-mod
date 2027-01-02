using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // The missile that missile-cloud makes on the guest alone (TestMade.cs), as recorded in missile-cloud-versus 2027-01-01_15-50-02 from 59.7 s on, and everything near it that stays a fault.
    internal static class TestMadeTests
    {
        private const string Why = "a missile of this screen only";

        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + (long)ms, Kind = kind, Key = key, F = f };

        private static Ev[] Missile(int prj = 976, int atk = 977, double at = 0) => new[]
        {
            New(at, "atk", atk.ToString(), "w1", "SummonHomingMissiles", "29.00", "-20.10"),
            New(at + 3, "prj", prj.ToString(), "w1", "HomingMissile", "29.00", "-20.10", "4-4-4-4", "Effect"),
        };

        private static Ev[] End(int prj = 976, int atk = 977, double at = 480) => new[]
        {
            New(at, "cos", (prj + 10000).ToString(), "HitSparkEmitter", "39.82", "-18.22", "4.00", "90", "4-4-4-4", "Effect"),
            New(at, "cos", (prj + 20000).ToString(), "FireExplosion", "39.82", "-18.22", "0.00", "0", "4-4-4-4", "Effect"),
            New(at + 4, "went", "p" + prj, "39.58", "-18.22"),
            New(at + 4, "went", "a" + atk, "39.58", "-18.22"),
        };

        private static Ev[] Word(int prj = 976, int atk = 977, double at = 0, string name = "HomingMissile") => new[]
        {
            New(at, "apart", "made", "1", "1", "a" + atk, "SummonHomingMissiles", Why),
            New(at + 3, "apart", "made", "1", "1", "p" + prj, name, Why),
        };

        private static Comparer Run(Ev[] onHost, params Ev[][] onGuest)
        {
            var s = new Session(0);
            s.Host.AddRange(onHost);
            foreach (var some in onGuest) s.Guest.AddRange(some);
            s.Host.ByTime();
            s.Guest.ByTime();
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
        }

        private static readonly Ev[] Nothing = new Ev[0];

        private static string Told(Comparer c) => string.Join(" ", c.Mismatches.Where(m => Math.Abs(m.T - Session.T0 - 50000) < 3000).Select(m => m.Kind).OrderBy(k => k, StringComparer.Ordinal));
        private static string All(Comparer c) => string.Join(" | ", c.Mismatches.Select(m => m.Text).Concat(c.Warnings));

        private static void Is(string wanted, Comparer c, string what) => T.Check(Told(c) == wanted, $"{what}: \"{Told(c)}\" instead of \"{wanted}\": {All(c)}");

        [Test]
        private static void WhatTheStepMadeIsLeftOutAndPrinted()
        {
            var c = Run(Nothing, Word(), Missile(), End());
            Is("", c, "as recorded");
            string left = string.Join("; ", c.MadeOnGuest.LeftOut);
            foreach (string one in new[] { "1 atk/SummonHomingMissiles", "1 prj/HomingMissile", "1 cos/HitSparkEmitter", "1 cos/FireExplosion" }) T.Check(left.Contains($"{one} on slot 1 ({Why})"), $"{one} is counted: {left}");
            T.Check(!c.MadeOnHost.LeftOut.Any() && c.MadeOnGuest.Wrong.Count == 0, "nothing on the host, nothing wrong");
            Is("", Run(Nothing, Word(), Missile()), "it is still there as the recording ends");
        }

        [Test]
        private static void WithoutTheWordItIsAFault()
        {
            string told = Told(Run(Nothing, Missile(), End()));
            foreach (string kind in new[] { "atk", "prj", "cos" }) T.Check(told.Split(' ').Contains(kind), $"{kind}: {told}");
            // The word of the step as a whole excuses nothing.
            T.Check(Told(Run(Nothing, new[] { New(0, "apart", "step", "1", "1", Why) }, Missile(), End())) == told, "StepApart alone");
        }

        [Test]
        private static void AMissileThatTheTestDidNotMakeIsAFault()
        {
            Is("atk prj", Run(Nothing, Word(), Missile(), Missile(978, 979, 200)), "a second one on the guest, in the same moment and at the same place");
            Is("atk prj", Run(Missile(), Word(978, 979, 200), Missile(978, 979, 200)), "one of the host's that the guest has not: the test's own does not stand in for it");
            Is("", Run(Missile(at: 100), Word(), Missile(), Missile(978, 979, 110)), "one that both have, beside the test's");
        }

        [Test]
        private static void WhenItStrikesSomebodyItIsAFault()
        {
            Ev At(double ms, string kind, string key) => New(ms, kind, key, "39.00", "-19.00", "500", "Idle", "2", "IdleDown");
            foreach (var (who, body) in new[] { ("a wizard stands there", At(470, "wiz", "0")), ("one comes there", At(500, "wiz", "0")) })
            {
                var c = Run(Nothing, Word(), Missile(), End(), new[] { body });
                T.Check(c.Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("HitSparkEmitter")), who + ": " + All(c));
            }
            var hurt = Run(Nothing, Word(), Missile(), End(), new[] { New(480, "hp", "w0", "480", "500") });
            T.Check(hurt.MadeOnGuest.LeftOut.All(left => !left.Contains(" hp/")), "health is never left out");
        }

        [Test]
        private static void ItsEndIsThatOfTheShotItself()
        {
            Ev Spark(double ms, string x) => New(ms, "cos", "31000", "HitSparkEmitter", x, "-18.22", "4.00", "90", "4-4-4-4", "Effect");
            foreach (var (what, spark) in new[] { ("before its end", Spark(380, "39.82")), ("elsewhere", Spark(480, "35.00")) })
            {
                var c = Run(Nothing, Word(), Missile(), End().Skip(1).ToArray(), new[] { spark });
                T.Check(c.Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("HitSparkEmitter")), what + ": " + All(c));
            }
            var other = Run(Nothing, Word(), Missile(), End(), new[] { New(480, "cos", "31000", "IceExplode", "39.82", "-18.22", "1.00", "0", "4-4-4-4", "Effect") });
            T.Check(other.Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("IceExplode")), "what such a shot does not show: " + All(other));
        }

        [Test]
        private static void AWordThatDoesNotFitLeavesOutNothing()
        {
            foreach (var (what, word) in new[]
            {
                ("another name", new[] { New(3, "apart", "made", "1", "1", "p976", "Fireball", Why) }), ("another number", new[] { New(3, "apart", "made", "1", "1", "p975", "HomingMissile", Why) }),
                ("long after it", new[] { New(500, "apart", "made", "1", "1", "p976", "HomingMissile", Why) }), ("something else", new[] { New(3, "apart", "made", "1", "1", "c976", "HomingMissile", Why) }),
            })
            {
                var c = Run(Nothing, word, Missile());
                Is("atk prj", c, what);
                T.Check(c.Warnings.Any(w => w.Contains("is not there, so nothing is left out")), what + ": no warning: " + All(c));
            }
        }
    }
}

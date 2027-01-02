using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    /// <summary>What becomes of a state that one screen has shorter than a glimpse and the other longer is decided for both together (GLIMPSEPAIR), and nothing that only one screen shows goes with it.</summary>
    internal static class GlimpsePairTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static List<string> Rows(string kind, string key, (double At, string State)[] host, (double At, string State)[] guest, out List<string> rules, double stoodMs = 0, double stoodUntil = 49.990, double hostStoodMs = 0, double hostStoodUntil = 49)
        {
            var s = new Session { TripMs = 7 };
            foreach (var (side, all) in new[] { (s.Host, host), (s.Guest, guest) })
            {
                if (kind == "est")
                {
                    side.Add(New(48, "esp", key, "Knight", "1.00", "2.00"));
                    side.Add(New(48.5, "est", key, "Stand"));
                    for (double t = 48.1; t < 56; t += 0.1) side.Add(New(t, "ene", key, "1.00", "2.00", "31", all.LastOrDefault(x => x.At <= t).State ?? "Stand"));
                }
                side.RemoveAll(e => e.Kind == kind && e.Key == key && e.T >= Session.T0 + 49000 && e.T < Session.T0 + 52000);
                foreach (var (at, state) in all) side.Add(kind == "est" ? New(at, kind, key, state) : New(at, kind, key, state, state.StartsWith("Use") || state.EndsWith("Basic") ? state : "-"));
            }
            if (stoodMs > 0) s.Guest.Add(New(stoodUntil, "feel", "-", "hitchMs", Session.N(stoodMs)));
            if (hostStoodMs > 0) s.Host.Add(New(hostStoodUntil, "feel", "-", "hitchMs", Session.N(hostStoodMs)));
            s.Host.ByTime();
            s.Guest.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            rules = c.Excused.Select(e => e.Rule).Distinct().ToList();
            return c.Mismatches.Where(m => m.Kind == kind).Select(m => m.Text).ToList();
        }

        private static (double, string)[] With((double At, string State)[] all, params (double, string)[] more) => all.Concat(more).OrderBy(x => x.Item1).ToArray();
        private static (double, string)[] Without((double At, string State)[] all, params double[] at) => all.Where(x => !at.Contains(x.At)).ToArray();

        // versus-match 2026-12-29_00-31-13, 204.5 s, as recorded: 49 ms of standing before a cast that only its player saw, 83 on the host.
        private static readonly (double, string)[] CastHost = { (50.153, "Hurt"), (50.209, "Idle"), (50.279, "Hurt"), (50.328, "Idle"), (50.411, "Hurt"), (50.475, "Idle"), (50.707, "AirSpinBasic"), (51.189, "Idle") };
        private static readonly (double, string)[] CastGuest = { (50.154, "Hurt"), (50.209, "Idle"), (50.278, "Hurt"), (50.332, "Idle"), (50.381, "UseIceChakram"), (50.436, "Hurt"), (50.476, "Idle"), (50.678, "AirSpinBasic"), (51.158, "Idle") };

        // versus-match-chaos 2026-12-29_20-35-48, 142.2 s: the stand came 0.22 s late, and a run before it was the guest's alone.
        private static readonly (double, string)[] RunHost = { (49.295, "AirSpinBasic"), (49.769, "Idle"), (50.031, "Run"), (50.657, "Idle") };
        private static readonly (double, string)[] RunGuest = { (49.300, "AirSpinBasic"), (49.830, "Run"), (49.991, "Idle"), (50.047, "Run"), (50.675, "Idle") };

        // versus-match-chaos 2027-01-01_20-01-42, 148.6 s, as recorded: all games stood still for 430 ms, and only the host's ghoul had begun its chase before that.
        private static readonly (double, string)[] StoodHost = { (49.050, "Hurt"), (49.415, "Chase"), (49.481, "Hurt"), (49.689, "Chase"), (50.166, "Hurt"), (50.171, "Hurt"), (50.370, "Chase"), (50.436, "Hurt"), (50.654, "Chase") };
        private static readonly (double, string)[] StoodGuest = { (49.078, "Hurt"), (49.510, "Chase"), (49.527, "Hurt"), (50.176, "Chase"), (50.188, "Hurt"), (50.458, "Chase"), (50.475, "Hurt"), (50.826, "Chase") };

        [Test]
        private static void AChaseThatBothScreensHadInOneStandstill()
        {
            foreach (var (what, hosts, guests, guest, clean) in new[]
            {
                ("as recorded", 426.93, 430.32, StoodGuest, true), ("the host's game went on", 0, 430.32, StoodGuest, false), ("the guest's game went on", 426.93, 0, StoodGuest, false),
                ("the guest never chased", 426.93, 430.32, Without(StoodGuest, 50.176), false),
            })
            {
                var found = Rows("est", "900", StoodHost, guest, out var rules, guests, 50.176, hosts, 50.180);
                T.Check(found.Count == 0 == clean && rules.Contains("StoodInTheSameStandstill") == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}; {string.Join(" ", rules)}");
            }
        }

        // spells-fire 2027-01-01_19-27-02, 59.4 s, as recorded, 9 s earlier: the second way back was one picture of the host's, which took 81 ms.
        private static readonly (double, string)[] BackHost = { (49.507, "Hurt"), (49.920, "Chase"), (49.937, "GoBack"), (50.103, "Chase"), (50.202, "GoBack"), (50.300, "Chase") };
        private static readonly (double, string)[] BackGuest = { (49.538, "Hurt"), (50.001, "GoBack"), (50.172, "Chase"), (50.366, "Chase") };

        [Test]
        private static void AStateOfOneLongPictureWasNeverSent()
        {
            var found = Rows("est", "900", BackHost, BackGuest, out var rules, hostStoodMs: 81.1, hostStoodUntil: 50.306);
            T.Check(found.Count == 0, "it chases all the while on both: " + string.Join(" | ", found));
            T.Check(rules.Contains("EnteredAnewWhereTheHostsGoesOn"), "by that decision, of " + string.Join(" ", rules));
        }

        [Test]
        private static void WithoutTheLongPictureOrWithAnotherStateTheRowStays()
        {
            Rows("est", "900", BackHost, BackGuest, out var rules);
            T.Check(!rules.Contains("EnteredAnewWhereTheHostsGoesOn"), "in ordinary pictures the host's was sent, and that decision has no part in it");
            T.Check(Rows("est", "900", With(Without(BackHost, 50.300), (50.900, "Chase")), With(Without(BackGuest, 50.366), (50.960, "Chase")), out _, hostStoodMs: 81.1, hostStoodUntil: 50.306).Count > 0,
                "the host's went back for 0.7 s, far longer than its long picture");
            T.Check(Rows("est", "900", BackHost, With(Without(BackGuest, 50.366), (50.366, "Attack")), out _, hostStoodMs: 81.1, hostStoodUntil: 50.306).Count > 0, "the guest's attacks instead");
            T.Check(Rows("est", "900", BackHost, With(BackGuest, (50.700, "Chase")), out _, hostStoodMs: 81.1, hostStoodUntil: 50.306).Count > 0, "the guest's enters it once more, by itself");
        }

        [Test]
        private static void TwoStandsThatBothScreensShowStayTwo()
        {
            var found = Rows("wst", "1", CastHost, CastGuest, out var rules, 110, 50.436);
            T.Check(!found.Exists(m => m.Contains("Idle")), "both stands are on both screens: " + string.Join(" | ", found));
            T.Check(rules.Contains("ApartByACastIntoAStun"), "by that decision, of " + string.Join(" ", rules));
        }

        [Test]
        private static void WithOneStateTooManyTheRowStays()
        {
            var found = Rows("wst", "0", RunHost, RunGuest, out _, 60);
            T.Check(found.Count > 0, "a run that only the guest shows: " + string.Join(" | ", found));
        }

        // moments-1 2026-12-30_00-21-38, 335.8 s, a knight between blows: every state on both, 99 and 52 ms of standing on the host, 55 and 16 on the guest.
        // In the run itself the row stays: the same stretch, open since 333.3 s, has 13 blows of the host's that the guest never showed one by one. Here is the part without them.
        private static readonly (double, string)[] KnightHost = { (49.567, "Hurt"), (49.649, "Hurt"), (49.931, "GoBack"), (49.948, "Idle"), (50.047, "Hurt"), (50.329, "GoBack"), (50.346, "Idle"), (50.398, "Hurt"), (50.677, "GoBack"), (50.693, "Idle") };
        private static readonly (double, string)[] KnightGuest = { (49.573, "Hurt"), (49.673, "Hurt"), (50.021, "Idle"), (50.076, "Hurt"), (50.419, "Idle"), (50.435, "Hurt"), (50.816, "Idle") };

        [Test]
        private static void TheSameStatesInTheSameOrderAreNoRow()
        {
            var found = Rows("est", "900", KnightHost, KnightGuest, out _);
            T.Check(found.Count == 0, "all on both: " + string.Join(" | ", found));
        }

        // The other way about: what only one screen shows, for 300 ms, in the middle of all these pairs.
        [Test]
        private static void AStandOnOneScreenOnlyIsStillFound()
        {
            foreach (var (what, kind, key, host, guest) in new[]
            {
                ("a wizard, the guest's alone", "wst", "1", CastHost, With(CastGuest, (50.75, "Idle"), (51.05, "AirSpinBasic"))),
                ("a wizard, the host's alone", "wst", "1", With(CastHost, (50.75, "Idle"), (51.05, "AirSpinBasic")), CastGuest),
                ("a friend, the guest's alone", "wst", "0", RunHost, With(RunGuest, (50.2, "Idle"), (50.5, "Run"))),
                ("a friend, the host's alone", "wst", "0", With(RunHost, (50.2, "Idle"), (50.5, "Run")), Without(RunGuest, 49.830)),
                ("a knight, the guest's alone", "est", "900", KnightHost, With(KnightGuest, (51.1, "Chase"), (51.4, "Idle"))),
                ("a knight, the host's alone", "est", "900", With(KnightHost, (51.1, "Chase"), (51.4, "Idle")), KnightGuest),
            })
            {
                var before = Rows(kind, key, what.StartsWith("a friend, the host") ? RunHost : what.Contains("host's") ? kind == "est" ? KnightHost : CastHost : host,
                    what.Contains("guest's") ? kind == "est" ? KnightGuest : key == "1" ? CastGuest : RunGuest : guest, out _);
                var found = Rows(kind, key, host, guest, out var rules);
                T.Check(found.Except(before).Any(), $"{what}: found: {string.Join(" | ", found)}; before {string.Join(" | ", before)}; {string.Join(" ", rules)}");
            }
        }

        // A blow that only one of them has is no partner's partner either.
        [Test]
        private static void AStunOnOneScreenOnlyIsStillFound()
        {
            foreach (var (what, host, guest) in new[] { ("the host's alone", KnightHost, Without(KnightGuest, 50.076, 50.419)), ("the guest's alone", Without(KnightHost, 50.047, 50.329, 50.346), KnightGuest) })
            {
                var found = Rows("est", "900", host, guest, out var rules);
                T.Check(found.Count > 0, $"{what}: found, of {string.Join(" ", rules)}");
            }
        }
    }
}

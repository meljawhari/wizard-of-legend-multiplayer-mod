using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SyncCompare.Tests
{
    // MuseumShows.cs: the shows of the tutorial's museum as the second pair of tutorial-path 2027-01-02_10-29-44 has them, and beside them what stays a difference.
    internal static class MuseumShowsTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };
        private static string N(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        private const double Leaves = 67; // the host goes to the next floor at 68.5 s, the guest sooner

        // The five dashes of one round: when, where its puff is, how it is turned.
        private static readonly (double At, double X, double Y, string Turn)[] Zigzag =
            { (0, 10.33, -57.95, "104"), (0.44, 13.83, -56.43, "-104"), (0.88, 10.33, -54.91, "104"), (1.31, 13.83, -53.40, "-104"), (1.74, 9.08, -53.56, "0") };

        private static void Dashes(List<Ev> side, double from, int key, int left = 5, double aside = 0, string lastTurn = "0")
        {
            for (double round = from; round < Leaves - 3; round += 3.49)
                foreach (var (at, x, y, turn) in Zigzag.Take(left))
                {
                    if (round + at < 30.5) continue; // the host is not there yet
                    side.Add(New(round + at, "cos", key++.ToString(), "DashAirBurst", N(x + aside), N(y), "1.00", at > 1.7 ? lastTurn : turn, "4-4-4-1", "Actor"));
                    side.Add(New(round + at, "snd", key++.ToString(), "StandardDash", N(x - 1 + aside), N(y - 1.1), "1", "0", "0", "-1.00", "1.00"));
                }
        }

        // Six arcs in a round of 4.2 s, each with a fire where it ends, and as many more as the last number says.
        private static void Arcs(List<Ev> side, double from, int key, int fires = 1)
        {
            for (double round = from; round < Leaves - 3; round += 4.2)
                for (int i = 0; i < 6; i++)
                {
                    double at = round + i * 0.156;
                    string number = key++.ToString();
                    side.Add(New(at, "atk", number, "w", "ShootFireArc", "52.83", "-36.10"));
                    side.Add(New(at, "prj", number, "-", "FireArc", "52.83", "-36.10", "4-4-4-4", "Effect"));
                    side.Add(New(at, "cos", key++.ToString(), "FireBurst", "53.41", "-36.10", "1.00", "0", "4-4-4-4", "Effect"));
                    side.Add(New(at + 0.02, "turn", "p" + number, i % 2 == 0 ? "35" : "-35", "1.00", "cut"));
                    for (int n = 0; n < fires; n++) side.Add(New(at + 0.32 + n * 0.03, "cos", key++.ToString(), "FireExplosion", N(58.6 + n), "-35.40", "1.00", "0", "4-4-4-4", "Effect"));
                    side.Add(New(at + 0.32, "snd", key++.ToString(), "FireArcEnd", "58.60", "-35.40", "1", "0", "0", "-1.00", "1.00"));
                    side.Add(New(at + 0.32, "went", "p" + number, "58.60", "-35.40"));
                    side.Add(New(at + 0.32, "went", "a" + number, "58.60", "-35.40"));
                }
        }

        private static void Signature(List<Ev> side, double from, int key, bool smoke = true)
        {
            for (double round = from; round < Leaves - 3; round += 5)
            {
                side.Add(New(round, "cos", key++.ToString(), "OverdriveEffects", "81.00", "-19.88", "1.00", "90", "4-4-4-4", "Effect"));
                side.Add(New(round, "snd", key++.ToString(), "PlayerOverdriveActivate", "81.00", "-19.88", "1", "0", "0", "-1.00", "1.00"));
                side.Add(New(round, "snd", key++.ToString(), "FireBlastODStart", "81.00", "-19.38", "1", "0", "0", "-1.00", "1.00"));
                if (smoke) side.Add(New(round + 2, "cos", key++.ToString(), "SmokeEmitter", "82.21", "-22.12", "2.00", "90", "0-0-0-1", "Trail"));
            }
        }

        private static void Cards(List<Ev> side, double from, int key)
        {
            for (double at = from; at < Leaves; at += 2.96) side.Add(New(at, "snd", key++.ToString(), "CardSpawn", "50.00", "-51.75", "1", "0", "0", "-1.00", "1.00"));
        }

        /// <param name="together">both load the museum in one moment</param>
        private static Session InTheMuseum(bool together = false)
        {
            var s = new Session(0);
            foreach (var side in new[] { s.Host, s.Guest })
            {
                // No recording from before the rules for places: those write an effect with its look.
                foreach (var e in side.Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                foreach (var e in side.Where(e => e.Kind == "scene" && e.F[0] == "Floor1"))
                {
                    e.F = new[] { "Tutorial" };
                    if (together) e.T = Session.T0 + (side == s.Host ? 31960 : 32000);
                }
            }
            return s;
        }

        private static Comparer Run(Session s)
        {
            s.Host.ByTime();
            s.Guest.ByTime();
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
        }

        private static readonly string[] Theirs = { "DashAirBurst", "StandardDash", "ShootFireArc", "FireArc", "FireBurst", "FireExplosion", "Smoke", "Overdrive", "FireBlastOD", "CardSpawn" };

        private static List<string> Told(Comparer c) => c.Mismatches.Where(m => Array.Exists(Theirs, m.Text.Contains)).Select(m => m.Kind + " " + m.Text).ToList();

        private static void Is(bool clean, Session s, string what, string says = "")
        {
            var c = Run(s);
            var told = Told(c);
            T.Check(clean ? told.Count == 0 : told.Exists(t => t.Contains(says)), $"{what}: {(clean ? "nothing" : $"\"{says}\"")} should be told: {string.Join(" | ", told)}");
        }

        // By how much the guest's show runs behind: the two dashes that were laid beside each other, at 6.4 s, are those of a guest 0.7 s behind.
        [Test]
        private static void TheDashesOfAGuestThatCameLaterAreItsOwnRound()
        {
            foreach (double behind in new[] { 0.709, 0.989, 0.3, 1.9, 3.0 })
            {
                var s = InTheMuseum();
                Dashes(s.Host, 33.7 - 3.49 - behind, 70000);
                Dashes(s.Guest, 33.7, 70000, aside: -0.1);
                Is(true, s, $"{behind} s behind");
            }
        }

        // All four, and with the arcs and the signature half a round apart: nothing of them within two seconds of the host's.
        [Test]
        private static void AllTheShowsAreJudgedByTheirRounds()
        {
            foreach (double behind in new[] { 0.3, 2.1, 2.5 })
            {
                var s = InTheMuseum();
                foreach (var (side, from) in new[] { (s.Host, 32.5), (s.Guest, 33.5 + behind) })
                {
                    Dashes(side, from, 70000);
                    Arcs(side, from, 80000);
                    Signature(side, from, 90000);
                    Cards(side, from, 95000);
                }
                var c = Run(s);
                T.Check(Told(c).Count == 0, $"{behind} s: {string.Join(" | ", Told(c))}");
                T.Check(c.Museum.Told.Count == 1 && c.Museum.Told[0].Contains("from 32.0 s"), $"the report says it: {string.Join(" | ", c.Museum.Told)}");
            }
        }

        [Test]
        private static void WhatOneScreenLacksOrHasTwiceIsStillTold()
        {
            Session With(Action<Session> guests)
            {
                var s = InTheMuseum();
                Dashes(s.Host, 32.5, 70000);
                Arcs(s.Host, 32.5, 80000);
                Signature(s.Host, 32.5, 90000);
                guests(s);
                return s;
            }
            const double Own = 34.2;
            void Rest(Session s, bool dashes = true, bool arcs = true, bool signature = true)
            {
                if (dashes) Dashes(s.Guest, Own, 70000);
                if (arcs) Arcs(s.Guest, Own, 80000);
                if (signature) Signature(s.Guest, Own, 90000);
            }
            Is(true, With(s => Rest(s)), "as it is");
            Is(false, With(s => { Rest(s, dashes: false); Dashes(s.Guest, Own, 70000, left: 4); }), "the last dash is missing in every round", "DashAirBurst");
            Is(false, With(s => { Rest(s, dashes: false); Dashes(s.Guest, Own, 70000, aside: 1); }), "the figure dashes elsewhere", "DashAirBurst");
            Is(false, With(s => { Rest(s, dashes: false); Dashes(s.Guest, Own, 70000, lastTurn: "104"); }), "one puff is always turned another way", "DashAirBurst");
            // FIREHALFMORE, tutorial-path 2027-01-02_09-57-35: 84 and 126.
            Is(false, With(s => { Rest(s, arcs: false); Arcs(s.Guest, Own, 80000, fires: 2); }), "the host's fires are shown beside the own", "FireExplosion");
            Is(false, With(s => Rest(s, arcs: false)), "no arcs on the guest", "FireArc");
            Is(false, With(s => { Rest(s, signature: false); Signature(s.Guest, Own, 90000, smoke: false); }), "the signature leaves no smoke", "Smoke");
            // Away from all four: of no show, so by the limits of its kind.
            Is(false, With(s => { Rest(s); s.Guest.Add(New(50, "cos", "99000", "FireBurst", "30.00", "-20.00", "1.00", "0", "4-4-4-4", "Effect")); s.Guest.Add(New(50, "cos", "99001", "OverdriveEffects", "30.00", "-20.00", "1.00", "0", "4-4-4-4", "Effect")); }),
                "one that is at no show", "OverdriveEffects");
        }

        [Test]
        private static void WhoLoadedTheMuseumTogetherIsComparedByTimeAndPlace()
        {
            foreach (var (what, together, behind, clean) in new[] { ("together", true, 0.04, true), ("together, and the show is late", true, 0.709, false), ("one came later", false, 0.709, true) })
            {
                var s = InTheMuseum(together);
                Dashes(s.Host, 34.2, 70000);
                Dashes(s.Guest, 34.2 + behind, 70000);
                Is(clean, s, what, "had the turn");
                T.Check(Run(s).Museum.Told.Count == (together ? 0 : 1), what + ": the line in the report");
            }
        }

        // A wizard that dashes among the figures: what is there then can be its own, and is compared as everywhere.
        [Test]
        private static void BesideAPlayerWhoDoesMoreThanWalkNothingIsLeftOut()
        {
            foreach (var (what, x, state, clean) in new[] { ("it dashes there", 11.0, "Dash", false), ("it dashes far away", 40.0, "Dash", true), ("it walks there", 11.0, "Run", true) })
            {
                var s = InTheMuseum();
                Dashes(s.Host, 32.991, 70000);
                Dashes(s.Guest, 33.7, 70000);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind is "wst" or "wiz" && e.Key == "0" && e.T > Session.T0 + 28000 && e.T < Session.T0 + 68000);
                    for (double t = 30.1; t < 65; t += 0.1) side.Add(New(t, "wiz", "0", N(x), "-50.00", "100", t is > 40 and < 60 ? state : "Idle", "1"));
                    side.Add(New(30.05, "wst", "0", "Idle", "-"));
                    side.Add(New(40.05, "wst", "0", state, "-"));
                    side.Add(New(60, "wst", "0", "Idle", "-"));
                }
                Is(clean, s, what, "DashAirBurst");
            }
        }
    }
}

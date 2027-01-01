// LastOfItsOwn.cs: each rule with what was recorded in moments-random-versus 2026-12-31_15-08-59, and with near ones that must still be told.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class LastOfItsOwnTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };
        private static string N(double v) => Session.N(v);

        private static void Check(string what, bool clean, Session s, string rule, string kind)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == kind).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            if (clean) T.Check(c.Excused.Any(e => e.Rule == rule), $"{what}: {rule} counted, of {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
        }

        [Test]
        private static void OneBoomerangOfThePairWasHomeBeforeItsBurst()
        {
            void Case(string what, bool clean, double home = 50.355, double homeX = 29.96, double burstX = 29.99, bool swapped = false, bool lacksAnother = false)
            {
                var s = new Session();
                var (with, without) = swapped ? (s.Guest, s.Host) : (s.Host, s.Guest);
                foreach (var list in new[] { with, without })
                {
                    list.RemoveAll(e => e.Kind == "slow"); // what lies in slow motion is let off
                    void Strike(double t, double x, double y) => list.Add(New(t, "atk", (900 + list.Count).ToString(), "w0", "UseShockBoomerang", N(x), N(y)));
                    list.Add(New(49.8, "prj", "899", "w0", "ShockBoomerang", "23.38", "-23.36"));
                    list.Add(New(50, "prj", "900", "w0", "ShockBoomerang", "29.62", "-15.55"));
                    Strike(50.149, 26.85, -15.88);
                    if (!lacksAnother || list == with) Strike(50.152, 28.38, -17.10);
                    list.Add(New(50.152, "prj", "901", "w0", "ShockLine", "28.38", "-17.10"));
                    Strike(50.165, 28.38, -17.10);
                    Strike(50.299, 27.02, -18.80);
                    list.Add(New(50.299, "prj", "902", "w0", "ShockLine", "27.02", "-18.80"));
                    Strike(50.314, 27.02, -18.80);
                    if (list == with) Strike(50.314, burstX, -21.35);
                    Strike(50.450, 21.76, -17.44);
                    list.Add(New(list == with ? 50.337 : home, "went", "p900", N(list == with ? 29.96 : homeX), "-21.71"));
                    list.Add(New(50.5, "went", "p899", "20.61", "-19.12"));
                }
                Check(what, clean, s, "LastBeatOnOneScreen", "atk");
            }
            Case("as recorded", true);
            Case("on the guest only", true, swapped: true);
            Case("it flew on there and did not burst", false, home: 50.7);
            Case("it was home somewhere else", false, homeX: 25);
            Case("the burst was not where it ended", false, burstX: 33);
            Case("one more is missing", false, lacksAnother: true);
        }

        [Test]
        private static void SwordsThatFellBetweenTheTwoCastsOfTheNextStorm()
        {
            void Case(string what, bool clean, double hosts, double guests, params double[] swords)
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                    foreach (double at in new[] { 50.5, screen == s.Host ? hosts : guests })
                    {
                        screen.Add(New(at, "wst", "1", "UseChaosSwordStorm", "UseChaosSwordStorm"));
                        screen.Add(New(at + 0.4, "wst", "1", "Idle", "-"));
                    }
                for (int i = 0; i < swords.Length; i++) s.Guest.Add(New(swords[i], "atk", (900 + i).ToString(), "w1", "UseChaosSwordStorm", N(19.94 + i * 0.36), "-27.23"));
                Check(what, clean, s, "ForgottenByTheNextStorm", "atk");
            }
            Case("as recorded", true, 51.561, 51.592, 51.577, 51.592);
            Case("both casts at once", false, 51.592, 51.592, 51.577, 51.592);
            Case("the guest cast it first", false, 51.592, 51.561, 51.530, 51.545);
            Case("both fell before the host's cast", false, 51.561, 51.592, 51.530, 51.545);
        }

        [Test]
        private static void APuffInTheFrameInWhichTheWordTookTheWind()
        {
            void Case(string what, bool clean, double puff = 50.050, double hostLives = 0.018, bool taken = true, double ends = 50.052)
            {
                var s = new Session(0);
                s.Host.Add(New(50, "prj", "966", "w1", "VacuumShot", "21.83", "-17.29"));
                if (taken) s.Host.Add(New(50.016, "snd", "9416", "ImpactNegate", "23.97", "-18.55", "1", "0", "0", "-1.00", "1.00"));
                s.Host.Add(New(50 + hostLives, "went", "p966", "21.83", "-17.53"));
                s.Guest.Add(New(50.028, "prj", "962", "w1", "VacuumShot", "21.83", "-17.29"));
                s.Guest.Add(New(50.037, "snd", "9410", "ImpactNegate", "23.67", "-18.02", "1", "0", "0", "-1.00", "1.00"));
                s.Guest.Add(New(puff, "cos", "9928", "WindSwirlMed", "21.83", "-17.77", "3.00", "-90"));
                s.Guest.Add(New(ends, "went", "p962", "21.83", "-17.77"));
                Check(what, clean, s, "PuffAsTheWordTookItsWind", "cos");
            }
            Case("as recorded", true);
            Case("the host's was not taken by a blade", false, taken: false);
            Case("the host's lived as long", false, hostLives: 0.03);
            Case("it flew on for long after the puff", false, ends: 50.4);
        }

        [Test]
        private static void ThePictureOfTwoDrawingsOnEndIsMeant()
        {
            void Case(string what, bool clean, string first = "Up", string second = "Up", string third = "Down", double gap = 0, int lasts = 17)
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest }) screen.RemoveAll(e => e.Kind == "pic" && e.Key == "w1" && Math.Abs(e.T - Session.T0 - 50000) < 3000);
                void Shows(List<Ev> screen, double from, int ms, string side) => screen.Add(New(from + ms / 1000.0, "pic", "w1", "Hurt" + side, "0.00", "0.40", ms.ToString(), ms.ToString(), "0.00", "250"));
                // The times of the recording from the picture down on, which both screens have: the host's 63.066 to 63.284 s.
                Shows(s.Host, 50, 50, "Down");
                Shows(s.Host, 50.050, 115, first);
                Shows(s.Host, 50.165 + gap, lasts, second);
                Shows(s.Host, 50.165 + gap + lasts / 1000.0, 36, third);
                Shows(s.Guest, 50.004, 50, "Down");
                Shows(s.Guest, 50.054, 100, "Up");
                Shows(s.Guest, 50.154, 33, "Up");
                Check(what, clean, s, "LookedThereInDrawingsOnEnd", "pic");
            }
            Case("as recorded", true);
            Case("the second looked down too", false, second: "Down");
        }
    }
}

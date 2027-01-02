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

        // moments-random-versus 2027-01-01_22-12-56, from 336.6 s: both of the pair were put out on the guest before the beat that was due there, and on the host right after it.
        [Test]
        private static void EachOfThePairWasPutOutBeforeItsLastBeat()
        {
            void Case(string what, bool clean, double second = 51.147, double first = 51.296, double secondX = 26.04, double hostsSecond = 51.123, double hostsFirst = 51.270, double burstX = 23.65,
                int notOnGuest = -1, bool twoBursts = false, bool swapped = false)
            {
                var s = new Session();
                var (with, without) = swapped ? (s.Guest, s.Host) : (s.Host, s.Guest);
                foreach (var list in new[] { with, without })
                {
                    bool all = list == with;
                    double late = all ? 0 : 0.04;
                    list.RemoveAll(e => e.Kind == "slow");
                    int number = 900;
                    void Strike(double t, double x, double y) => list.Add(New(t, "atk", number++.ToString(), "w0", "UseShockBoomerang", N(x), N(y)));
                    void Shot(double t, string key, string name, double x, double y) => list.Add(New(t, "prj", key, "w0", name, N(x), N(y)));
                    void Went(double t, string key, double x, double y) => list.Add(New(t, "went", key, N(x), N(y)));
                    Shot(49.8, "899", "ShockBoomerang", 23.38, -23.34);
                    Shot(50.35, "900", "ShockBoomerang", 33.17, -21.33);
                    (double At, double X, double Y, double BurstX, double BurstY)[] beats = { (50.51, 31.23, -21.73, 30.83, -19.82), (50.66, 29.10, -22.17, 29.74, -26.03), (50.81, 27.00, -22.60, 25.97, -17.77), (50.96, 26.00, -22.80, 0, 0) };
                    for (int i = 0; i < beats.Length; i++)
                    {
                        var (at, x, y, bx, by) = beats[i];
                        if (!all && i == notOnGuest) continue;
                        Strike(at + late, x, y);
                        Shot(at + late + 0.001, (910 + i).ToString(), "ShockLine", x, y);
                        Strike(at + late + 0.015, x, y);
                        if (bx != 0) Strike(at + late - 0.003, bx, by);
                    }
                    if (all)
                    {
                        Strike(51.121, 25.23, -22.99);
                        Shot(51.121, "920", "ShockLine", 25.23, -22.99);
                        Strike(51.135, 25.23, -22.99);
                        Strike(51.269, burstX, -20.27);
                        if (twoBursts) Strike(51.269, 26.04, -27.68);
                    }
                    Went(all ? hostsSecond : second, "p900", all ? 26.15 : secondX, -27.70);
                    Went(all ? hostsFirst : first, "p899", 23.65, -20.20);
                }
                Check(what + (swapped ? ", the other way round" : ""), clean, s, "LastBeatOnOneScreen", "atk");
            }
            foreach (bool swapped in new[] { false, true })
            {
                Case("as recorded", true, swapped: swapped);
                Case("the second flew on past its beat", false, second: 51.20, swapped: swapped);
                Case("the first flew on past its beat", false, first: 51.36, swapped: swapped);
                Case("the second ended elsewhere", false, secondX: 29, swapped: swapped);
                Case("it flew on after its line where it had one", false, hostsSecond: 51.20, swapped: swapped);
                Case("it flew on after its burst where it had one", false, hostsFirst: 51.34, swapped: swapped);
                Case("the burst was not where it ended", false, burstX: 27, swapped: swapped);
                Case("a burst more is missing", false, twoBursts: true, swapped: swapped);
                Case("a beat in the middle is missing too", false, notOnGuest: 1, swapped: swapped);
            }
        }

        // spells-versus-lightning-host at 120 pictures, 2027-01-01_15-45-05, from 153.15 s: the guest's pair was 88 ms late behind a long frame, and the next throw came before its fourth line,
        // on the host after it. Without the flight's own end (Comparer.BeatsIn) the host had one beat more and was let off, and the guest's line and strikes stood alone.
        [Test]
        private static void TheNextThrowComesBeforeThePairIsHome()
        {
            (double At, double X)[] beats = { (50.335, 30.76), (50.484, 28.59), (50.642, 26.45), (50.786, 24.64), (50.935, 23.49) };
            void Case(string what, string found, int[]? notOnHost = null, int[]? notOnGuest = null, bool nextReturns = false, double guestsThrow = 50.847)
            {
                var s = new Session();
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    bool host = list == s.Host;
                    double late = host ? 0 : 0.088, next = host ? 50.834 : guestsThrow;
                    list.RemoveAll(e => e.Kind == "slow");
                    int number = 900;
                    void Strike(double t, double x, double y) => list.Add(New(t, "atk", number++.ToString(), "w0", "UseShockBoomerang", N(x), N(y)));
                    void Shot(double t, string key, string name, double x) => list.Add(New(t, "prj", key, "w0", name, N(x), "-21.10"));
                    Strike(50.002, 22.75, -21.10);
                    Shot(50.002, "899", "ShockBoomerang", 22.75);
                    Shot(50.184 + late, "900", "ShockBoomerang", 32.75);
                    for (int i = 0; i < beats.Length; i++)
                    {
                        if ((host ? notOnHost : notOnGuest)?.Contains(i) == true) continue;
                        double t = beats[i].At + late;
                        Shot(t, (901 + i).ToString(), "ShockLine", beats[i].X);
                        Strike(t, beats[i].X, -21.10);
                        Strike(t + 0.016, beats[i].X, -21.10);
                        if (i % 2 == 0) Strike(t - 0.003, beats[i].X, -18);
                    }
                    Strike(next, 22.75, -21.10);
                    Shot(next, "910", "ShockBoomerang", 22.75);
                    foreach (string one in new[] { "p899", "p900" }) list.Add(New(51.058 + late, "went", one, "22.94", "-21.10"));
                    if (!nextReturns) continue;
                    Shot(next + 0.249, "911", "ShockBoomerang", 32.75);
                    for (int i = 0; i < 4; i++)
                    {
                        Shot(next + 0.37 + i * 0.12, (912 + i).ToString(), "ShockLine", 31.2 - 1.7 * i);
                        Strike(next + 0.37 + i * 0.12, 31.2 - 1.7 * i, -21.10);
                        Strike(next + 0.386 + i * 0.12, 31.2 - 1.7 * i, -21.10);
                    }
                    foreach (string one in new[] { "p910", "p911" }) list.Add(New(next + 1, "went", one, "22.94", "-21.10"));
                }
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                string says = string.Join(" ", c.Mismatches.Where(m => m.Kind is "prj" or "atk").Select(m => m.Text));
                T.Check(found == "" ? says == "" : says.Contains(found), $"{what}: should say '{found}': {says}");
            }
            Case("as recorded", "");
            Case("as recorded, and the next pair comes back too", "", nextReturns: true);
            Case("its last beat on the host only", "", notOnGuest: new[] { 4 });
            Case("its last beat on the guest only, and the next pair comes back too", "", notOnHost: new[] { 4 }, nextReturns: true);
            Case("the one after the guest's throw is missing there", "ShockLine", notOnGuest: new[] { 3 });
            Case("the one before the host's throw is missing there", "ShockLine", notOnHost: new[] { 3 });
            Case("one in the middle is missing, and the next pair comes back too", "ShockLine", notOnGuest: new[] { 1 }, nextReturns: true);
            Case("the guest threw more than a beat before it", "the other way round", guestsThrow: 50.70);
            Case("the last two are missing", "ShockLine", notOnGuest: new[] { 3, 4 });
            Case("the last two are missing on the host", "ShockLine", notOnHost: new[] { 3, 4 }, nextReturns: true);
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

// LetGoOnItsWay.cs, and the burst that the recorder left out (KindsLeft.cs): each rule with the case that it is for, and with near ones that must still be told.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class LetGoOnItsWayTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };
        private static string N(double v) => Session.N(v);
        private static Ev Sound(double t, string id, string name, double x, double y) => New(t, "snd", id, name, N(x), N(y), "1", "0", "0", "-1.00", "1.00");

        private static void Check(string what, bool clean, Session s, string rule)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == "snd" && m.Text.Contains("units apart")).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            if (clean) T.Check(c.Excused.Any(e => e.Rule == rule), $"{what}: {rule} counted, of {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
        }

        [Test]
        private static void AWeaponIsLetGoAsItCatchesUp()
        {
            void Case(string what, bool clean, double apart = 1.6, double strikesApart = 0, double after = 0.36, string who = "w0", string skill = "UseChaosWeapons", double away = 1)
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    const double x = 20, y = 4;
                    side.RemoveAll(e => e.Kind == "wiz" && e.Key == "0" && Math.Abs(e.T - Session.T0 - 50000) < 2000);
                    foreach (double t in new[] { 49.0, 49.9, 50.1, 51.0 }) side.Add(New(t, "wiz", "0", N(x), N(y), "500", "Run", "1", "RunRight"));
                    bool host = ReferenceEquals(side, s.Host);
                    side.Add(Sound(50, "900", "StandardSpinSingle", x + away - (host ? 0 : apart), y));
                    side.Add(New(50 + after, "atk", "901", host ? "w0" : who, skill, N(x + 3 + (host ? 0 : strikesApart)), N(y)));
                }
                Check(what, clean, s, "WeaponLetGoAsItCaughtUp");
            }
            Case("as in the run", true);
            Case("too far apart", false, apart: 3);
            Case("their strikes lie apart", false, strikesApart: 0.5);
            Case("no strike soon after", false, after: 1.5);
            Case("another arcana", false, skill: "UseWindSlash");
            Case("far from the wizard", false, away: 8);
        }

        [Test]
        private static void AWizardBurnsAsTheTestPutsItAside()
        {
            void Case(string what, bool clean, double put = 49.99, double beside = 0, double heardAt = 0, bool said = true)
            {
                var s = new Session(0);
                if (said) s.Host.Add(New(put, "apart", "wizard", "0", "1", "28.00", "2.00", "25.00", "2.00"));
                s.Host.Add(Sound(50, "900", "FlameLight", 25 + heardAt, 2));
                s.Guest.Add(Sound(50.004, "900", "FlameLight", 28, 2 + beside));
                Check(what, clean, s, "OfAWizardOnItsWayToWhereTheTestPutIt");
            }
            Case("as in the run", true);
            Case("the test did not put it", false, said: false);
            Case("long before", false, put: 49.9);
            Case("beside the way between the two places", false, beside: 1);
            Case("not at the wizard", false, heardAt: -0.5);
        }

        [Test]
        private static void ACrackleWhoseBurstWasLeftOut()
        {
            void Case(string what, bool clean, double beside = 1.3, double before = 0.03, double heard = 0)
            {
                var s = new Session(0);
                void Burst(List<Ev> side, double t, string id, double x) => side.Add(New(t, "cos", id, "ChaosLightningBurst", N(x), "2.00", "2.00", "90", "4-4-4-2", "Effect"));
                foreach (var side in new[] { s.Host, s.Guest }) Burst(side, 50 - before, "900", 40 + beside);
                Burst(s.Host, 50, "901", 38);
                s.Host.Add(Sound(50, "902", "ChaosLightningCrackle", 38, 2));
                s.Guest.Add(New(50, "hid", "-", "ChaosLightningBurst", "40.00", "2.00"));
                s.Guest.Add(Sound(50, "902", "ChaosLightningCrackle", 40 + heard, 2));
                Check(what, clean, s, "JudgedWithWhatItBelongsTo");
            }
            Case("as in the run", true);
            Case("the one beside it is far off", false, beside: 3);
            Case("or was long ago", false, before: 0.3);
            Case("the sound is not at the burst", false, heard: 1.5);
        }
    }
}

using System.Linq;

namespace SyncCompare.Tests
{
    // CutShort.cs
    internal static class CutShortTests
    {
        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + (long)ms, Kind = kind, Key = key, F = f };

        private static Comparer Compare(Session s)
        {
            foreach (var screen in new[] { s.Host, s.Guest })
            {
                var sorted = screen.OrderBy(e => e.T).ToList();
                screen.Clear();
                screen.AddRange(sorted);
            }
            var rules = Rules.Load();
            rules["pic"].StartMs = 50;
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), rules);
        }

        // playthrough-rush 2026-12-29_03-16-23, 137.9 s
        [Test]
        private static void ARingOfCirclesThatTheCopyDidNotLiveToSee()
        {
            const string Rain = "SuperLancerRainLance";
            foreach (var (what, hostDies, guestBegan, guestDies, guestIn, x, clean) in new[]
            {
                ("as recorded", 116, 79, 127, Rain, "10.20", true), ("the host's lived on", 400, 79, 411, Rain, "10.20", false), ("the copy's attack was old enough", 116, 5, 127, Rain, "10.20", false),
                ("the copy died in another attack", 116, 79, 127, "SuperLancerDash", "10.20", false), ("the copy lived on", 116, 79, 3000, Rain, "10.20", false),
                ("a long frame before the death", 180, 79, 191, Rain, "10.20", true), ("as long, and no long frame", 180, 79, 191, Rain, "10.20", false), ("the last ring", 116, 79, 127, Rain, "20.60", true), ("beyond the last ring", 116, 79, 127, Rain, "23.00", false), ("far from any enemy", 116, 79, 127, Rain, "30.00", false),
            })
            {
                var s = new Session(0);
                foreach (var (screen, began, dies, state) in new[] { (s.Host, 0, hostDies, Rain), (s.Guest, guestBegan, guestDies, guestIn) })
                {
                    screen.Add(New(-3000, "esp", "900", "SuperLancer", "10.00", "10.00"));
                    for (int at = -3000; at <= dies; at += 100) screen.Add(New(at, "ene", "900", "10.00", "10.00", "551", at < began ? "Ready" : state, "3", "-"));
                    screen.Add(New(began, "est", "900", state));
                    screen.Add(New(dies, "est", "900", "Dead"));
                }
                s.Host.Add(New(115, "warn", "9015", "-", "CastingCircle", x, "12.70"));
                if (what.StartsWith("a long frame")) s.Host.Add(New(180, "feel", "-", "hitchMs", "62.00"));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "warn") != clean, $"{what}: clean should be {clean}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
                T.Check(c.Excused.Any(e => e.Rule == "OlderThanTheCopysAttackEverWas") == clean, $"{what}: counted");
            }
        }

        // attack-meets-2 2026-12-29_02-57-07, 445.0 s
        [Test]
        private static void TheFireBossTurnsAsHisComboBegins()
        {
            const string Combo = "FireBossFireCombo";
            foreach (var (what, state, firstMs, firstTo, thenMs, thenTo, clean) in new[]
            {
                ("as recorded", Combo, 21, "Down", 13, "Right", true), ("he stays on the wrong side", Combo, 21, "Down", 160, "Down", false),
                ("the wrong side for longer", Combo, 90, "Down", 13, "Right", false), ("no second one", Combo, 60, "Down", 0, "", false),
                ("another attack", "FireBossFlareFade", 21, "Down", 13, "Right", false),
            })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    screen.Add(New(-3000, "esp", "900", "FireBoss", "10.00", "10.00"));
                    screen.Add(New(-3000, "est", "900", "Idle"));
                }
                s.Host.Add(New(0, "est", "900", state));
                s.Guest.Add(New(46, "est", "900", state));
                Pic(s.Host, 19, thenMs == 13 ? 16 : 160, "DashRight", "0.50");
                Pic(s.Guest, 63, firstMs, "Dash" + firstTo, "0.00");
                if (thenMs > 0) Pic(s.Guest, 63 + firstMs, thenMs, "Dash" + thenTo, "0.50");
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "pic") != clean, $"{what}: clean should be {clean}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
                T.Check(!clean || c.Excused.Any(e => e.Rule == "TurnedAsItsComboBegan"), $"{what}: counted");
            }

            static void Pic(System.Collections.Generic.List<Ev> screen, int from, int ms, string clip, string part) =>
                screen.Add(New(from + ms, "pic", "e900", clip, part, part, (ms > 34 ? ms : 0).ToString(), ms.ToString(), "0.00", "500"));
        }
    }
}

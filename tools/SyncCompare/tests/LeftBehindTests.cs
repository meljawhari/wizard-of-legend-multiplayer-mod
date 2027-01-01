// LeftBehind.cs: what playthrough-earth 2026-12-30_08-59-33 showed and is no fault of the mod.
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class LeftBehindTests
    {
        private static readonly Dictionary<string, Rule> Default = Rules.Load();

        private static Ev New(double sec, string kind, string key, params string[] f) => new Ev { T = Session.T0 + (long)(sec * 1000), Kind = kind, Key = key, F = f };

        private static bool Excused(Session s, string rule, string kind, string words)
        {
            s.Host.ByTime();
            s.Guest.ByTime();
            var found = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Default, null);
            bool told = found.Mismatches.Any(m => m.Kind == kind && m.Text.Contains(words));
            bool excused = found.Excused.Any(e => e.Rule == rule);
            T.Check(told != excused, $"{rule}: told {told}, excused {excused}");
            return excused;
        }

        // 315.2 s
        [Test]
        private static void AnAxeThatItsWizardLeftBehindCrumblesAnywhere()
        {
            foreach (var (what, arcana, guestsWizard, wizardX, clean) in new[]
            {
                ("as recorded", "UseWhirlingAxe", "w2", "136.75", true), ("another arcana", "UseEarthDrill", "w2", "136.75", false),
                ("another wizard's on the guest", "UseWhirlingAxe", "w0", "136.75", false), ("beside its wizard", "UseWhirlingAxe", "w2", "256.00", false),
            })
            {
                var s = new Session();
                foreach (var (side, who, x, y) in new[] { (s.Host, "w2", "258.26", "-232.26"), (s.Guest, guestsWizard, "210.26", "-228.26") })
                {
                    side.Add(New(44, "atk", "812", who, arcana, "303.96", "-252.97"));
                    side.Add(New(49.9, "wiz", who[1..], wizardX, "-219.75", "20", "Idle", "1", "IdleRight"));
                    side.Add(New(50, "snd", "900", "EarthPebble", x, y, "1", "0", "0"));
                    side.Add(New(50.24, "went", "a812", x, y));
                }
                T.Check(Excused(s, "OfAnAxeLeftBehind", "snd", "EarthPebble") == clean, what);
            }
        }

        // 132.8 s
        [Test]
        private static void APoisonThatTheHostsEnemyDidNotLiveToFeelBitesTheGuestsOnce()
        {
            foreach (var (what, second, diedThere, diedHere, clean) in new[]
            {
                ("as recorded", true, 50.002, 50.076, true), ("one blow alone", false, 50.002, 50.076, false),
                ("it lived on there", true, 50.3, 50.376, false), ("the news came before the sound", true, 50.002, 50.010, false), ("long before the news", true, 50.002, 50.2, false),
            })
            {
                var s = new Session();
                s.Host.Add(New(50, "hit", "e21", "5", "0", "w0"));
                s.Host.Add(New(50, "snd", "900", "ImpactPoison", "210.08", "-342.03", "1", "0", "0"));
                if (second) s.Host.Add(New(50, "hit", "e21", "15", "0", "w1"));
                s.Host.Add(New(diedThere, "est", "21", "Dead"));
                s.Guest.Add(New(50.002, "snd", "899", "ImpactPoison", "210.08", "-342.03", "1", "0", "0"));
                s.Guest.Add(New(50.017, "snd", "900", "PoisonEffect", "210.08", "-342.03", "1", "0", "0"));
                s.Guest.Add(New(diedHere, "est", "21", "Dead"));
                T.Check(Excused(s, "BittenBeforeTheNewsOfItsDeath", "snd", "PoisonEffect") == clean, what);
            }
        }
    }
}

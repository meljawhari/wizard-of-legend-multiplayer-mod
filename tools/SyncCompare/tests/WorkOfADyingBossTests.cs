using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // boss-sync 2027-01-02_14-05-44 (version 1363), second recording, 18.4 s. Times from the beginning of the host's attack.
    internal static class WorkOfADyingBossTests
    {
        private const string Attack = "IceBossBlizzard";

        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + (long)Math.Round(ms), Kind = kind, Key = key, F = f };

        private static void Boss(List<Ev> side, double began, double over, string next)
        {
            side.Add(New(-2000, "esp", "900", "IceBoss", "-9.75", "32.26"));
            side.Add(New(-1500, "est", "900", "Idle"));
            side.Add(New(began, "est", "900", Attack));
            side.Add(New(over, "est", "900", next));
            for (double t = -1900; t < 2000; t += 100) side.Add(New(t, "ene", "900", "-9.75", "32.26", "222", t < began ? "Idle" : t < over ? Attack : next));
        }

        private static void Blizzard(List<Ev> side, string key, double made, double gone, double x, double y, double toX, double toY)
        {
            side.Add(New(made, "atk", key, "-", Attack, Session.N(x), Session.N(y)));
            side.Add(New(gone, "went", "a" + key, Session.N(toX), Session.N(toY)));
        }

        [Test]
        private static void TheSoundOfABlizzardThatWentWithItsBossBeforeItWasDue()
        {
            foreach (var (what, made, died, next, gone, hostsGone, x, soundX, clean) in new[]
            {
                ("as recorded", 826, 1052, "Dead", 1115, 1067, -5.34, -4.03, true),
                ("it was made as long before her death as the host's before its sound", 788, 1052, "Dead", 1115, 1067, -5.34, -4.03, false),
                ("her copy lived long enough", 826, 1110, "Dead", 1150, 1067, -5.34, -4.03, false),
                ("her copy went on", 826, 1052, "Idle", 1115, 1067, -5.34, -4.03, false),
                ("the copy of the blizzard stayed", 826, 1052, "Dead", 1400, 1067, -5.34, -4.03, false),
                ("the host's blizzard stayed", 826, 1052, "Dead", 1115, 1400, -5.34, -4.03, false),
                ("the copy of the blizzard stood elsewhere", 826, 1052, "Dead", 1115, 1067, -4.34, -4.03, false),
                ("no copy of the blizzard", 0, 1052, "Dead", 1115, 1067, -5.34, -4.03, false),
                ("the sound came from beside its way", 826, 1052, "Dead", 1115, 1067, -5.34, -2.03, false),
            })
            {
                var s = new Session();
                Boss(s.Host, 0, 1027, "Dead");
                Boss(s.Guest, 114, died, next);
                Blizzard(s.Host, "24", 696, hostsGone, -5.34, 28.65, -3.53, 30.08);
                if (made > 0) Blizzard(s.Guest, "24", made, gone, x, 28.65, -4.19, 29.56);
                s.Host.Add(New(959, "snd", "902", "BlizzardLoop", Session.N(soundX), "29.69", "1", "0", "0", "-1.00", "0.91"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var rows = c.Mismatches.Where(m => m.Kind == "snd" && m.Text.Contains("BlizzardLoop")).ToList();
                T.Check((rows.Count == 0) == clean, $"{what}: {string.Join(" | ", rows.Select(m => m.Text))}");
                T.Check(c.Excused.Any(e => e.Rule == "OfAnAttackThatDeathCutSooner") == clean, $"{what}: counted");
            }
        }
    }
}

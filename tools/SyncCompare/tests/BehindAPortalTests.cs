using System;
using System.Linq;

namespace SyncCompare.Tests
{
    // An enemy's copy that goes on with its attack behind the loading screen of a portal (BehindAPortal.cs), and beside it those that stay faults.
    internal static class BehindAPortalTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // by-hand at 120 pictures a second 2027-01-02_12-30-13, client2: 50.000 here is 243.724 s there, where the host's archer left its attack.
        [Test]
        private static void AFrostArcherWhoseTargetLeftThroughAPortal()
        {
            foreach (var (what, left, hostDark, dark, ends, fourth, sounds, clean) in new[]
            {
                ("as recorded", 50.000, 50.013, 50.027, 50.431, 50.067, false, true),
                ("no loading screen", 50.000, 0, 0, 50.431, 50.067, true, false),
                ("only on the guest", 50.000, 0, 50.027, 50.431, 50.067, true, false),
                ("the fourth came before the guest's screen", 50.000, 50.013, 50.090, 50.431, 50.067, false, false),
                ("the host's had left it long before", 49.900, 50.013, 50.027, 50.431, 50.067, true, false),
                ("the copy had heard of its end", 50.000, 50.013, 50.027, 50.050, 50.067, true, false),
            })
            {
                var s = new Session(1) { TripMs = 20 };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool onHost = side == s.Host;
                    double late = onHost ? 0 : 0.069;
                    side.Add(New(47, "esp", "900", "FrostArcher", "267.04", "-313.97"));
                    side.Add(New(47.01, "est", "900", "Idle"));
                    side.Add(New(49.687 + late, "est", "900", "Attack"));
                    side.Add(New(onHost ? left : ends, "est", "900", "Idle"));
                    for (int i = 0; i < (onHost ? 3 : 5); i++)
                    {
                        string shot = (700 + i).ToString();
                        double made = i == 3 ? fourth : i == 4 ? 50.168 : 49.706 + 0.096 * i + late;
                        side.Add(New(made, "prj", shot, "e900", "IceArrow", "267.84", (-311.75 - 0.2 * i).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
                        side.Add(New(onHost ? 50.002 : 50.443, "went", "p" + shot, "266.95", (-311.47 - 0.25 * i).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
                    }
                    side.Add(New(47.5, "snd", "1", "Frozen", "268.08", "-312.01", "1", "0", "0"));
                    double dims = onHost ? hostDark : dark;
                    if (dims == 0) continue;
                    side.Add(New(dims, "veil", "-", "1"));
                    side.Add(New(onHost ? 50.430 : 50.467, "veil", "-", "0"));
                }
                s.Guest.Add(New(50.101, "snd", "2", "Frozen", "267.14", "-311.47", "1", "0", "0"));
                s.Guest.Add(New(50.194, "snd", "3", "Frozen", "267.15", "-311.72", "1", "0", "0"));
                foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var arrows = c.Mismatches.Where(m => m.Kind == "prj" && m.Text.Contains("IceArrow")).Select(m => m.Text).ToList();
                T.Check(arrows.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
                T.Check(c.Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("Frozen")) == sounds, $"{what}, the sound: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
                int times = c.Excused.Where(e => e.Rule == "ShotBehindTheLoadingScreen").Sum(e => e.Times);
                T.Check(clean ? times == 2 : times < 2, $"{what}: arrows counted {times}");
            }
        }

        // The same moment, and a sound of that name where none of the archer's arrows ended.
        [Test]
        private static void ASoundElsewhereIsStillTold()
        {
            foreach (var (what, x, clean) in new[] { ("at its arrow", "267.14", true), ("three units beside it", "270.14", false) })
            {
                var s = new Session(1) { TripMs = 20 };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool onHost = side == s.Host;
                    side.Add(New(47, "esp", "900", "FrostArcher", "267.04", "-313.97"));
                    side.Add(New(47.01, "est", "900", "Idle"));
                    side.Add(New(onHost ? 49.687 : 49.756, "est", "900", "Attack"));
                    side.Add(New(onHost ? 50.000 : 50.431, "est", "900", "Idle"));
                    side.Add(New(onHost ? 49.706 : 49.772, "prj", "700", "e900", "IceArrow", "267.84", "-311.75"));
                    side.Add(New(onHost ? 50.002 : 50.443, "went", "p700", "266.95", "-311.47"));
                    side.Add(New(47.5, "snd", "1", "Frozen", "268.08", "-312.01", "1", "0", "0"));
                    side.Add(New(onHost ? 50.013 : 50.027, "veil", "-", "1"));
                    side.Add(New(onHost ? 50.430 : 50.467, "veil", "-", "0"));
                }
                s.Guest.Add(New(50.101, "snd", "2", "Frozen", x, "-311.47", "1", "0", "0"));
                foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                T.Check(c.Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("Frozen")) != clean, $"{what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
                T.Check(c.Excused.Any(e => e.Rule == "SoundedBehindTheLoadingScreen") == clean, $"{what}: counted");
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // The splash of an own blow that the host never had, as the one struck was being knocked away (SplashOfAMiss.cs), and beside it those that stay faults.
    internal static class SplashOfAMissTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // moments-random-versus 2027-01-01_21-30-29, 274.0 s: the guest's water arc began 40 ms before the host's and struck slot 2 after 0.214 s. He was falling back from two blows of another wizard.
        [Test]
        private static void AnOwnShotMeetsOneWhoWasKnockedAwayOnTheHost()
        {
            foreach (var (what, clean) in new[]
            {
                ("as recorded", true), ("lightning", true), ("an enemy", true),
                ("a friend's blow", false), ("the host had the blow", false), ("he stood still on the host", false), ("he was never there on the host", false), ("the host never had the cast", false),
                ("no sound of a blow", false), ("beside its sound", false), ("another element's sound", false), ("another effect", false), ("no blow at all", false), ("the shot was over", false),
            })
            {
                var s = new Session(0);
                string spark = what == "lightning" ? "LightningHitEffect" : what == "another effect" ? "WaterExplosion" : "WaterHitEffect";
                string sound = what == "lightning" ? "ImpactLightning" : what == "another element's sound" ? "ImpactFire" : "ImpactWater";
                string kind = what == "an enemy" ? "ene" : "wiz", id = what == "an enemy" ? "900" : "2", struck = (kind == "ene" ? "e" : "w") + id;
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    double first = host ? 0 : 0.038; // the guest shows a friend where he was that long ago
                    for (int i = -10; i <= 20; i++)
                    {
                        double t = i * 0.05, down = what == "he stood still on the host" && host ? 0 : 6.5 * Math.Clamp(t, 0, 0.3); // knocked away from 50.0 s on
                        double aside = what == "he was never there on the host" && host ? 0.8 : 0;
                        side.Add(New(50 + first + t, kind, id, Session.N(26.1 + aside), Session.N(-24.7 - down), "400", kind == "ene" ? "Idle" : "Hurt", "0", "HurtUp"));
                    }
                    // Both have one of each name long before, so that the names are known.
                    side.Add(New(40, "cos", "9001", spark, "0.00", "0.00", "3.00", "90", "4-4-4-3", "Effect"));
                    side.Add(New(40, "snd", "9002", sound, "0.00", "0.00", "1", "0", "0", "-1.00", "1.00"));
                    if (host && what == "the host never had the cast") continue;
                    double cast = host ? 49.873 : 49.833;
                    side.Add(New(cast, "atk", "9010", "w1", "WaterArcBasic", "21.89", "-22.37"));
                    side.Add(New(cast + (!host && what == "the shot was over" ? 0.15 : 0.365), "went", "a9010", "26.04", "-23.59"));
                }
                string by = what == "a friend's blow" ? "w0" : "w1";
                if (what != "no blow at all") s.Guest.Add(New(50.047, "hit", struck, "8", "0", by));
                if (what == "the host had the blow") s.Host.Add(New(50.087, "hit", struck, "8", "0", by));
                if (what != "no sound of a blow") s.Guest.Add(New(50.047, "snd", "9003", sound, what == "beside its sound" ? "27.14" : "26.14", "-23.94", "1", "0", "0", "-1.00", "0.94"));
                s.Guest.Add(New(50.047, "cos", "9004", spark, "26.14", "-23.94", "3.00", "90", "4-4-4-3", "Effect"));

                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "cos").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                T.Check(c.Excused.Any(e => e.Rule == "SplashOfABlowThatTheHostsMissed") == clean, $"{what}: counted");
            }
        }
    }
}

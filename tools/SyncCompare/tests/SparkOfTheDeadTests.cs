using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // The spark of a blow at one that had just died on the host (OnOneThatWasGoneThere, LongRuns.cs), and beside it those that stay faults.
    internal static class SparkOfTheDeadTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // clear-view-4p 2027-01-02_03-03-03, 66.8 s: a blow of another wizard killed enemy 900 on the host, and wizard 3's nova, due 14 ms later there, struck the others and not it.
        // Here it came 24 ms before that death. Its splash was paired with the one of the same nova's next blow at another enemy, who was being knocked away.
        [Test]
        private static void ANovaStrikesOneThatHadJustDiedOnTheHost()
        {
            foreach (var (what, clean) in new[]
            {
                ("as recorded", true),
                ("it did not die", false), ("it died long after", false), ("the host had the blow of that wizard too", false), ("no hit here", false), ("an enemy's blow", false),
                ("away from the body", false), ("no sound of a blow", false),
            })
            {
                var s = PlacesTests.Newer();
                bool host;
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    host = side == s.Host;
                    // Both have one of each name long before, so that the names are known.
                    side.Add(New(40, "cos", "9001", "LightningHitEffect", "0.00", "0.00", "2.00", "90", "4-4-4-4", "Effect"));
                    side.Add(New(40, "snd", "9002", "ImpactLightning", "0.00", "0.00", "1", "0", "0", "-1.00", "1.00"));
                    foreach (double t in new[] { 49.900, 49.950, 50.000, 50.050 }) side.Add(New(t, "ene", "900", "1.30", "39.70", "6", "Hurt", "3", "Hurt"));
                    // The other one flies from the first blow on; a guest shows it a moment later.
                    double late = host ? 0 : 0.064;
                    foreach (var (t, x, y) in new[] { (49.900, 1.27, 38.01), (50.033, 1.71, 38.15), (50.089, 3.75, 38.80), (50.119, 4.47, 39.03), (50.190, 5.62, 39.40) })
                        side.Add(New(t + late, "ene", "901", Session.N(x), Session.N(y), "47", "Hurt", "3", "Hurt"));
                }
                // The next blow of the nova at the other one: one on each screen.
                s.Host.Add(New(50.119, "hit", "e901", "8", "0", "w3"));
                s.Host.Add(New(50.119, "cos", "9003", "LightningHitEffect", "4.47", "40.03", "2.00", "90", "4-4-4-4", "Effect"));
                s.Host.Add(New(50.119, "snd", "9004", "ImpactLightning", "4.47", "40.03", "1", "0", "0", "-1.00", "1.03"));
                s.Guest.Add(New(50.098, "hit", "e901", "8", "0", "w3"));
                s.Guest.Add(New(50.098, "cos", "9003", "LightningHitEffect", "1.92", "39.22", "2.00", "90", "4-4-4-4", "Effect"));
                s.Guest.Add(New(50.098, "snd", "9004", "ImpactLightning", "1.92", "39.22", "1", "0", "0", "-1.00", "0.95"));
                // The nova's first blow at another one, which the next one's copy here stands beside.
                s.Host.Add(New(50.033, "hit", "e902", "15", "1", "w3"));
                s.Host.Add(New(50.033, "cos", "9007", "LightningHitEffect", "0.93", "38.60", "2.00", "90", "4-4-4-4", "Effect"));
                s.Guest.Add(New(49.995, "hit", "e902", "15", "1", "w3"));
                s.Guest.Add(New(49.995, "cos", "9007", "LightningHitEffect", "1.21", "38.48", "2.00", "90", "4-4-4-4", "Effect"));
                // The one that dies.
                if (what != "it did not die")
                {
                    double died = what == "it died long after" ? 50.300 : 50.019;
                    s.Host.Add(New(died, "edie", "900"));
                    s.Guest.Add(New(died + 0.031, "edie", "900"));
                }
                if (what == "the host had the blow of that wizard too") s.Host.Add(New(50.010, "hit", "e900", "10", "0", "w3"));
                if (what != "no hit here") s.Guest.Add(New(49.995, "hit", "e900", "10", "0", what == "an enemy's blow" ? "e77" : "w3"));
                string x0 = what == "away from the body" ? "-1.90" : "1.31";
                s.Guest.Add(New(49.995, "cos", "9005", "LightningHitEffect", x0, "40.73", "2.00", "90", "4-4-4-4", "Effect"));
                if (what != "no sound of a blow") s.Guest.Add(New(49.995, "snd", "9006", "ImpactLightning", x0, "40.73", "1", "0", "0", "-1.00", "1.01"));

                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "cos").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                if (clean) T.Check(c.Excused.Any(e => e.Rule == "OnOneThatWasGoneThere"), $"{what}: counted");
            }
        }
    }
}

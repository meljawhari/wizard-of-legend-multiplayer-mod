using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // What moments-random 2026-12-29_11-49-32 showed and is no fault of the mod: each case as recorded, and what must still be told.
    internal static class RandomMomentsTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static void Check(string what, bool clean, Session s, string rule, string kind)
        {
            foreach (var list in new[] { s.Host, s.Guest })
            {
                var sorted = list.OrderBy(e => e.T).ToList();
                list.Clear();
                list.AddRange(sorted);
            }
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == kind).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: {rule} counted");
        }

        // 121.6 s
        [Test]
        private static void AnEmoteOfAGhostOnItsWay()
        {
            foreach (var (what, name, x, fell, clean) in new[]
            {
                ("as in the run", "AwwYis", "-3.69", true, true), ("further than a ghost runs ahead", "AwwYis", "-1.00", true, false),
                ("nobody has fallen", "AwwYis", "-3.69", false, false), ("another effect", "WaterHitEffect", "-3.69", true, false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    if (fell) side.Add(New(49, "cos", "901", "Ghost.-", "2.17", "36.75", "1.00", "90", "4-4-4-3", "OverlayDoodad"));
                    bool host = side == s.Host;
                    side.Add(New(host ? 51.020 : 51.000, "cos", "902", name, host ? "-5.06" : x, host ? "29.58" : "31.01", "4.00", "90", "4-4-4-4", "OverlayDoodad"));
                }
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                Check(what, clean, s, "OverAGhostOnItsWay", "cos");
            }
        }

        // 99.2 s
        [Test]
        private static void AnAimOfAHelperThatWasGoneAtOnce()
        {
            foreach (var (what, shownMs, later, clean) in new[]
            {
                ("as in the run", "13", false, true), ("the host's drew its bow for longer", "400", false, false), ("the guest's lives on", "13", true, false),
            })
            {
                var s = new Session(0);
                s.Host.Add(New(50.013, "pic", "h900", "ChargeUp", "0.00", "0.02", shownMs, shownMs, "0.00", "500"));
                s.Guest.Add(New(50.060, "pic", "h900", "ChargeUp", "0.00", "0.06", "33", "33", "0.00", "500"));
                s.Guest.Add(New(50.045, "warn", "901", "e900", "AimLine", "1.00", "2.00"));
                if (later) s.Guest.Add(New(51.5, "pic", "h900", "Idle", "0.00", "1.00", "900", "900", "0.00", "1000"));
                Check(what, clean, s, "AimOfAHelperThatWasGoneAtOnce", "warn");
            }
        }

        // 53.2 s: the times are those of the recordings.
        [Test]
        private static void ABallOfWaterStruckOnceMoreAsItBurst()
        {
            double[] host = { 0.722, 0.803, 0.853, 0.919, 0.986, 1.052, 1.102 }, guest = { 0.745, 0.823, 0.873, 0.937, 0.987, 1.070, 1.119, 1.186 };
            foreach (var (what, burst, beats, clean) in new[]
            {
                ("as in the run", 1.152, guest, true), ("the host's was due before it burst", 1.180, guest, false),
                ("one that came before the burst", 1.152, guest.Take(6).Concat(new[] { 1.119, 1.150 }).ToArray(), false),
            })
            {
                var s = new Session(0);
                int n = 900;
                void Strike(List<Ev> side, double at, string x) => side.Add(New(50 + at, "atk", (n++).ToString(), "w0", "UseWaterBall", x, "28.00"));
                foreach (double at in host) Strike(s.Host, at, "4.50");
                foreach (double at in beats) Strike(s.Guest, at, "4.50");
                foreach (string x in new[] { "4.54", "5.07", "5.39", "3.80" })
                {
                    Strike(s.Host, burst, x);
                    Strike(s.Guest, 1.187, x);
                }
                Check(what, clean, s, "StruckOnceMoreAsItBurst", "atk");
            }
        }

        // 176.9 s
        [Test]
        private static void AnEnemyWasHitOnItsWayToWhereTheTestPutIt()
        {
            foreach (var (what, put, hostHit, clean) in new[] { ("as in the run", 49.95, false, true), ("a wizard, in versus", 49.95, false, true), ("the own wizard", 49.95, false, false), ("another wizard was put", 49.95, false, false), ("long before", 49.0, false, false), ("nobody put it", 0.0, false, false), ("the host's was hit too", 49.95, true, false), ("it was hit two pictures before", 49.95, false, false) })
            {
                var s = new Session(0);
                bool wizard = what.Contains("wizard");
                string struck = what == "the own wizard" ? "w1" : wizard ? "w0" : "e900";
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(48, "esp", "900", "Knight", "1.00", "2.00"));
                if (put > 0) s.Host.Add(wizard ? New(put, "apart", "wizard", what == "the own wizard" ? "1" : what.StartsWith("another") ? "2" : "0", "1", "3.46", "40.00", "0.93", "40.00")
                    : New(put, "apart", "put", "900", "3.46", "40.00"));
                s.Guest.Add(New(what.EndsWith("before") && !what.StartsWith("long") ? 49.98 : 50, "hit", struck, "9", "0", "w1"));
                if (hostHit) s.Host.Add(New(50, "hit", struck, "9", "0", "w1"));
                s.Guest.Add(New(50, "cos", "901", "HitSparkEmitter", "0.93", "41.08", "4.00", "90", "4-4-4-4", "Effect"));
                Check(what, clean, s, "HitOnItsWayToWhereItWasPut", "cos");
            }
        }

        // 249.2 s
        [Test]
        private static void ASwingWasHeldBeforeItWasPutOn()
        {
            foreach (var (what, skill, ms, clean) in new[]
            {
                ("as in the run", "UseLightningFistBasic", "480", true), ("it began there and was never held", "UseLightningFistBasic", "413", false), ("another arcana", "UseWaterArcBasic", "480", false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == "0" || e.Kind == "pic" && e.Key == "w0");
                    for (int i = 0; i < 8; i++) side.Add(New(44 + i * 0.6, "pic", "w0", "BackhandRight", "0.00", "1.00", "500", "500", "1.00", "500")); // tells how long it is
                    side.Add(New(50, "wst", "0", skill, skill));
                    side.Add(New(50.02, "pic", "w0", "BackhandRight", "0.20", "0.20", "0", "17", "1.00", "500"));
                }
                s.Host.Add(New(50.534, "pic", "w0", "BackhandRight", "0.00", "1.03", "497", "514", "1.00", "500"));
                s.Guest.Add(New(50.534, "pic", "w0", "BackhandRight", "0.20", "1.03", ms, ms, "1.00", "500"));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                T.Check(c.Excused.Any(e => e.Rule == "HeldBeforeItWasPutOn") == clean, $"{what}: counted");
                T.Check(c.Mismatches.Any(m => m.Kind == "pic") != clean, $"{what}: {c.Mismatches.FirstOrDefault(m => m.Kind == "pic")?.Text}");
            }
        }

        // swing-turn-versus 2026-12-30_07-57-40, 122.1 s: the times are those of the recordings, 72.1 s earlier.
        [Test]
        private static void ACoilWasPutOnInTheLongFrameItWasHeldIn()
        {
            foreach (var (what, skill, frameAt, frameMs, hostMs, hostTo, clean) in new[]
            {
                ("as in the run", "UseMortalCoil", 0.185, 108.52, 241, "0.53", true),
                ("the long frame came after it was put on", "UseMortalCoil", 0.320, 108.52, 241, "0.53", false), ("and before the picture", "UseMortalCoil", 0.074, 108.52, 241, "0.53", false),
                ("no long frame", "UseMortalCoil", 0.0, 0.0, 241, "0.53", false), ("a shorter one than the hold", "UseMortalCoil", 0.185, 60, 241, "0.53", false),
                ("never held on the host", "UseMortalCoil", 0.185, 108.52, 115, "0.53", false), ("it ended elsewhere", "UseMortalCoil", 0.185, 108.52, 241, "0.75", false),
                ("another arcana", "UseWaterArcBasic", 0.185, 108.52, 241, "0.53", false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == "0" || e.Kind == "pic" && e.Key == "w0");
                    for (int i = 0; i < 8; i++) side.Add(New(44 + i * 0.6, "pic", "w0", "ForehandDown", "0.00", "1.00", "500", "500", "0.00", "500")); // tells how long it is
                }
                s.Host.Add(New(50.060, "wst", "0", skill, skill));
                s.Guest.Add(New(50.022, "wst", "0", skill, skill));
                if (frameMs > 0) s.Host.Add(New(50 + frameAt, "feel", "-", "hitchMs", FormattableString.Invariant($"{frameMs}")));
                s.Host.Add(New(50.078 + (hostMs + 17) / 1000.0, "pic", "w0", "ForehandDown", "0.30", hostTo, hostMs.ToString(), (hostMs + 17).ToString(), "0.00", "500"));
                s.Guest.Add(New(50.288, "pic", "w0", "ForehandDown", "0.10", "0.53", "232", "249", "0.00", "500"));
                Check(what, clean, s, "PutOnInTheLongFrameItWasHeldIn", "pic");
            }
        }

        // spells-chaos 2027-01-01_11-02-53, 57.3 s: the times are those of the recordings, 7.3 s earlier.
        [Test]
        private static void ACoilWasHeldForLessAfterTheLongFrameOfItsCast()
        {
            foreach (var (what, skill, frameAt, frameMs, later, heldOnHost, guestTo, clean) in new[]
            {
                ("as in the run", "UseMortalCoil", 0.061, 58.63, 0.0, 232, "0.53", true),
                ("no long frame", "UseMortalCoil", 0.0, 0.0, 0.0, 232, "0.53", false), ("it came after the picture", "UseMortalCoil", 0.140, 58.63, 0.0, 232, "0.53", false),
                ("before the cast", "UseMortalCoil", 0.001, 58.63, 0.0, 232, "0.53", false), ("it is not as long as what is missing", "UseMortalCoil", 0.061, 40, 0.0, 232, "0.53", false),
                ("more is missing than it took", "UseMortalCoil", 0.061, 58.63, 0.0, 262, "0.53", false), ("the coil struck 80 ms later after the cast", "UseMortalCoil", 0.061, 58.63, -0.08, 232, "0.53", false),
                ("it ended elsewhere", "UseMortalCoil", 0.061, 58.63, 0.0, 232, "0.75", false), ("another arcana", "UseWaterArcBasic", 0.061, 58.63, 0.0, 232, "0.53", false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == "0" || e.Kind == "pic" && e.Key == "w0");
                    for (int i = 0; i < 8; i++) side.Add(New(44 + i * 0.6, "pic", "w0", "ForehandRight", "0.00", "1.00", "500", "500", "0.00", "500")); // tells how long it is
                }
                s.Host.Add(New(50.057 + later, "wst", "0", skill, skill));
                s.Guest.Add(New(50.000, "wst", "0", skill, skill));
                if (frameMs > 0) s.Guest.Add(New(50 + frameAt, "feel", "-", "hitchMs", FormattableString.Invariant($"{frameMs}")));
                s.Host.Add(New(50.324, "pic", "w0", "ForehandRight", "0.10", "0.53", heldOnHost.ToString(), (heldOnHost + 17).ToString(), "0.00", "500"));
                s.Guest.Add(New(50.258, "pic", "w0", "ForehandRight", "0.30", guestTo, "182", "197", "0.00", "500"));
                Check(what, clean, s, "HeldForLessAfterALongFrame", "pic");
            }
        }

        // soak-coop-3p 2026-12-29_22-02-08
        [Test]
        private static void AHeldSwingHasItsPartner()
        {
            const string Scythe = "UseChaosScytheBasic", Streak = "UseAirStreakBasic", Forehand = "ForehandUp", Nova = "UseShockNova";
            // firstHost, firstGuest: how long the single drawing stood; late: how much later the guest was.
            foreach (var (what, skill, first, then, at, held, firstHost, firstGuest, late, guestFrom, clean) in new[]
            {
                ("712.8 s", Scythe, Forehand, Forehand, "0.20", "480", 21, 35, 0.06, "0.20", true),
                ("701.4 s: a frame here and a frame there, 66 ms later", Scythe, Forehand, Forehand, "0.20", "480", 16, 15, 0.066, "0.00", true),
                ("640.3 s: 66 ms later, and that one drawing took 33 ms", Scythe, Forehand, Forehand, "0.20", "480", 16, 33, 0.066, "0.00", true),
                ("1415.7 s: held in another picture", Streak, Forehand, "PBAoEUp", "0.15", "480", 18, 16, 0.03, "0.15", true),
                ("not where this swing is put to", Streak, Forehand, "PBAoEUp", "0.30", "480", 18, 16, 0.03, "0.30", false),
                ("never held", Scythe, Forehand, Forehand, "0.20", "410", 21, 35, 0.06, "0.20", false),
                ("1354.3 s: a cast begun in a long frame", Nova, "GroundSlamUp", "GroundSlamUp", "0.00", "480", 72, 18, -0.067, "0.30", true),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == "0" || e.Kind == "pic" && e.Key == "w0");
                    for (int i = 0; i < 8; i++) side.Add(New(44 + i * 0.6, "pic", "w0", then, "0.00", "1.00", "500", "500", "1.00", "500")); // tells how long it is
                }
                s.Host.Add(New(50 + firstHost / 1000.0 - 0.02, "feel", "-", "frameMs", firstHost.ToString()));
                s.Guest.Add(New(50 + late + firstGuest / 1000.0, "feel", "-", "frameMs", firstGuest.ToString()));
                // One picture more on the host elsewhere, and a glimpse of its may go if the guest has none like it.
                s.Host.Add(New(58, "pic", "w0", then, "0.00", "1.00", "500", "500", "1.00", "500"));
                if (firstHost > 50) s.Host.Add(New(50 + firstHost / 1000.0, "feel", "-", "hitchMs", firstHost.ToString()));
                Swing(s.Host, 50, firstHost, skill == Nova ? "0.30" : "0.00", skill == Nova ? "410" : "497");
                Swing(s.Guest, 50 + late, firstGuest, guestFrom, guestFrom == "0.00" ? "497" : skill == Nova ? "410" : held);
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                T.Check(c.Mismatches.Any(m => m.Kind == "pic") != clean, $"{what}: {c.Mismatches.FirstOrDefault(m => m.Kind == "pic")?.Text}");

                void Swing(List<Ev> side, double t, int firstMs, string from, string ms)
                {
                    side.Add(New(t - 0.005, "wst", "0", skill, skill));
                    side.Add(New(t + firstMs / 1000.0, "pic", "w0", first, at, firstMs > 50 ? "0.09" : at, firstMs > 50 ? "47" : "0", firstMs.ToString(), "1.00", "500"));
                    side.Add(New(t + firstMs / 1000.0 + int.Parse(ms) / 1000.0, "pic", "w0", then, from, "1.03", ms, ms, "1.00", "500"));
                }
            }
        }
    }
}

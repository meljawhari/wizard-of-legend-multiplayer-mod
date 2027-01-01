// The two rows of moments-random-versus 2026-12-30_19-09-33 (O567), and near ones that must still be told.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class TwoLeftTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static void Check(string what, bool clean, Session s, string rule, string kind)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == kind).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: by that rule, of {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
        }

        // 270.8 s: the guest's own cast began at 270.264 and ended at .797, the host's began at .299; the time slowed at .781 on both, and a freeze came at 271.061.
        [Test]
        private static void ACastThatWasOverAsTheTimeSlowed()
        {
            foreach (var (what, hostBegan, ended, guestSlow, blow, state, slow, clean) in new[]
            {
                ("as in the run", 0.035, 0.533, 0.517, 0.797, "Frozen", true, true), ("a blow that stuns", 0.035, 0.533, 0.517, 0.797, "Hurt", true, true),
                ("nothing slowed the time", 0.035, 0.533, 0.517, 0.797, "Frozen", false, false), ("it was over long before the time slowed", 0.035, 0.383, 0.517, 0.797, "Frozen", true, false),
                ("it was over well within the slow motion", 0.035, 0.633, 0.517, 0.797, "Frozen", true, false), ("the guest's time slowed 0.1 s later", 0.035, 0.633, 0.617, 0.797, "Frozen", true, false),
                ("the blow came after the slow motion", 0.035, 0.533, 0.517, 1.5, "Frozen", true, false), ("no blow ended it", 0.035, 0.533, 0.517, 1.3, "Run", true, false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > Session.T0 + 88000);
                    side.Add(New(89, "wst", "1", "Idle", "-"));
                    side.Add(New(90 + (host ? hostBegan : 0), "wst", "1", "UseChaosCluster", "UseChaosCluster"));
                    if (!host) side.Add(New(90 + ended, "wst", "1", "Idle", "-"));
                    if (slow)
                    {
                        side.Add(New(90 + (host ? 0.517 : guestSlow), "slow", "-", "1"));
                        side.Add(New(91.394, "slow", "-", "0"));
                    }
                    side.Add(New(90 + blow, "wst", "1", state, "-"));
                    if (state != "Run") side.Add(New(90 + blow - 0.016, "hit", "w1", "1", "0", "w0"));
                    side.Add(New(92.5, "wst", "1", "Idle", "-"));
                }
                Check(what, clean, s, "OverAsTheTimeSlowed", "wst");
            }
        }

        // moments-random-versus 2026-12-31_16-03-18, 261.0 s: a friend's cast began at 260.478 on the host and .474 on the guest, whose own signature slowed the time there at .955, on the host at .993; the host's was over
        // at 261.011, and a freeze ended the other at .268.
        [Test]
        private static void ACastThatWasOverOnTheHostAsTheTimeSlowed()
        {
            foreach (var (what, ended, hostSlow, guestSlow, blow, state, slow, clean) in new[]
            {
                ("as in the run", 0.537, 0.519, 0.481, 0.794, "Frozen", true, true), ("a blow that stuns", 0.537, 0.519, 0.481, 0.794, "Hurt", true, true),
                ("nothing slowed the time", 0.537, 0.519, 0.481, 0.794, "Frozen", false, false), ("it was over long before the time slowed", 0.387, 0.519, 0.481, 0.794, "Frozen", true, false),
                ("it was over well within the slow motion", 0.637, 0.519, 0.481, 0.794, "Frozen", true, false), ("the guest's time slowed far sooner", 0.537, 0.519, 0.219, 0.794, "Frozen", true, false),
                ("the blow came after the slow motion", 0.537, 0.519, 0.481, 1.5, "Frozen", true, false), ("no blow ended it", 0.537, 0.519, 0.481, 1.3, "Run", true, false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == "0" && e.T > Session.T0 + 88000);
                    side.Add(New(89, "wst", "0", "Idle", "-"));
                    side.Add(New(90 + (host ? 0.004 : 0), "wst", "0", "UseChaosCluster", "UseChaosCluster"));
                    if (host) side.Add(New(90 + ended, "wst", "0", "Idle", "-"));
                    if (slow)
                    {
                        side.Add(New(90 + (host ? hostSlow : guestSlow), "slow", "-", "1"));
                        side.Add(New(91.394, "slow", "-", "0"));
                    }
                    side.Add(New(90 + blow, "wst", "0", state, "-"));
                    if (state != "Run") side.Add(New(90 + blow - 0.016, "hit", "w0", "1", "0", "w1"));
                    side.Add(New(92.5, "wst", "0", "Idle", "-"));
                }
                Check(what, clean, s, "OverAsTheTimeSlowed", "wst");
            }
        }

        // moments-random-versus 2026-12-31_19-27-26, 36.7 s: a friend's X-Strike began at 54.163 on the host and .186 on the guest, the time slowed at .563 and .535; the host's was over at .892, after 400 ms of the game's
        // time, and a blow ended the guest's at 55.147, after 380 ms.
        [Test]
        private static void ACastThatWasOverOnTheHostWithinTheSlowMotion()
        {
            foreach (var (what, ended, had, clip, guestSlow, blow, state, slow, clean) in new[]
            {
                ("as in the run", 0.729, 380, "PBAoEDown", 0.372, 0.984, "Hurt", true, true), ("a freeze", 0.729, 380, "PBAoEDown", 0.372, 0.984, "Frozen", true, true),
                ("the guest's had come as far, and did not end", 0.729, 400, "PBAoEDown", 0.372, 0.984, "Hurt", true, false),
                ("far more of it was left than the time slowed sooner", 0.729, 250, "PBAoEDown", 0.372, 0.984, "Hurt", true, false),
                ("the guest's showed something else", 0.729, 380, "SlamDown", 0.372, 0.984, "Hurt", true, false), ("nothing slowed the time", 0.729, 380, "PBAoEDown", 0.372, 0.984, "Hurt", false, false),
                ("the guest's time slowed far sooner", 0.729, 380, "PBAoEDown", 0.2, 0.984, "Hurt", true, false), ("the blow came after the slow motion", 0.729, 380, "PBAoEDown", 0.372, 2.2, "Hurt", true, false),
                ("no blow ended it", 0.729, 380, "PBAoEDown", 0.372, 1.5, "Run", true, false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    double began = 90 + (host ? 0 : 0.023), over = 90 + (host ? ended : blow);
                    side.RemoveAll(e => (e.Kind == "wst" && e.Key == "0" || e.Kind == "pic" && e.Key == "w0") && e.T > Session.T0 + 88000);
                    side.Add(New(89, "wst", "0", "Idle", "-"));
                    side.Add(New(began, "wst", "0", "UseLightningXStrike", "UseLightningXStrike"));
                    if (host) side.Add(New(90 + ended, "wst", "0", "Idle", "-"));
                    side.Add(New(over + 0.001, "pic", "w0", host ? "PBAoEDown" : clip, "0.20", "1.00", (host ? 400 : had).ToString(), ((int)((over - began) * 1000)).ToString(), "0.00", "500"));
                    if (slow)
                    {
                        side.Add(New(90 + (host ? 0.400 : guestSlow), "slow", "-", "1"));
                        side.Add(New(91.830, "slow", "-", "0"));
                    }
                    side.Add(New(90 + blow, "wst", "0", state, "-"));
                    if (state != "Run") side.Add(New(90 + blow, "hit", "w0", "1", "0", "w1"));
                    side.Add(New(92.5, "wst", "0", "Idle", "-"));
                }
                Check(what, clean, s, "OverWithinTheSlowMotion", "wst");
            }
        }

        // 171.9 s
        [Test]
        private static void TheCrackOfABolasThatMetSomebodyHereOnly()
        {
            foreach (var (what, name, owner, x, hits, onHost, clean) in new[]
            {
                ("as in the run", "PoisonBolasProjectile", "w1", 4.0, true, false, true), ("a friend's bolas", "PoisonBolasProjectile", "w0", 4.0, true, false, false),
                ("another shot", "FireBall", "w1", 4.0, true, false, false), ("nobody was struck", "PoisonBolasProjectile", "w1", 4.0, false, false, false),
                ("far from whom it struck", "PoisonBolasProjectile", "w1", 9.0, true, false, false), ("the host had that blow", "PoisonBolasProjectile", "w1", 4.0, true, true, false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(85, "esp", "900", "Blob", "3.00", "2.00"));
                    for (double t = 85.1; t < 94; t += 0.1) side.Add(New(t, "ene", "900", "3.00", "2.00", "31", "Stand"));
                    side.Add(New(89.6, "prj", "898", owner, name, "3.00", "-3.00", "4-4-4-4", "Effect"));
                }
                if (hits) s.Guest.Add(New(90.001, "hit", "e900", "30", "0", owner));
                if (onHost) s.Host.Add(New(90.02, "hit", "e900", "30", "0", owner));
                s.Guest.Add(New(90, "snd", "899", "VineWhip", Session.N(x), "1.60", "1", "0", "0", "-1.00", "1.00"));
                Check(what, clean, s, "OfABlowOfTheGuestsOnly", "snd");
            }
        }
    }
}

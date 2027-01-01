// The rows of moments-random 2026-12-30_20-19-53 (O594) in which one screen was a little ahead as the time slowed down, and near ones that must still be told.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class SlowMotionLeadsTests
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

        private static void Slow(List<Ev> side, double from, double to)
        {
            side.Add(New(from, "slow", "-", "1"));
            side.Add(New(to, "slow", "-", "0"));
        }

        private static Session Empty(int trip = 0)
        {
            var s = new Session(0) { TripMs = trip };
            foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "slow" || e.Kind == "wst" && e.Key == "1" && e.T > Session.T0 + 88000);
            return s;
        }

        // 119.7 s: the shower of the guest's own wizard was 50 ms ahead; one meteor before the slow motion, and two of the three that fell right after it began. The second was the nearest
        // that the first one's partner could be by the slow motions alone, 7.2 units off.
        [Test]
        private static void AMeteorThatTheHostWasBehindWithComesInItsSlowMotion()
        {
            foreach (var (what, ahead, y, hostSlow, clean) in new[]
            {
                ("as in the run", 0.050, "30.80", 90.020, true), ("the host was not behind", 0.0, "30.80", 90.020, false), ("at another place", 0.050, "36.80", 90.018, false),
            })
            {
                var s = Empty();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    foreach (var (id, t, x, at) in new[]
                    {
                        ("4801", host ? 90.032 : 90.032 - ahead, "6.23", "41.67"), ("4802", host ? 90.673 : 90.048, "3.75", host ? y : "30.80"), ("4803", host ? 90.724 : 90.075, "10.18", "34.08"),
                    })
                        side.Add(New(t, "atk", id, "w1", "SummonMeteorStrike", x, at));
                    Slow(side, host ? hostSlow : 90.035, host ? hostSlow + 0.871 : 90.915);
                }
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "atk").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}; {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
            }
        }

        // 84.2 s: Circle Burner and a dash. The copy's cast had 34 ms less behind it as the time slowed down.
        [Test]
        private static void OneStandsInTheSlowMotionWhileTheOthersCastGoesOn()
        {
            foreach (bool onHost in new[] { true, false })
                foreach (var (what, slow, stood, hereSlow, thereSlow, next, clean) in new[]
                {
                    ("as in the run", true, 1.064, 0.399, 0.373, "Dash", true), ("nothing slowed the time", false, 1.064, 0.399, 0.373, "Dash", false),
                    ("the other had more of its cast behind it", true, 1.064, 0.399, 0.460, "Dash", false), ("another cast came next", true, 1.064, 0.399, 0.373, "UseIonSpike", false),
                    ("it stood before the time slowed", true, 0.350, 0.399, 0.373, "Dash", false),
                    ("it stood just before, and the other had less behind it by then", true, 0.394, 0.399, 0.350, "Dash", true),
                })
                {
                    var s = Empty();
                    var (here, there) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                    foreach (var side in new[] { here, there })
                    {
                        side.Add(New(89, "wst", "2", "Idle", "-"));
                        side.Add(New(side == here ? 90 : 90.008, "wst", "2", "UseCircleBurner", "UseCircleBurner"));
                        if (side == here) side.Add(New(90 + stood, "wst", "2", "Idle", "-"));
                        side.Add(New(side == here ? 91.114 : 91.121, "wst", "2", side == here ? "Dash" : next, side == here ? "Dash" : next));
                        side.Add(New(91.6, "wst", "2", "Idle", "-"));
                        if (slow) Slow(side, 90 + (side == here ? hereSlow : thereSlow), 91.265);
                    }
                    Check($"{what}, on the host {onHost}", clean, s, "StoodAsTheOthersCastWentOn", "wst");
                }
        }

        // 338.0 s: the slow motion of the own signature ended 102 ms later on the host, and the blow met the host's wizard in the cast after it.
        [Test]
        private static void ACastAfterASlowMotionThatEndedLaterOnTheHost()
        {
            foreach (var (what, hostEnds, hostCast, before, clean) in new[]
            {
                ("as in the run", 91.747, 93.007, "UseEarthJump", true), ("both ended together", 91.645, 93.007, "UseEarthJump", false),
                ("the host's was later by more than that", 91.747, 93.107, "UseEarthJump", false), ("another cast before it", 91.747, 93.007, "UseWindSlam", false),
            })
            {
                var s = Empty(11);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.Add(New(89, "wst", "1", "Idle", "-"));
                    side.Add(New(host ? 90 : 89.971, "wst", "1", host ? before : "UseEarthJump", host ? before : "UseEarthJump"));
                    Slow(side, host ? 90.002 : 89.974, host ? hostEnds : 91.645);
                    side.Add(New(host ? hostCast : 92.887, "wst", "1", "UseCreepingTendril", "UseCreepingTendril"));
                    if (!host) side.Add(New(93.367, "wst", "1", "Idle", "-"));
                    side.Add(New(host ? 93.438 : 93.434, "hit", "w1", "2", "0", "w0"));
                    side.Add(New(host ? 93.438 : 93.434, "wst", "1", "Hurt", "-"));
                    side.Add(New(93.72, "wst", "1", "Idle", "-"));
                }
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "wst" && m.Text.Contains("entered Idle")).Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}; {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
            }
        }

        // 46.0 s: the third wheel of a Tectonic Drill stood at an enemy as its sound began anew on the host alone.
        [Test]
        private static void AWheelWhoseSourceWasGivenAwayBeginsItsSoundAnew()
        {
            foreach (bool onHost in new[] { true, false })
                foreach (var (what, attack, ended, x, looped, clean) in new[]
                {
                    ("as in the run", "UseEarthWheel", 94.612, "11.75", "1", true), ("the wheel was gone", "UseEarthWheel", 93.0, "11.75", "1", false),
                    ("somewhere else", "UseEarthWheel", 94.612, "5.75", "1", false), ("of another arcana", "UseEarthDrill", 94.612, "11.75", "1", false),
                    ("a sound that runs once", "UseEarthWheel", 94.612, "11.75", "0", false),
                })
                {
                    var s = Empty();
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        side.Add(New(89.984, "atk", "4803", "w0", attack, "0.14", "41.49"));
                        side.Add(New(90, "snd", "4900", "Drill", "-0.14", "39.51", "1", "1", "0", "0.10", "-1.00"));
                        side.Add(New(ended, "went", "a4803", "11.75", "31.41"));
                    }
                    (onHost ? s.Host : s.Guest).Add(New(93.297, "snd", "4901", "Drill", x, "31.60", "1", looped, "0", "0.10", "-1.00"));
                    Check($"{what}, on the host {onHost}", clean, s, "WheelSoundTakenUpAgain", "snd");
                }
        }

        // moments-random-fight 2026-12-31_02-17-51, 121.5 s: the same with the hum of a Twister, on a guest.
        [Test]
        private static void ATwisterWhoseSourceWasGivenAwayBeginsItsHumAnew()
        {
            foreach (var (what, attack, ended, y, looped, clean) in new[]
            {
                ("as in the run", "UseTwister", 93.0, "47.66", "1", true), ("the twister was gone", "UseTwister", 91.5, "47.66", "1", false), ("somewhere else", "UseTwister", 93.0, "42.00", "1", false),
                ("of another arcana", "UseEarthWheel", 93.0, "47.66", "1", false), ("a sound that runs once", "UseTwister", 93.0, "47.66", "0", false),
            })
            {
                var s = Empty();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(90, "atk", "639", "w2", attack, "3.14", "39.17"));
                    side.Add(New(90, "snd", "2117", "TornadoLoop", "3.14", "39.17", "1", "1", "0", "0.05", "1.20"));
                    side.Add(New(ended, "went", "a639", "3.64", "48.56"));
                }
                s.Guest.Add(New(92.081, "snd", "2224", "TornadoLoop", "3.59", y, "1", looped, "0", "0.05", "1.20"));
                Check(what, clean, s, "WheelSoundTakenUpAgain", "snd");
            }
        }
    }
}

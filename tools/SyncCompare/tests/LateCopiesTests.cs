using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // The rules of LateCopies.cs: each case with its numbers, and beside it those that stay faults.
    internal static class LateCopiesTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };
        private static Ev Long(double end, int ms) => New(end, "feel", "-", "hitchMs", ms + ".00");

        private static void Check(string what, bool clean, Session s, string rule, string kind, string says = "", bool otherOnes = false)
        {
            foreach (var list in new[] { s.Host, s.Guest })
            {
                var sorted = list.OrderBy(e => e.T).ToList();
                list.Clear();
                list.AddRange(sorted);
            }
            var rules = Rules.Load();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), rules);
            var found = c.Mismatches.Where(m => m.Kind == kind && m.Text.Contains(says)).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == (clean || otherOnes), $"{what}: {rule} counted, of {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}; {string.Join(" | ", found)}");
        }

        private static void Enemy(List<Ev> side, string prefab, params (double At, string State)[] states)
        {
            side.Add(New(48, "esp", "900", prefab, "1.00", "2.00"));
            side.Add(New(48.5, "est", "900", "Stand"));
            foreach (var (at, state) in states) side.Add(New(at, "est", "900", state));
            for (double t = 48.1; t < 56; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", states.LastOrDefault(x => x.At <= t).State ?? "Stand"));
        }

        private static void Slow(List<Ev> side, double from)
        {
            side.Add(New(from, "slow", "-", "1"));
            side.Add(New(from + 0.857, "slow", "-", "0"));
        }

        // soak-coop-3p 2026-12-30_08-35-52, 566.9 s: the last kick killed a wizard. The guest's was paired with the one before, 3.6 units off.
        [Test]
        private static void AKickThatKilledComesInTheSlowMotionOnTheGuest()
        {
            foreach (var (what, slow, behind, last, x, clean) in new[]
            {
                ("as recorded", true, 0.095, 50.659, "2.58", true), ("no slow motion", false, 0.095, 50.659, "2.58", false), ("at another place", true, 0.095, 50.659, "6.58", false),
                ("the copy was not behind", true, 0.005, 50.659, "2.58", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "slow");
                foreach (var (side, one, two, three, x3, first, second) in new[] { (s.Host, 48.808, 49.056, 50.0, "2.64", 49.081, 50.024), (s.Guest, 48.808 + behind, 49.75, last, x, 49.094, 50.039) })
                {
                    side.Add(New(one, "atk", "4800", "-", "FireBossFireCombo", "-0.72", "39.75"));
                    side.Add(New(two, "atk", "4801", "-", "FireBossFireCombo", "0.91", "36.88"));
                    side.Add(New(three, "atk", "4802", "-", "FireBossFireCombo", x3, "33.83"));
                    if (slow) foreach (double from in new[] { first, second }) Slow(side, from);
                }
                Check(what, clean, s, "PutOffAsTheCopyWasBehind", "atk", otherOnes: x == "6.58"); // the kick before it is put off too
            }
        }

        // moments-random-versus 2026-12-30_16-54-51, 303.3 s: the own wizard's storm, two swords of it, and one that had fallen everywhere before the time slowed down.
        [Test]
        private static void SwordsOfAStormThatWasBehindComeInTheSlowMotionOnTheHost()
        {
            foreach (var (what, slot, slow, hostCast, x, second, clean) in new[]
            {
                ("as recorded", "1", true, 50.035, "28.31", 52.487, true), ("a friend's", "0", true, 50.035, "28.31", 52.487, false), ("no slow motion", "1", false, 50.035, "28.31", 52.487, false),
                ("the host's storm was not behind", "1", true, 50.0, "28.31", 52.487, false), ("both at another place", "1", true, 50.035, "33.31", 52.487, false),
                ("the host's storm was further behind than its swords", "1", true, 50.1, "28.31", 52.487, false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "slow");
                foreach (var (side, cast, before, one, two, from, at) in new[] { (s.Host, hostCast, 51.874, 52.387, second, 51.892, x), (s.Guest, 50.0, 51.831, 51.880, 51.897, 51.898, "28.31") })
                {
                    side.Add(New(cast, "wst", slot, "UseChaosSwordStorm", "UseChaosSwordStorm"));
                    side.Add(New(cast + 1.2, "wst", slot, "Idle", "-"));
                    foreach (var (t, id, place, y) in new[] { (before, "4800", "27.90", "-16.07"), (one, "4801", at, "-18.28"), (two, "4802", at == "28.31" ? "24.57" : "36.57", "-20.11") })
                        side.Add(New(t, "atk", id, "w" + slot, "UseChaosSwordStorm", place, y));
                    if (slow) Slow(side, from);
                }
                Check(what, clean, s, "SwordPutOffAsTheHostsStormWasBehind", "atk");
            }
        }

        // The same run, 96.7 s
        [Test]
        private static void ADashGoesOnUntilTheOwnWizardIsMadeToFall()
        {
            foreach (var (what, end, fall, off, clean) in new[]
            {
                ("as recorded", "Fall", 50.024, 3.5, true), ("the host's did not fall", "Fall", 0.0, 3.5, false), ("the own one was hit", "Hurt", 50.024, 3.5, false),
                ("further than it dashes meanwhile", "Fall", 50.024, 9.5, false),
            })
            {
                var s = new Session(0) { TripMs = 4 };
                foreach (var side in new[] { s.Host, s.Guest })
                    side.RemoveAll(e => e.Kind == "slow" || e.Kind is "wst" or "wiz" && e.Key == "1" || e.Kind == "clk" || e.Kind is "pic" or "move" && e.Key == "w1");
                for (double t = 48; t < 53; t += 0.1)
                    foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(t, "wiz", "1", "26.17", "-23.25", "100", "Idle", "1"));
                s.Guest.Add(New(50.085, "wiz", "1", "26.17", Session.N(-23.25 + off), "100", "LightningDash", "1"));
                s.Guest.Add(New(50, "wst", "1", "LightningDash", "LightningDash"));
                s.Guest.Add(New(50.116, "wst", "1", end, "-"));
                if (fall > 0) s.Host.Add(New(fall, "wst", "1", "Fall", "-"));
                Check(what, clean, s, "WaitedToFall", "wiz");
            }
        }

        // playthrough-lightning 2026-12-29_20-55-26, 574.0 s
        [Test]
        private static void ARogueThatWasHitBeforeItsCopyWokeUp()
        {
            foreach (var (what, wakes, hurt, hurtThere, frame, hits, clean) in new[]
            {
                ("as recorded", 50.074, 50.171, 50.126, 72, false, true), ("no long frame", 50.074, 50.171, 50.126, 17, false, false), ("it woke in time", 49.95, 50.171, 50.126, 72, false, false),
                ("the attack lasted", 50.074, 50.271, 50.226, 72, false, false), ("it hurt somebody", 50.074, 50.171, 50.126, 72, true, false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "Rogue", (50, "Attack"), (hurtThere, "Hurt"));
                Enemy(s.Guest, "Rogue", (hurt, "Hurt"));
                s.Host.Add(New(49.911, "wake", "900"));
                s.Guest.Add(New(wakes, "wake", "900"));
                s.Guest.Add(Long(hurt - 0.007, frame));
                s.Host.Add(New(50.001, "atk", "901", "e900", "NeutralRogueAttack", "1.00", "2.00"));
                if (hits)
                    foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(50.09, "hit", "w1", "10", "0", "e900"));
                foreach (string kind in new[] { "est", "atk" }) Check(what, clean, s, "HitBeforeTheCopyWokeUp", kind, "Attack");
            }
        }

        // no-aim 2026-12-30_11-43-56, 23.0 s: Thunder Drop puts its last picture back while it is shown. The host's frame of 56 ms went over that.
        [Test]
        private static void APicturePutBackInsideALongFrame()
        {
            foreach (var (what, frame, ms, to, clean) in new[]
            {
                ("as recorded", 56, 472, "1.03", true), ("no long frame", 17, 472, "1.03", false), ("the host's was shorter", 56, 352, "1.03", false), ("it ended elsewhere", 56, 472, "0.80", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "pic" && e.Key == "w1" && e.T >= Session.T0 + 49000 && e.T < Session.T0 + 52000);
                void Shown(List<Ev> side, double end, string from, string until, int took) => side.Add(New(end, "pic", "w1", "GroundSlamDown", from, until, took.ToString(), took.ToString(), "0.00", "500"));
                Shown(s.Host, 50, "0.50", "1.00", 252);
                Shown(s.Host, 50 + ms / 1000.0, "0.20", to, ms);
                s.Host.Add(Long(50.119, frame));
                Shown(s.Guest, 49.921, "0.50", "1.00", 249);
                Shown(s.Guest, 50.039, "0.20", "0.44", 118);
                Shown(s.Guest, 50.391, "0.38", "1.01", 352);
                Check(what, clean, s, "PutBackInsideALongFrame", "pic", "began at");
            }
        }

        // stun-edge 2026-12-30_11-50-54, 36.2 s
        [Test]
        private static void AGustThatWasOverInALongFrame()
        {
            foreach (var (what, frame, x, trail, clean) in new[]
            {
                ("as recorded", 274, "-4.60", true, true), ("a shorter frame", 120, "-4.60", true, false), ("a dash elsewhere", 274, "-8.60", true, false), ("no gust there", 274, "-4.60", false, false),
            })
                foreach (bool onGuest in new[] { false, true })
                {
                    var s = new Session();
                    var (here, there) = onGuest ? (s.Guest, s.Host) : (s.Host, s.Guest);
                    foreach (var (side, at, from) in new[] { (here, 50.0, "-4.60"), (there, 50.016, x) })
                    {
                        side.Add(New(at, "atk", "4801", "w1", "Dash", from, "1.90"));
                        if (side == here || trail) side.Add(New(at + 0.007 + (side == there ? 0.068 : 0), "cos", "4802", "WindTrail", from, "1.90", "-", "-", "-", "-"));
                    }
                    here.Add(New(50.019, "cos", "4803", "AirWaveShockwave", "-4.55", "1.90", "6.00", "-180", "3-3-3-2", "Default"));
                    there.Add(Long(50.313, frame));
                    Check(what + (onGuest ? ", on the host" : ""), clean, s, "GustOverInALongFrame", "cos", "AirWaveShockwave");
                }
        }
    }
}

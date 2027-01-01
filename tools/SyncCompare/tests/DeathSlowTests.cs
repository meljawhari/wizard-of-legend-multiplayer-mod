using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // A death slows the time down, 28 times. What was a few milliseconds apart then is up to a second apart: each case as versus-match, -air and -chaos recorded it on
    // 2026-12-29 from 06:06 to 06:12, and beside it those that stay faults.
    internal static class DeathSlowTests
    {
        private const string Stroke = "ShockTouchBasic";

        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static void Steps(List<Ev> side, string slot, params (double At, string State)[] states)
        {
            side.RemoveAll(e => e.Kind == "slow" || e.Kind == "wst" && e.Key == slot && e.T >= Session.T0 + 49000 && e.T < Session.T0 + 52000);
            foreach (var (at, state) in states) side.Add(New(at, "wst", slot, state, "-"));
        }

        private static void Slow(List<Ev> side, double from, double to)
        {
            side.Add(New(from, "slow", "-", "1"));
            side.Add(New(to, "slow", "-", "0"));
        }

        private static void Check(string what, bool clean, Session s, string rule, params string[] kinds)
        {
            foreach (var list in new[] { s.Host, s.Guest })
            {
                var sorted = list.OrderBy(e => e.T).ToList();
                list.Clear();
                list.AddRange(sorted);
            }
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => kinds.Contains(m.Kind)).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            if (clean) T.Check(c.Excused.Any(e => e.Rule == rule), $"{what}: {rule} counted, of {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
        }

        [Test]
        private static void AStrokeTooManyTakesTheRestOfTheOneBeforeWithIt()
        {
            foreach (var (what, extra, slow, ends, clean) in new[]
            {
                ("as recorded", "w0", true, 51.138, true), ("none was taken back", "", true, 51.138, false), ("another wizard's", "w1", true, 51.138, false),
                ("no slow motion", "w0", false, 51.138, false), ("longer than a stroke lasts", "w0", true, 51.6, false),
            })
            {
                var s = new Session();
                Steps(s.Host, "0", (50.044, Stroke), (ends, "Idle"));
                Steps(s.Guest, "0", (50.056, Stroke), (50.155, Stroke), (50.157, "Idle"));
                int clock = (int)Math.Round((ends - 50.044) * 1000);
                s.Host.Add(New(ends + 0.001, "pic", "w0", "ForehandDown", "0.25", "1.00", (slow ? clock - 717 : clock).ToString(), clock.ToString(), "0.00", "500"));
                s.Guest.Add(New(50.157, "pic", "w0", "ForehandDown", "0.25", "0.42", "101", "101", "0.00", "500"));
                if (extra != "") s.Guest.Add(New(50.157, "xtra", extra, Stroke));
                if (slow)
                {
                    Slow(s.Host, 50.128, 51.006);
                    Slow(s.Guest, 50.157, 51.034);
                }
                Check(what, clean, s, "StretchedBySlowMotion", "wst");
            }
        }

        [Test]
        private static void ACastThatEndedInARunOnBothScreens()
        {
            foreach (var (what, slow, clean) in new[] { ("as recorded", true, true), ("no slow motion", false, false) })
            {
                var s = new Session();
                Steps(s.Guest, "1", (49.951, Stroke), (50.190, "Run"), (50.242, "Idle"));
                Steps(s.Host, "1", (49.981, Stroke), (50.893, "Run"), (50.926, "Idle"));
                if (slow)
                {
                    Slow(s.Guest, 50.225, 51.103);
                    Slow(s.Host, 50.198, 51.077);
                }
                Check(what, clean, s, "StretchedBySlowMotion", "wst");
            }
        }

        [Test]
        private static void AnOwnStrokeThatTheHostsWizardDidNotLiveToStrike()
        {
            foreach (var (what, slot, began, dies, slow, clean) in new[]
            {
                ("as recorded", "1", 49.894, true, true, true), ("a friend's", "0", 49.894, true, true, false), ("the host's had begun long before", "1", 49.800, true, true, false),
                ("the host's lived on", "1", 49.894, false, true, false), ("no slow motion", "1", 49.894, true, false, false),
            })
            {
                var s = new Session();
                Steps(s.Guest, slot, (49.851, Stroke), (50.465, "Dead"));
                Steps(s.Host, slot, (began, Stroke), dies ? (50.469, "Dead") : (50.9, "Idle"));
                s.Guest.Add(New(49.904, "atk", "762", "w" + slot, Stroke, "10.10", "-18.21"));
                s.Guest.Add(New(49.904, "cos", "2954", "LightningCompactTrail", "10.10", "-18.21", "2.00", "90", "4-4-4-4", "Effect"));
                s.Guest.Add(New(50.463, "hit", "e3", "6", "0", "w" + slot));
                s.Guest.Add(New(50.463, "cos", "2957", "LightningHitEffect", "12.20", "-19.78", "2.00", "90", "4-4-4-4", "Effect"));
                if (slow)
                {
                    Slow(s.Guest, 49.886, 50.763);
                    Slow(s.Host, 49.875, 50.752);
                }
                Check(what, clean, s, "OvertakenByTheBlow", "atk", "cos");
            }
        }

        [Test]
        private static void ABlowCameBeforeTheHostsStroke()
        {
            foreach (var (what, slot, mine, struck, its, blow, stood, second, clean) in new[]
            {
                ("begun sooner", "1", 50.035, 50.130, 50.116, 50.200, 0, 0.0, true), ("the host's had the time for it", "1", 50.035, 50.130, 50.040, 50.200, 0, 0.0, false),
                ("due in a long frame", "1", 49.961, 50.061, 49.998, 50.138, 50, 0.0, true), ("the same without one", "1", 49.961, 50.061, 49.998, 50.138, 0, 0.0, false),
                ("one out of two in a long frame", "0", 50.194, 50.244, 50.191, 50.390, 148, 50.343, true), ("the same without one", "0", 50.194, 50.244, 50.191, 50.390, 0, 50.343, false),
                ("a friend's before the host's", "0", 50.035, 50.130, 50.116, 50.200, 0, 0.0, false),
            })
            {
                var s = new Session();
                Steps(s.Guest, slot, (mine, Stroke), (blow + 0.02, "Hurt"), (50.8, "Idle"));
                Steps(s.Host, slot, (its, Stroke), (blow, "Hurt"), (50.8, "Idle"));
                s.Guest.Add(New(struck, "atk", "762", "w" + slot, Stroke, "10.10", "-18.21"));
                if (second > 0)
                {
                    s.Guest.Add(New(second, "atk", "763", "w" + slot, Stroke, "10.40", "-18.40"));
                    s.Host.Add(New(blow - 0.016, "atk", "760", "w" + slot, Stroke, "10.50", "-18.50"));
                }
                if (stood > 0) s.Host.Add(New(second > 0 ? 50.359 : 50.152, "feel", "-", "hitchMs", stood + ".00"));
                Check(what, clean, s, "OvertakenByTheBlow", "atk");
            }
        }

        // versus-match 2026-12-31_00-43-53, 248.5 s: the host's game stood still as the press came, so its cast began 218 ms after the guest's.
        [Test]
        private static void ACastThatALongFrameOfTheHostHeldBackIsTheSameCast()
        {
            foreach (var (what, slot, stood, blow, clean) in new[]
            {
                ("as in the run", "1", 153.31, 50.264, true), ("without the long frame", "1", 0.0, 50.264, false), ("a shorter one explains too little", "1", 10.0, 50.264, false),
                ("the host's had the time for it", "1", 153.31, 50.420, false), ("a friend's copy", "0", 153.31, 50.264, false),
            })
            {
                var s = new Session();
                Steps(s.Guest, slot, (50.000, Stroke), (blow + 0.021, "Hurt"), (50.8, "Idle"));
                Steps(s.Host, slot, (50.218, Stroke), (blow, "Hurt"), (50.8, "Idle"));
                s.Guest.Add(New(50.125, "atk", "762", "w" + slot, Stroke, "10.10", "-18.21"));
                if (stood > 0) s.Host.Add(New(50.194, "feel", "-", "hitchMs", stood.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
                Check(what, clean, s, "OvertakenByTheBlow", "atk");
            }
        }

        [Test]
        private static void TheBurstOfAStrokeThatABlowKeptFromTheHost()
        {
            foreach (var (what, hostHit, strokeAt, clean) in new[] { ("as recorded", true, 50.178, true), ("nobody hit the host's", false, 50.178, false), ("long after a stroke", true, 49.9, false) })
            {
                var s = new Session();
                Steps(s.Guest, "1", (49.88, Stroke), (50.197, "Hurt"), (50.8, "Idle"));
                if (hostHit) Steps(s.Host, "1", (49.88, Stroke), (50.188, "Hurt"), (50.8, "Idle"));
                else Steps(s.Host, "1", (49.88, Stroke), (50.8, "Idle"));
                if (hostHit) s.Host.Add(New(50.188, "hit", "w1", "5", "0", "w0"));
                s.Guest.Add(New(strokeAt, "atk", "248", "w1", Stroke, "26.92", "-28.66"));
                s.Guest.Add(New(50.327, "atk", "250", "w1", "LightningBurstBasic", "26.48", "-27.76"));
                Check(what, clean, s, "SecondHalfOfInterrupted", "atk");
            }
        }

        [Test]
        private static void ALeapAndALineThatTheHostsWizardDidNotComeTo()
        {
            foreach (var (what, own, dies, clean) in new[] { ("as recorded", "Player1", 50.026, true), ("another wizard's", "Player2", 50.026, false), ("the host's had the time to land", "Player1", 50.060, false) })
            {
                var s = new Session();
                Steps(s.Guest, "1", (50.000, "UseHeroicLeap"), (dies + 0.012, "Dead"));
                Steps(s.Host, "1", (50.023, "UseHeroicLeap"), (dies, "Dead"));
                s.Guest.Add(New(50.019, "atk", "69", "-", own, "0.00", "38.89"));
                Check("leap, " + what, clean, s, "OvertakenByTheBlow", "atk");
            }
            foreach (var (what, falls, there, clean) in new[] { ("as recorded", 50.173, true, true), ("the host's had the time for it", 50.340, true, false), ("the host's did not fall", 50.173, false, false) })
            {
                var s = new Session();
                Steps(s.Guest, "1", (50.000, "TeleStrike"), (50.360, "Fall"), (50.8, "Idle"));
                if (there) Steps(s.Host, "1", (50.021, "TeleStrike"), (falls, "Fall"), (50.8, "Idle"));
                else Steps(s.Host, "1", (50.021, "TeleStrike"), (50.8, "Idle"));
                foreach (var (side, at) in new[] { (s.Guest, 50.148), (s.Host, 50.171) }) side.Add(New(at, "atk", "83", "w1", "TeleStrike", "0.00", "38.90"));
                s.Guest.Add(New(50.166, "cos", "214", "LightningTip", "0.00", "39.90", "1.00", "90", "4-4-4-4", "Actor"));
                Check("line, " + what, clean, s, "ShownBeforeTheBlow", "cos");
            }
        }

        [Test]
        private static void TheWhirlComesLaterWhenTheBlowWasADeath()
        {
            foreach (var (what, itsShot, dies, clean) in new[] { ("as recorded", true, true, true), ("another shot's", false, true, false), ("the host's lived on", true, false, false) })
            {
                var s = new Session();
                Steps(s.Guest, "1", (49.875, "AirSpinBasic"), (49.976, "Dead"));
                Steps(s.Host, "1", (49.911, "AirSpinBasic"), dies ? (49.978, "Dead") : (50.6, "Idle"));
                Slow(s.Guest, 49.992, 50.869);
                Slow(s.Host, 49.995, 50.873);
                s.Guest.Add(New(49.974, "atk", "5834", "w1", "AirSpinBasic", "-6.10", "159.71"));
                s.Guest.Add(New(49.974, "prj", "2314", "w1", "AirSpinner", "-6.10", "159.71", "4-4-4-2", "Actor"));
                s.Guest.Add(New(51.100, "cos", "21957", "WindTwirlSmallEffect", "-6.03", "160.29", "6.00", "84", "4-4-4-1", "Effect"));
                s.Guest.Add(New(51.101, "went", itsShot ? "a5834" : "a5835", "-6.53", "160.10"));
                Check(what, clean, s, "ShownBeforeTheBlow", "cos");
            }
        }

        [Test]
        private static void TheWhirlOfAStrokeThatABlowBrokeOff()
        {
            foreach (var (what, hostHit, struckThere, clean) in new[] { ("as recorded", true, false, true), ("nobody hit the host's", false, false, false), ("the host's had struck", true, true, false) })
            {
                var s = new Session();
                Steps(s.Guest, "0", (50.082, "AirSpinBasic"), (50.186, "Hurt"), (50.8, "Idle"));
                if (hostHit) Steps(s.Host, "0", (50.077, "AirSpinBasic"), (50.177, "Hurt"), (50.8, "Idle"));
                else Steps(s.Host, "0", (50.077, "AirSpinBasic"), (50.8, "Idle"));
                if (hostHit) s.Host.Add(New(50.177, "hit", "w0", "5", "0", "w1"));
                s.Guest.Add(New(50.184, "atk", "653", "w0", "AirSpinBasic", "15.01", "-28.50"));
                if (struckThere) s.Host.Add(New(50.175, "atk", "640", "w0", "AirSpinBasic", "15.01", "-28.50"));
                s.Guest.Add(New(50.186, "cos", "2659", "WindTwirlSmallEffect", "15.01", "-28.50", "6.00", "89", "4-4-4-1", "Effect"));
                Check(what, clean, s, "ShownBeforeTheBlow", "cos");
            }
        }

        [Test]
        private static void WhatTheLastStrikeOfACutCastLeaves()
        {
            // Moments-1, 64.1 s: three strikes of the leap here, one there, and the whirl of the last one ends 1.2 s later.
            foreach (var (what, hostsToo, x, clean) in new[] { ("as recorded", 1, "0.00", true), ("the host's had struck as often", 3, "0.00", false), ("elsewhere", 1, "4.00", false) })
            {
                var s = new Session();
                Steps(s.Guest, "1", (50.054, "UseHeroicLeap"), (50.092, "Dead"));
                Steps(s.Host, "1", (50.077, "UseHeroicLeap"), (50.080, "Dead"));
                Slow(s.Guest, 50.097, 50.966);
                Slow(s.Host, 50.085, 50.956);
                double[] at = { 50.055, 50.076, 50.080 };
                for (int i = 0; i < at.Length; i++) s.Guest.Add(New(at[i], "atk", (68 + i).ToString(), "w1", "UseHeroicLeap", "0.00", "39.29"));
                for (int i = 0; i < hostsToo; i++) s.Host.Add(New(50.079, "atk", (55 + i).ToString(), "w1", "UseHeroicLeap", "0.00", "38.90"));
                s.Guest.Add(New(51.296, "snd", "348", "TornadoEnd", x, "39.29", "1", "0", "0", "-1.00", "1.00"));
                Check(what, clean, s, "ShownBeforeTheBlow", "snd");
            }
            // 75.4 s: the second strike's line goes as the pit ends the cast.
            foreach (bool fell in new[] { true, false })
            {
                var s = new Session();
                Steps(s.Guest, "1", (50.048, "TeleStrike"), (50.412, "Fall"), (50.8, "Idle"));
                if (fell) Steps(s.Host, "1", (50.069, "TeleStrike"), (50.221, "Fall"), (50.8, "Idle"));
                else Steps(s.Host, "1", (50.069, "TeleStrike"), (50.8, "Idle"));
                foreach (var (side, t, key) in new[] { (s.Guest, 50.196, "83"), (s.Host, 50.219, "61"), (s.Guest, 50.328, "84") }) side.Add(New(t, "atk", key, "w1", "TeleStrike", "0.00", "38.90"));
                s.Guest.Add(New(50.412, "cos", "223", "LightningLine", "-1.50", "40.40", "2.00", "90", "4-4-4-4", "Effect"));
                Check("second strike, fell " + fell, fell, s, "ShownBeforeTheBlow", "cos");
            }
        }
    }
}

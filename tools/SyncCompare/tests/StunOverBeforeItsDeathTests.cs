using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // versus-match-chaos 2027-01-02_08-14-41 (version 1328, four games at 120), 189.5 and 206.0 s
    internal static class StunOverBeforeItsDeathTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static Session Begin()
        {
            var s = new Session { TripMs = 20 };
            foreach (var side in new[] { s.Host, s.Guest })
            {
                side.RemoveAll(e => e.Kind is "feel" or "wiz" && e.T > Session.T0 + 49900 && e.T < Session.T0 + 51000);
                side.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T >= Session.T0 + 49000 && e.T < Session.T0 + 52000);
                for (double t = 49.95; t < 51; t += 1 / 60.0) side.Add(New(t, "feel", "-", "frameMs", "16.70"));
            }
            return s;
        }

        private static void Steps(List<Ev> side, params (double At, string State)[] states)
        {
            foreach (var (at, state) in states) side.Add(New(at, "wst", "1", state, "-"));
        }

        private static void Check(string what, bool clean, Session s, string rule, string kind, string told)
        {
            s.Host.ByTime();
            s.Guest.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var rows = c.Mismatches.Where(m => m.Kind == kind && m.Text.Contains(told)).ToList();
            T.Check((rows.Count == 0) == clean, $"{rule}, {what}: {string.Join(" | ", rows.Select(m => m.Text))}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{rule}, {what}: counted");
        }

        [Test]
        private static void TheSignOfAStunThatWasOverBeforeTheWordOfTheDeath()
        {
            foreach (var (what, tick, over, next, told, hostFree, x, clean) in new[]
            {
                ("as recorded", 50.467, 50.486, "Dead", 50.503, false, 40.0, true),
                ("the tick fell after the sign", 50.489, 50.486, "Dead", 50.503, false, 40.0, false), ("no tick", 0.0, 50.486, "Dead", 50.503, false, 40.0, false),
                ("the word of the death was late", 50.467, 50.486, "Dead", 50.6, false, 40.0, false), ("it did not die", 50.467, 50.486, "Hurt", 50.503, false, 40.0, false),
                ("the host's was free too", 50.467, 50.486, "Dead", 50.503, true, 40.0, false), ("over somebody else", 50.467, 50.486, "Dead", 50.503, false, 44.0, false),
            })
            foreach (string kind in new[] { "cos", "snd" })
            {
                var s = Begin();
                Steps(s.Host, (50, "Hurt"), (50.486, next));
                if (hostFree) Steps(s.Host, (50.47, "Idle"));
                if (tick > 0) s.Host.Add(New(tick, "hit", "w1", "2", "0", "-"));
                Steps(s.Guest, (50.007, "Hurt"), (over, "Idle"), (over + 0.015, "UseIceChakram"), (told, next));
                s.Guest.Add(New(over, "wiz", "1", "40.00", "20.00", "1", "Idle", "3", "IdleRight"));
                s.Guest.Add(kind == "cos" ? New(over, "cos", "9001", "StunRecoverEmote", Session.N(x), "22.50", "4.00", "90", "4-4-4-4", "Effect")
                    : New(over, "snd", "9002", "StunRecover", Session.N(x), "22.50", "1", "0", "0", "-1.00", "1.00"));
                Check($"{what}, {kind}", clean, s, "StunOverBeforeTheWordOfItsDeath", kind, "StunRecover");
            }
        }

        // The word of the blow was there 3 ms after the spinner was made, in one picture of 43 ms, so the spinner had no step in which to begin its sound.
        [Test]
        private static void ASpinnerThatWentInThePictureInWhichItCame()
        {
            foreach (var (what, struck, state, made, clean) in new[]
            {
                ("as recorded", 50.055, "Hurt", true, true), ("struck a picture later", 50.085, "Hurt", true, false), ("not struck", 50.055, "Idle", true, false), ("never made", 50.055, "Hurt", false, false),
            })
            {
                var s = Begin();
                Steps(s.Host, (49.88, "AirSpinBasic"), (50.021, "Hurt"));
                Steps(s.Guest, (49.89, "AirSpinBasic"), (struck, state));
                s.Host.Add(New(50, "prj", "9064", "w1", "AirSpinner", "24.73", "-26.82", "4-4-4-2", "Actor"));
                if (made) s.Guest.Add(New(50.052, "prj", "9068", "w1", "AirSpinner", "24.74", "-26.80", "4-4-4-2", "Actor"));
                s.Host.Add(New(50.02, "snd", "9003", "StandardSpin", "24.73", "-26.82", "1", "1", "0", "-1.00", "0.94"));
                Check(what, clean, s, "OfASpinnerCutOffAsItCame", "snd", "StandardSpin");
            }
        }
    }
}

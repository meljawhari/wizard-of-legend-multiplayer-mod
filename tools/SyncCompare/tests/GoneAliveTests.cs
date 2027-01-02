using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // The red flash of an enemy that was struck on the host and gone alive in the next frames (ShortLives.cs, FlashOfOneThatWasGoneAlive), as recorded in
    // last-shots-1 2026-12-30_19-56-49 at 481.3 s.
    internal static class GoneAliveTests
    {
        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + (long)ms, Kind = kind, Key = key, F = f };

        private static List<Ev> Screen(double at, double goneAfter, bool flashes, string left, bool sparks, double sparkBefore = 0, double sparkY = 3.35)
        {
            var all = new List<Ev>
            {
                New(-1000, "esp", "900", "Knight", "0.00", "8.00"), New(-1000, "hp", "e900", "190"),
                New(at, "hp", "e900", left), New(at, "dmg", "e900", "1", "0", "0"), New(at + goneAfter, "edie", "900")
            };
            if (flashes) all.Add(New(at, "cos", "7001", "Flash.e900", "0.00", "2.55", "1.00", "90", "4-4-4-4", "Actor", "e900", "0.00", "0.00"));
            if (sparks) all.Add(New(at + (flashes ? 0 : goneAfter - sparkBefore), "cos", "7000", "HitSparkEmitter", "0.00", Session.N(sparkY), "4.00", "90", "4-4-4-4", "Effect"));
            return all;
        }

        [Test]
        private static void NobodyIsLeftToTurnRed()
        {
            foreach (var (what, host, guest, clean) in new[]
            {
                ("as in the run", Screen(0, 33, true, "189", true), Screen(23, 50, false, "189", true), true),
                ("the host's stood there longer", Screen(0, 400, true, "189", true), Screen(23, 420, false, "189", true), false),
                ("the guest's stood there longer than it waits", Screen(0, 33, true, "189", true), Screen(23, 300, false, "189", true), false),
                ("it died", Screen(0, 33, true, "0", true), Screen(23, 50, false, "0", true), false),
                ("the guest saw nothing of the blow", Screen(0, 33, true, "189", true), Screen(23, 50, false, "189", false), false),
                ("the spark came while it still stood there", Screen(0, 33, true, "189", true), Screen(23, 80, false, "189", true, sparkBefore: 40), false),
                ("the spark was another's", Screen(0, 33, true, "189", true), Screen(23, 50, false, "189", true, sparkY: 6.0), false),
            })
            {
                var s = new Session(0);
                s.Host.AddRange(host);
                s.Guest.AddRange(guest);
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                T.Check(c.Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("Flash.e900")) != clean, $"{what}: {string.Join("; ", c.Mismatches.Select(m => m.Text))}");
                T.Check(c.Excused.Any(e => e.Rule == "FlashOfOneThatWasGoneAlive") == clean, $"{what}: counted");
            }
        }

        // Three blows of 7 in one frame on a ghoul with 10 health (ShortLives.cs, HealthBetweenTwoBlowsOfOneFrame), as recorded in versus-match-chaos 2027-01-01_20-01-42 at 130.3 s.
        [Test]
        private static void WhatTheFirstOfSeveralBlowsLeftWasTrueForAMoment()
        {
            foreach (var (what, health, apart, lastsMs, after, clean) in new[]
            {
                ("as in the run", "3", 0d, 79d, "0", true), ("no blow leaves that much", "4", 0d, 79d, "0", false), ("the blows came one after the other", "3", 40d, 79d, "0", false),
                ("it was shown for long", "3", 0d, 400d, "0", false), ("it stayed", "3", 0d, -1d, "0", false), ("what it showed then was wrong", "3", 0d, 79d, "5", false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(-3000, "esp", "900", "Ghoul", "0.00", "8.00"));
                    side.Add(New(-3000, "hp", "e900", "10"));
                }
                for (int i = 0; i < 3; i++) s.Host.Add(New(-i * apart, "hit", "e900", "7", "0", "w1"));
                s.Host.Add(New(2, "hp", "e900", "0"));
                s.Guest.Add(New(5, "hp", "e900", health));
                if (lastsMs > 0) s.Guest.Add(New(5 + lastsMs, "hp", "e900", after));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                T.Check(c.Mismatches.Any(m => m.Kind == "hp" && m.Text.Contains("900")) != clean, $"{what}: {string.Join("; ", c.Mismatches.Select(m => m.Text))}");
                T.Check(c.Excused.Any(e => e.Rule == "HealthBetweenTwoBlowsOfOneFrame") == clean, $"{what}: counted");
            }
        }

        // The last health of an enemy that a won round took away (ShortLives.cs, HealthOfOneThatWasTakenAway), as recorded in versus-match-chaos 2027-01-01_19-15-21 at 83.5 s:
        // times from the host's blow. The host's picture from 36 ms on took 70 ms, the guest's from 57 ms on 66 ms.
        [Test]
        private static void NobodyIsLeftToShowItsHealth()
        {
            foreach (var (what, hostGone, hostLong, guestGone, guestLong, number, numberAt, had, left, clean) in new[]
            {
                ("as in the run", 106d, 70d, 112d, 66d, "7", 24d, "54", "47", true),
                ("it lives on, on both", -1d, 70d, -1d, 66d, "7", 24d, "54", "47", false),
                ("only the host's went", 106d, 70d, -1d, 66d, "7", 24d, "54", "47", false),
                ("the host had no long picture", 106d, 0d, 112d, 66d, "7", 24d, "54", "47", false),
                ("the guest had no long picture", 106d, 70d, 112d, 0d, "7", 24d, "54", "47", false),
                ("the guest's stood there longer", 106d, 70d, 400d, 66d, "7", 24d, "54", "47", false),
                ("the guest showed no number", 106d, 70d, 112d, 66d, "", 24d, "54", "47", false),
                ("the guest showed another number", 106d, 70d, 112d, 66d, "9", 24d, "54", "47", false),
                ("the guest was behind before that blow too", 106d, 70d, 112d, 66d, "7", 24d, "61", "47", false),
            })
            {
                var s = new Session(0);
                foreach (var (side, gone, pictureFrom, picture) in new[] { (s.Host, hostGone, 36d, hostLong), (s.Guest, guestGone, 57d, guestLong) })
                {
                    side.Add(New(-3000, "esp", "900", "Knight", "0.00", "8.00"));
                    side.Add(New(-3000, "hp", "e900", "100"));
                    side.Add(New(-2000, "hp", "e900", "61"));
                    if (side == s.Host || had == "54") side.Add(New(-1500, "hp", "e900", "54"));
                    if (gone > 0) side.Add(New(gone, "edie", "900"));
                    if (picture > 0) side.Add(New(pictureFrom + picture, "feel", "-", "hitchMs", Session.N(picture)));
                }
                s.Host.Add(New(0, "hp", "e900", left));
                s.Host.Add(New(0, "dmg", "e900", "7", "0", "0"));
                if (number != "") s.Guest.Add(New(numberAt, "dmg", "e900", number, "0", "0"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                T.Check(c.Mismatches.Any(m => m.Kind == "hp" && m.Text.Contains("never showed " + left)) != clean, $"{what}: {string.Join("; ", c.Mismatches.Select(m => m.Text))}");
                T.Check(c.Excused.Any(e => e.Rule == "HealthOfOneThatWasTakenAway") == clean, $"{what}: counted");
            }
        }

        // The cry of the same knight, as recorded in last-shots-3 2026-12-30_23-07-28 at 468.7 s.
        [Test]
        private static void NobodyIsLeftToCryOut()
        {
            const string Name = "SpiderHurt"; // the sample session is full of EnemyHurt, and any of those would answer
            foreach (var (what, hostGone, guestGone, guestHurt, left, cryAt, clean) in new[]
            {
                ("as in the run", 33d, 50d, false, "189", 0d, true),
                ("the host's stood there longer", 400d, 420d, false, "189", 0d, false),
                ("it died", 33d, 50d, false, "0", 0d, false),
                ("the copy was hurt and silent", 33d, 50d, true, "189", 0d, false),
                ("the cry was no part of that blow", 33d, 50d, false, "189", 20d, false),
            })
            {
                var s = new Session(0);
                s.Host.AddRange(Screen(0, hostGone, true, left, true));
                s.Host.Add(New(0, "est", "900", "Hurt"));
                s.Host.Add(New(cryAt, "snd", "9000", Name, "0.00", "2.55", "1", "0", "0"));
                s.Guest.AddRange(Screen(23, guestGone, false, left, true));
                if (guestHurt) s.Guest.Add(New(30, "est", "900", "Hurt"));
                // Else a recording without any sound is not judged at all.
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(-500, "snd", "8000", "MetalFootstep", "0.00", "3.09", "1", "0", "0"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                T.Check(c.Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains(Name)) != clean,
                    $"{what}: {string.Join("; ", c.Mismatches.Select(m => m.Text))}, left out: {string.Join(", ", c.Excused.Select(e => e.Rule))}");
                T.Check(c.Excused.Any(e => e.Rule == "VoiceOfOneThatWasGoneAlive") == clean, $"{what}: counted");
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // What playthrough-air 2026-12-28_10-42-22 showed and is no fault of the mod: each case as recorded, and beside it those that stay faults.
    internal static class AirRunTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static List<string> Found(Session s, params string[] kinds)
        {
            foreach (var list in new[] { s.Host, s.Guest })
            {
                var sorted = list.OrderBy(e => e.T).ToList();
                list.Clear();
                list.AddRange(sorted);
            }
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load())
                .Mismatches.Where(m => kinds.Contains(m.Kind)).Select(m => m.Text).ToList();
        }

        private static void Check(string what, bool clean, List<string> found) => T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");

        private static Ev Sound(double t, string name, string x, string y) => New(t, "snd", "900", name, x, y, "1", "0");

        // 943.5 s
        [Test]
        private static void WhereTheTestTookAWizardFromIsAPlaceOfIt()
        {
            foreach (var (what, slot, from, clean) in new[] { ("as recorded", "0", "5.00", true), ("another wizard", "1", "5.00", false), ("from somewhere else", "0", "40.00", false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "wiz" && e.Key == "0" && e.T > Session.T0 + 49600 && e.T < Session.T0 + 50000);
                    foreach (var e in side.Where(e => e.Kind == "wiz")) (e.F[0], e.F[1]) = (e.T < Session.T0 + 50000 ? "5.00" : "30.00", "5.00");
                }
                s.Guest.Add(New(49.99, "wiz", "0", "9.00", "5.00", "100", "Idle", "1"));
                s.Host.Add(New(50, "apart", "wizard", slot, "1", "9.00", from, "30.00", "5.00"));
                Check(what, clean, Found(s, "wiz").FindAll(m => m.Contains("(9.00")));
            }
        }

        // 1118.5 s
        [Test]
        private static void AShotThrownBackAsItIsMadeIsNobodys()
        {
            foreach (var (what, reflectAt, x, others, clean) in new[]
            {
                ("as recorded", 50.0, "1.00", 2, true), ("no shield", 0.0, "1.00", 2, false), ("a shield elsewhere", 50.0, "9.00", 2, false),
                ("later", 50.1, "1.00", 2, false), ("the only one of its kind", 50.0, "1.00", 0, false),
            })
            {
                var s = new Session();
                if (reflectAt > 0) foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(reflectAt, "cos", "900", "ReflectEffect", x, "2.00"));
                s.Host.Add(New(50, "prj", "900", "w0", "Fan", "1.00", "2.00"));
                s.Guest.Add(New(50.05, "prj", "900", "-", "Fan", "1.00", "2.00"));
                for (int i = 1; i <= others; i++) foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(50.05 + 0.02 * i, "prj", (900 + i).ToString(), "-", "Fan", "1.00", "2.00"));
                Check(what, clean, Found(s, "prj"));
            }
        }

        // 700.4 s
        [Test]
        private static void AShotThatEndedInAMeetingHereMayBeThrownBackThere()
        {
            foreach (var (what, whose, wentAt, negatedHere, negatedThere, clean) in new[]
            {
                ("as recorded", "w1", 50.02, true, false, true), ("a friend's shot", "w0", 50.02, true, false, false), ("it flew on", "w1", 52.0, true, false, false),
                ("it met nothing", "w1", 50.02, false, false, false), ("both met", "w1", 50.02, true, true, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(49.98, "prj", "900", whose, "Arc", "1.00", "2.00"));
                s.Host.Add(New(50, "cos", "900", "ReflectEffect", "1.00", "4.00"));
                s.Host.Add(Sound(50, "ImpactReflect", "1.00", "4.00"));
                if (negatedHere) s.Guest.Add(Sound(50.01, "ImpactNegate", "1.40", "3.50"));
                if (negatedHere) s.Host.Add(Sound(negatedThere ? 50.01 : 51, "ImpactNegate", "1.40", "3.50"));
                s.Guest.Add(New(wentAt, "went", "p900", "1.20", "3.00"));
                Check(what, clean, Found(s, "cos", "snd"));
            }
        }

        // 1124.3 s
        [Test]
        private static void OneBlowOfTheHostAnswersOneOfTheGuests()
        {
            foreach (var (what, hostHits, clean) in new[] { ("as recorded", 1, true), ("the host's landed too", 2, false) })
            {
                var s = new Session();
                for (int i = 0; i < 2; i++)
                {
                    s.Guest.Add(New(50 + 0.49 * i, "hit", "e2", "10", "0", "w0"));
                    if (i < hostHits) s.Host.Add(New(50 + 0.49 * i, "hit", "e2", "10", "0", "w0"));
                }
                s.Guest.Add(New(50.49, "cos", "900", "Flash.e2", "1.00", "2.00"));
                Check(what, clean, Found(s, "cos"));
            }
        }

        private static void Enemy(List<Ev> list, params (double At, string State)[] states)
        {
            list.RemoveAll(e => (e.Kind is "est" or "ene" or "edie" && e.Key == "2" || e.Key == "e2") && e.T > Session.T0 + 49000);
            for (double t = 49.1; t < states[^1].At; t += 0.1) list.Add(New(t, "ene", "2", "20.00", "0.00", "55", states[0].State));
            foreach (var (at, state) in states) list.Add(New(at, "est", "2", state));
            if (states[^1].State == "Dead") list.Add(New(states[^1].At + 0.002, "edie", "2"));
        }

        // 534.9 s: the host's mage died 5 ms before its lightning was due.
        [Test]
        private static void WhatADyingEnemyStillShowedOnTheGuestIsNoFault()
        {
            foreach (var (what, at, x, line, clean) in new[]
            {
                ("as recorded", 51.195, "20.00", true, true), ("the host's came as far", 51.1, "20.00", true, false), ("after its death", 51.4, "20.00", true, false),
                ("somewhere else", 51.195, "30.00", true, false), ("a far end without its line", 51.195, "20.00", false, false),
            })
            {
                var s = new Session();
                Enemy(s.Host, (49.05, "Idle"), (51, "Attack"), (51.2, "Dead"));
                Enemy(s.Guest, (49.05, "Idle"), (51, "Attack"), (51.3, "Dead"));
                if (line) s.Guest.Add(New(at, "cos", "900", "LightningLine", x, "0.00"));
                s.Guest.Add(New(at, "cos", "901", "LightningTip", "28.00", "0.00"));
                Check(what, clean, Found(s, "cos"));
            }
        }

        // 945.0 s
        [Test]
        private static void ASwingDueInALongFrameOfTheHostMayBeHeard()
        {
            foreach (var (what, frame, blowAt, after, x, clean) in new[]
            {
                ("as recorded", 204, 51.45, "Hurt", "20.00", true), ("no long frame", 0, 51.45, "Hurt", "20.00", false), ("a frame after it was due", 100, 51.45, "Hurt", "20.00", false), ("just after it was due", 150, 51.45, "Hurt", "20.00", true),
                ("it was not struck", 204, 51.45, "Chase", "20.00", false), ("struck later", 204, 51.6, "Hurt", "20.00", false), ("somebody else's", 204, 51.45, "Hurt", "30.00", false),
            })
            {
                var s = new Session();
                Enemy(s.Host, (49.05, "Idle"), (51, "Attack"), (blowAt, after), (55, "Dead"));
                Enemy(s.Guest, (49.05, "Idle"), (51.1, "Attack"), (blowAt + 0.05, after), (55.05, "Dead"));
                if (frame > 0) s.Host.Add(New(51.5, "feel", "-", "hitchMs", frame.ToString()));
                s.Guest.Add(Sound(51.44, "KnightAttack", x, "0.00")); // 51.34 on the host
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(Sound(40, "KnightAttack", "3.00", "4.00"));
                Check(what, clean, Found(s, "snd"));
            }
        }
    }
}

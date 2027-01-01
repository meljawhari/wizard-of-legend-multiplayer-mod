// One sound on the host and two beside each other on the guest: when one of them has its reason (Twice.cs).
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class TwiceTests
    {
        private static Ev New(double ms, string kind, string key, params string[] fields) => new Ev { T = Session.T0 + 50000 + (long)ms, Kind = kind, Key = key, F = fields };
        private static Ev Sound(double ms, string key, string name, string x, string y) => New(ms, "snd", key, name, x, y, "1", "0", "0", "-1.00", "1.00");

        private static Session Quiet()
        {
            var s = new Session();
            foreach (var side in new[] { s.Host, s.Guest })
                side.RemoveAll(e => e.Kind is "wst" or "pic" or "wiz" or "hit" or "dmg" or "snd" or "atk" && e.T >= Session.T0 + 48000 && e.T < Session.T0 + 53000);
            return s;
        }

        private static bool Warned(Session s, string name, string rule, bool byTheRule, string what)
        {
            s.Host.ByTime();
            s.Guest.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            T.Check(c.Excused.Any(e => e.Rule == rule) == byTheRule, $"{what}: by its own rule should be {byTheRule}");
            return c.Warnings.Any(w => w.Contains($"sound {name}: played twice"));
        }

        // relics-duel-11 2026-12-29_22-56-13, 18.3 s: both dash at each other, and the guest's own dash is cut at once.
        [Test]
        private static void TheGustOfTheOwnDashThatABlowCutIsNoSecondOne()
        {
            foreach (var (what, slot, struckHere, struckThere, dashedThere, itsOwn, clean) in new[]
            {
                ("as recorded", "1", true, true, false, true, true), ("nothing cut it here", "1", false, true, false, true, false), ("the host's was not struck", "1", true, false, false, true, false),
                ("the host's dashed too", "1", true, true, true, true, false), ("a copy's dash", "0", true, true, false, true, false), ("the sound is of no cast", "1", true, true, false, false, false),
            })
            {
                var s = Quiet();
                s.Host.Add(Sound(0, "901", "WindBlastSharp", "0.00", "-0.60"));
                s.Guest.Add(Sound(18, "902", "WindBlastSharp", "0.00", "-0.60"));
                s.Guest.Add(Sound(19, "903", "WindBlastSharp", "1.32", "-1.92"));
                s.Guest.Add(New(15, "wst", slot, "Dash", "Dash"));
                if (itsOwn) s.Guest.Add(New(16, "atk", "904", "w" + slot, "Dash", "1.32", "-1.92"));
                s.Guest.Add(New(20, "wst", slot, struckHere ? "Hurt" : "Run", "-"));
                if (dashedThere) s.Host.Add(New(-10, "wst", slot, "Dash", "Dash"));
                s.Host.Add(New(5, "wst", slot, struckThere ? "Hurt" : "Run", "-"));
                T.Check(Warned(s, "WindBlastSharp", "OneOfACastThatABlowCut", clean, what) != clean, what);
            }
        }

        // relics-duel-11 2026-12-29_22-56-13, 56.3 s: a parry in place of the stun. soak-versus-4p 2026-12-29_22-02-09, 26.4 s: both cast, and the host's was struck
        // before its sound.
        [Test]
        private static void TheSoundOfACastThatTheHostsBlowCutSoonerIsNoSecondOne()
        {
            foreach (var (what, ended, castThere, soundedThere, beside, clean) in new[]
            {
                ("a parry", "PlayerParry", false, false, true, true), ("the host's was struck before the sound", "Hurt", true, false, true, true),
                ("the host's sounded", "Hurt", true, true, true, false), ("the sound is elsewhere", "Hurt", true, false, false, false),
            })
            {
                var s = Quiet();
                foreach (int ms in new[] { -200, 200 })
                    foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(ms, "wiz", "1", beside ? "0.10" : "1.40", "0.00", "100", "Idle", "1"));
                s.Host.Add(Sound(-150, "901", "WindBlastSharp", "0.00", "0.00"));
                s.Guest.Add(Sound(-140, "902", "WindBlastSharp", "0.00", "0.00"));
                s.Guest.Add(New(-20, "wst", "1", "Dash", "Dash"));
                s.Guest.Add(Sound(20, "903", "WindBlastSharp", "0.10", "0.10"));
                s.Guest.Add(New(60, "wst", "1", ended, "-"));
                if (castThere) s.Host.Add(New(5, "wst", "1", "Dash", "Dash"));
                if (soundedThere) s.Host.Add(Sound(20, "904", "WindBlastSharp", "9.00", "9.00"));
                s.Host.Add(New(35, "wst", "1", ended, "-"));
                T.Check(Warned(s, "WindBlastSharp", "OneOfACastThatABlowCut", clean, what) != clean, what);
            }
        }

        // soak-versus-4p 2026-12-29_22-02-09, 677.0 s
        [Test]
        private static void TheSoundOfABlowThatTheHostNeverHadIsNoSecondOne()
        {
            foreach (bool onBoth in new[] { false, true })
            {
                var s = Quiet();
                s.Host.Add(Sound(0, "901", "ImpactPhysicalLight", "0.00", "0.00"));
                s.Guest.Add(Sound(10, "902", "ImpactPhysicalLight", "0.00", "0.00"));
                s.Guest.Add(Sound(200, "903", "ImpactPhysicalLight", "0.00", "0.20"));
                s.Guest.Add(New(200, "hit", "w0", "9", "0", "w1"));
                if (onBoth) s.Host.Add(New(215, "hit", "w0", "9", "0", "w1"));
                string what = onBoth ? "the host had that blow" : "as recorded";
                T.Check(Warned(s, "ImpactPhysicalLight", "OneOfABlowOfTheGuestsOnly", !onBoth, what) == onBoth, what);
            }
        }

        // relics-duel-14 2026-12-29_23-03-07, 147.1 s: 49 ms between the two blows on the host, 52 on the guest.
        [Test]
        private static void TwoBlowsWithinTheGamesSilenceAreTwoSoundsHere()
        {
            foreach (var (what, name, second, target, shown, x, other, clean) in new[]
            {
                ("as recorded", "ImpactPhysicalLight", 49, "w1", true, "0.10", "", true), ("in one picture of the host's", "ImpactPhysicalLight", 0, "w1", true, "0.10", "", true),
                ("the silence was over", "ImpactPhysicalLight", 80, "w1", true, "0.10", "", false), ("one target struck once", "ImpactPhysicalLight", 49, "", false, "0.10", "", false),
                ("the same target again", "ImpactPhysicalLight", 49, "w0", false, "0.10", "", false), ("the guest does not show that blow", "ImpactPhysicalLight", 49, "w1", false, "0.10", "", false),
                ("the other one stands elsewhere", "ImpactPhysicalLight", 49, "w1", true, "9.00", "", false), ("that blow had a sound of its own", "ImpactPhysicalLight", 49, "w1", true, "0.10", "ImpactFire", false),
                ("no sound of a blow", "WindBlastSharp", 49, "w1", true, "0.10", "", false),
            })
            {
                var s = Quiet();
                foreach (var side in new[] { s.Host, s.Guest })
                    foreach (int ms in new[] { -200, 0, 200 })
                    {
                        side.Add(New(ms, "wiz", "0", "0.00", "-6.00", "100", "Idle", "1"));
                        side.Add(New(ms, "wiz", "1", x, "-5.50", "100", "Idle", "1"));
                    }
                s.Host.Add(New(0, "hit", "w0", "25", "0", "-"));
                s.Host.Add(Sound(0, "901", name, "0.00", "-6.10"));
                if (target != "") s.Host.Add(New(second, "hit", target, "25", "0", "-"));
                if (other != "")
                {
                    s.Host.Add(Sound(second, "905", other, "0.10", "-5.45"));
                    s.Guest.Add(Sound(second + 10, "906", other, "0.10", "-5.45"));
                }
                s.Guest.Add(Sound(7, "902", name, "0.00", "-5.93"));
                s.Guest.Add(New(24, "dmg", "w0", "25", "0", "2"));
                s.Guest.Add(Sound(59, "903", name, "-0.15", "-5.45"));
                if (shown) s.Guest.Add(New(74, "dmg", "w1", "25", "0", "2"));
                T.Check(Warned(s, name, "OneOfABlowThatTheHostStruckInSilence", clean, what) != clean, what);
            }
        }

        // soak-versus-4p 2026-12-29_22-02-09, 1092.8 s: what the host struck 14 ms after the sound is no enemy, and no row says where it was.
        [Test]
        private static void WhatWasStruckInTheSilenceNeedsNoPlaceIfNoneIsOnRecord()
        {
            foreach (var (what, place, shown, clean) in new[] { ("no place on record", "", true, true), ("it was elsewhere", "9.00", true, false), ("the guest never had that blow", "", false, false) })
            {
                var s = Quiet();
                s.Host.Add(Sound(0, "901", "ImpactPhysicalLight", "0.00", "0.00"));
                s.Host.Add(New(14, "hit", "e16449", "25", "0", "-"));
                s.Guest.Add(Sound(10, "902", "ImpactPhysicalLight", "0.00", "0.00"));
                if (place != "") s.Guest.Add(New(20, "ene", "16449", place, "0.00", "100", "Idle"));
                if (shown) s.Guest.Add(New(66, "dmg", "e16449", "25", "0", "2"));
                s.Guest.Add(Sound(70, "903", "ImpactPhysicalLight", "0.20", "0.00"));
                T.Check(Warned(s, "ImpactPhysicalLight", "OneOfABlowThatTheHostStruckInSilence", clean, what) != clean, what);
            }
        }

        // rooms-earth-2 2026-12-29_22-52-42, 31.9 s: a stone burst 26 ms after another sound of that name, which was no hit.
        [Test]
        private static void WhatBurstsRightAfterAnotherSoundIsHeardHereOnly()
        {
            foreach (var (what, burst, clean) in new[] { ("as recorded", 26, true), ("the silence was over", 90, false), ("nothing burst on the host", -1, false) })
            {
                var s = Quiet();
                foreach (var side in new[] { s.Host, s.Guest })
                    foreach (int ms in new[] { -200, 0, 200 })
                        side.Add(New(ms, "wiz", "1", "1.20", "-5.90", "100", "Idle", "1"));
                s.Host.Add(Sound(0, "901", "ImpactPhysicalLight", "0.00", "-6.00"));
                s.Guest.Add(Sound(20, "902", "ImpactPhysicalLight", "0.00", "-6.00"));
                if (burst >= 0)
                {
                    s.Host.Add(New(burst, "hit", "w1", "25", "0", "-"));
                    s.Guest.Add(New(burst + 41, "dmg", "w1", "25", "0", "2"));
                }
                s.Guest.Add(Sound(burst + 67, "903", "ImpactPhysicalLight", "1.25", "-5.85"));
                T.Check(Warned(s, "ImpactPhysicalLight", "OneOfABlowThatTheHostStruckInSilence", clean, what) != clean, what);
            }
        }
    }
}

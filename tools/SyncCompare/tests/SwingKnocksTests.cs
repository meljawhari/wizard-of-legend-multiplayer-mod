// What a knight's swing touched on one screen after a hit had stopped it on the other (SwingKnocks.cs).
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class SwingKnocksTests
    {
        private static Ev New(double ms, string kind, string key, params string[] fields) => new Ev { T = Session.T0 + 50000 + (long)ms, Kind = kind, Key = key, F = fields };
        private static Ev Sound(double ms, string key, string name, string x, string y) => New(ms, "snd", key, name, x, y, "1", "0", "0", "-1.00", "1.00");

        // spells-earth+fps120 2027-01-01_02-57-30, 53.4 s
        [Test]
        private static void WhatASwingTouchedThatAHitHadStoppedOnTheOtherScreen()
        {
            foreach (var (what, swungThere, cutThere, cutHere, x, body, struck, clean) in new[]
            {
                ("as recorded", 10, 18, 58, "1.09", "", false, true), ("it did not even sound there", -1, 5, 58, "1.09", "", false, true),
                ("nothing cut it there", 10, -1, 58, "1.09", "", false, false), ("cut long after it was due", 10, 90, 130, "1.09", "", false, false), ("cut long before", 10, -70, 58, "1.09", "", false, false),
                ("nothing cut it here", 10, 18, -1, "1.09", "", false, false), ("another place", 10, 18, 58, "7.00", "", false, false), ("a wizard stands there", 10, 18, 58, "1.09", "wiz", false, false),
                ("an enemy stands there", 10, 18, 58, "1.09", "ene", false, false), ("the swing struck somebody", 10, 18, 58, "1.09", "", true, false),
            })
            foreach (bool onGuest in new[] { true, false })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                    side.RemoveAll(e => e.Kind is "snd" or "hit" or "dmg" or "atk" or "est" or "ene" or "wiz" && e.T >= Session.T0 + 47000 && e.T < Session.T0 + 54000);
                var (here, there) = onGuest ? (s.Guest, s.Host) : (s.Host, s.Guest);
                foreach (var side in new[] { here, there })
                {
                    for (int ms = -3000; ms < 4000; ms += 100)
                    {
                        side.Add(New(ms, "ene", Knight, "0.00", "0.00", "183", "Attack", "1", "AttackRight"));
                        side.Add(New(ms, "ene", Other, body == "ene" ? x : "20.00", body == "ene" ? "0.92" : "0.00", "183", "Idle", "1", "IdleRight"));
                        side.Add(New(ms, "wiz", "0", body == "wiz" ? x : "-9.00", body == "wiz" ? "0.92" : "0.00", "500", "Idle", "1"));
                    }
                    side.Add(New(-900, "est", Knight, "Attack"));
                }
                here.Add(Sound(0, "901", "KnightAttack", "0.00", "0.00"));
                here.Add(Sound(32, "902", "ImpactPhysicalLight", x, "0.92"));
                if (cutHere >= 0) here.Add(New(cutHere, "est", Knight, "Hurt"));
                if (struck) here.Add(New(33, "hit", "w0", "5", "0", "e" + Knight));
                if (swungThere >= 0) there.Add(Sound(swungThere, "903", "KnightAttack", "0.00", "0.00"));
                if (what != "nothing cut it there") there.Add(New(cutThere, "est", Knight, "Hurt"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                string where = what + (onGuest ? ", on the guest" : ", on the host");
                T.Check(c.Excused.Any(e => e.Rule == "KnockOfASwingThatAHitStopped") == clean, $"{where}: by its own rule should be {clean}");
                // A blow that only the guest has speaks for its own sounds (OfABlowOfTheGuestsOnly); the blow itself is told.
                if (!struck) T.Check(c.Mismatches.Any(m => m.Text.Contains("sound ImpactPhysicalLight")) != clean, $"{where}: clean should be {clean}");
            }
        }

        private const string Knight = "16384", Other = "16385";
    }
}

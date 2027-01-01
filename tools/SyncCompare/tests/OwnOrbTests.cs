// The own Thunder Orb bursts at one whom the host's flew past: playthrough-earth 2026-12-30_14-49-56, 650.7 s, and soak-versus-4p 2026-12-30_15-26-47, 1161.4 s.
using System;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class OwnOrbTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static Session Throw(string slot = "w1", string target = "e777", string gone = "edie", double before = 0.05, bool thrown = true, bool struck = true, string evades = "", string of = "", bool both = false)
        {
            const double At = 90;
            var s = new Session();
            string key = of == "" ? target : of;
            foreach (var screen in new[] { s.Host, s.Guest })
                if (thrown || screen == s.Guest) screen.Add(New(At - 0.01, "prj", "15", slot, "ThunderOrbProjectile", "1.00", "2.00"));
            s.Guest.Add(New(At, "atk", "20", slot, "ThunderOrbBasic", "1.33", "2.01"));
            s.Host.Add(New(At + 0.19, "atk", "20", slot, "ThunderOrbBasic", "6.10", "2.01"));
            s.Guest.Add(New(At + 0.19, "atk", "21", slot, "ThunderOrbBasic", "6.10", "2.01"));
            if (struck) s.Guest.Add(New(At, "hit", target, "7", "0", slot));
            if (both) s.Host.Add(New(At + 0.02, "hit", target, "7", "0", slot));
            if (gone == "edie") s.Host.Add(New(At - before, "edie", key[1..]));
            else if (gone != "") s.Host.Add(New(At - before, target[0] == 'e' ? "est" : "wst", key[1..], gone, "-"));
            if (evades != "")
            {
                s.Host.Add(New(At - before, "num", target, "Health.evadeStat", evades));
                s.Host.Add(New(At + 0.01, "snd", "51", "ImpactEvade", "1.40", "2.01", "1", "0", "0", "-1.00", "1.00"));
            }
            return s;
        }

        private static void Check(string what, bool clean, Session s)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == "atk").Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
        }

        [Test]
        private static void TheOwnOrbAtOneThatWasGoneOnTheHost()
        {
            Check("it had died there", true, Throw());
            Check("it was being thrown", true, Throw(gone: "Hurt"));
            Check("another wizard was", true, Throw(target: "w0", gone: "Hurt"));
            Check("it had just begun a dash", true, Throw(target: "w0", gone: "", evades: "1.00"));
            Check("nothing had happened to it", false, Throw(gone: ""));
            Check("it evaded by a roll of the dice", false, Throw(target: "w0", gone: "", evades: "0.10"));
            Check("the same while it was being thrown", false, Throw(target: "w0", gone: "Hurt", evades: "0.10"));
            Check("another one had died", false, Throw(of: "e778"));
            Check("long before", false, Throw(before: 0.6));
            Check("the host's orb threw it", false, Throw(gone: "Hurt", before: -0.02, both: true));
            Check("the host's orb killed it", false, Throw(before: -0.02, both: true));
            Check("a friend's orb", false, Throw(slot: "w2"));
            Check("the host threw none", false, Throw(thrown: false));
            Check("it struck nobody here", false, Throw(struck: false));
        }
    }
}

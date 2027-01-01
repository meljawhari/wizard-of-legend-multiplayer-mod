// The guest's own water dragon met an icicle just before its end, the host's flew past: moments-1 2026-12-30_19-02-02, 64.5 s.
using System;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class DragonCryTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static Session Cry(double word = 0.18, string x = "46.00", bool breaks = true, bool breaksThere = true, string slot = "w1", string sound = "AquaWhoosh")
        {
            const double At = 90;
            var s = new Session();
            foreach (var screen in new[] { s.Host, s.Guest }) screen.Add(New(At - 8, "atk", "942", slot, "UseAquaDragon", "50.00", "50.00"));
            s.Guest.Add(New(At, "snd", "91", sound, "45.00", "50.50", "1", "0", "0", "-1.00", "1.02"));
            s.Guest.Add(New(At, "cos", "92", "WaterHitEffect", "46.00", "50.00", "3.00", "90", "4-4-4-3", "Effect"));
            if (breaks) s.Guest.Add(New(At + 0.001, "cos", "93", "IcicleBreakEffect", "46.00", "51.00", "1.00", "90", "4-4-4-4", "Actor"));
            s.Host.Add(New(At + word, "cos", "92", "WaterHitEffect", x, "50.00", "3.00", "90", "4-4-4-3", "Effect"));
            if (breaksThere) s.Host.Add(New(At + word, "cos", "93", "IcicleBreakEffect", "46.00", "51.00", "1.00", "90", "4-4-4-4", "Actor"));
            return s;
        }

        private static void Check(string what, bool clean, Session s)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == "snd").Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
        }

        [Test]
        private static void TheCryAtAnIcicleThatTheHostsBrokeByTheWord()
        {
            Check("as recorded", true, Cry());
            Check("no icicle broke here", false, Cry(breaks: false));
            Check("none broke there", false, Cry(breaksThere: false));
            Check("another one broke there", false, Cry(x: "49.00"));
            Check("long after", false, Cry(word: 0.9));
            Check("a friend's dragon", false, Cry(slot: "w2"));
            Check("another sound", false, Cry(sound: "AquaPrison"));
        }
    }
}

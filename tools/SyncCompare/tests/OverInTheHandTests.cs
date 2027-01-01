// A Blazing Combo that met a blade in the hand on the host, and just after its throw on a guest: moments-random-versus 2026-12-30_11-42-09, 167.8 s.
using System;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class OverInTheHandTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static Session Cast(double hostOver, double thrown, double guestOver, string guestsBall = "BlazingComboProjectile", string arcana = "UseBlazingCombo")
        {
            const double At = 90;
            var s = new Session();
            s.Host.Add(New(At, "prj", "166", "w2", "BlazingComboProjectile", "26.31", "-22.15", "4-4-4-4", "Effect"));
            s.Host.Add(New(At + hostOver, "went", "p166", "25.69", "-23.02"));
            s.Guest.Add(New(At + 0.01, "prj", "162", "w2", guestsBall, "26.31", "-22.15", "4-4-4-4", "Effect"));
            s.Guest.Add(New(At + 0.01 + thrown, "atk", "595", "w2", arcana, "24.39", "-24.86"));
            s.Guest.Add(New(At + 0.01 + guestOver, "went", "p162", "25.42", "-23.41"));
            return s;
        }

        private static void Check(string what, bool clean, Session s)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == "atk").Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == "ThrownAsTheHostsWasOver") == clean, $"{what}: counted or not");
        }

        [Test]
        private static void ABallThatMetABladeInTheHandOnTheHost()
        {
            Check("thrown here, and over in the next frame", true, Cast(0.047, 0.08, 0.097));
            Check("the host's was thrown too, without an attack", false, Cast(0.12, 0.08, 0.097));
            Check("this one flew on", false, Cast(0.047, 0.08, 0.3));
            Check("an attack while it is still in the hand", false, Cast(0.047, 0.03, 0.097));
            Check("an attack long after the throw", false, Cast(0.047, 0.2, 0.21));
            Check("another ball", false, Cast(0.047, 0.08, 0.097, guestsBall: "Fireball"));
            Check("another arcana", false, Cast(0.047, 0.08, 0.097, arcana: "UseFlamePunch"));
        }
    }
}

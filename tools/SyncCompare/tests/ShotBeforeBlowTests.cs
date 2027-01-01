// ShotBeforeBlow.cs: the volley of playthrough 2026-12-30_17-44-28 at 230.3 s, and near ones that must still be told.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class ShotBeforeBlowTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // flew: the guest's last arrow; blow, heard: when the host's archer was struck and when the guest shows it; hosts: how many the host's let fly.
        private static void Case(string what, bool clean, double flew = 50.987, double blow = 50.994, double heard = 51.006, int hosts = 4, double every = 0.2, int guests = 4, string hit = "Hurt", bool hurts = false,
            string name = "FrostArcherAttack", bool struck = true, double other = 0)
        {
            var s = new Session(0);
            int id = 9000;
            void Fly(List<Ev> side, double t, int n) => side.Add(New(t, "atk", (id++).ToString(), "e900", name, Session.N(3 + 0.24 * n), "2.00", "0.97", "-0.25", "0.97", "-0.25"));
            foreach (var (side, late, end) in new[] { (s.Host, 0.0, blow), (s.Guest, 0.013, heard) })
            {
                side.Add(New(48, "esp", "900", "FrostArcher", "3.00", "2.00"));
                side.Add(New(48, "est", "900", "Idle"));
                side.Add(New(49.3 + late, "est", "900", "Attack"));
                side.Add(New(end, "est", "900", struck || side == s.Guest ? hit : "Idle"));
            }
            for (int n = 0; n < hosts; n++) Fly(s.Host, 50.795 - every * (hosts - 1 - n), n);
            for (int n = 0; n < guests; n++) Fly(s.Guest, 50.789 - every * (guests - 1 - n), n);
            Fly(s.Guest, flew, guests);
            // Another archer: its first arrow with this one's last, its second 'other' seconds later, on both screens.
            if (other > 0)
                foreach (var (side, late) in new[] { (s.Host, 0.0), (s.Guest, 0.005) })
                {
                    side.Add(New(48, "esp", "901", "FrostArcher", "6.00", "2.00"));
                    side.Add(New(48, "est", "901", "Idle"));
                    side.Add(New(49.3 + late, "est", "901", "Attack"));
                    foreach (double t in new[] { 50.795, 50.795 + other }) side.Add(New(t + late, "atk", (id++).ToString(), "e901", name, "6.24", "2.00", "0.97", "-0.25", "0.97", "-0.25"));
                }
            if (hurts) s.Guest.Add(New(flew + 0.016, "dmg", "w0", "12", "0", "0"));
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == "atk" && m.Text.Contains("on the host not within")).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == "ShotBeforeTheBlow") == clean, $"{what}: by that rule, of {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
        }

        [Test]
        private static void AnArrowThatFlewBeforeTheHostsArcherWasStruck()
        {
            Case("as in the run", true);
            Case("struck dead", true, hit: "Dead");
            Case("frozen", true, hit: "Frozen");
            Case("the second arrow", true, hosts: 1, guests: 1);
            Case("in slow motion, and another archer shows when it was due (moments-random-fight 2026-12-29_18-33-54, 130.4 s)", true, flew: 51.614, blow: 51.639, heard: 51.649, hosts: 1, guests: 1, other: 0.846);
        }

        [Test]
        private static void OtherArrowsOfTheGuestAloneAreTold()
        {
            Case("the host's was not due for a tenth of a second", false, flew: 50.887, blow: 50.894, heard: 50.906);
            Case("it flew long before the blow", false, flew: 50.93);
            Case("nobody struck the host's: it left the attack by itself", false, struck: false);
            Case("two more than the host's", false, hosts: 3);
            Case("it hurt a wizard", false, hurts: true);
            Case("the second arrow, and the host's was not due for a tenth of a second", false, flew: 50.887, blow: 50.894, heard: 50.906, hosts: 1, guests: 1);
            Case("in slow motion, but three frames before the blow", false, flew: 51.589, blow: 51.639, heard: 51.649, hosts: 1, guests: 1, other: 0.846);
            Case("0.85 s after the first, and no other archer", false, flew: 51.614, blow: 51.639, heard: 51.649, hosts: 1, guests: 1);
            Case("0.85 s after the first, and the other archer's came a tenth of a second later", false, flew: 51.614, blow: 51.639, heard: 51.649, hosts: 1, guests: 1, other: 0.946);
            Case("the first arrow: the host's had let none fly", false, hosts: 0, guests: 0);
        }
    }
}

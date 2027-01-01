// LastBlowBeforeTheDeath.cs: playthrough-earth 2026-12-30_17-08-13 at 685.6 s, and near ones that must still be told.
using System;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class LastBlowBeforeTheDeathTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static void Case(string what, bool clean, double died = 50.609, double heard = 50.627, double health = 50.628, string picture = "PBAoEUp", string x = "3.10")
        {
            var s = new Session(0);
            foreach (var (side, dead, gone) in new[] { (s.Host, died, died + 0.004), (s.Guest, heard, health) })
            {
                side.RemoveAll(e => e.Kind == "wiz" && e.Key == "0" && e.T > Session.T0 + 49900 && e.T < Session.T0 + 50900);
                side.Add(New(48, "esp", "900", "Knight", x, "2.00"));
                side.Add(New(48, "est", "900", "Idle"));
                side.Add(New(50.5, "ene", "900", x, "2.00", "20", "Idle", "1", "Idle"));
                side.Add(New(50.0, "wiz", "0", "3.00", "1.00", "100", "UseBlazingBlitz", "0", "BackhandUp"));
                side.Add(New(50.543, "wiz", "0", "3.00", "1.00", "100", "UseBlazingBlitz", "0", side == s.Host ? picture : "PBAoEUp"));
                side.Add(New(dead, "est", "900", "Dead"));
                side.Add(New(gone, "hp", "e900", "0"));
            }
            s.Guest.Add(New(50.624, "atk", "9001", "w0", "UseBlazingBlitz", "3.00", "1.90"));
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == "atk" && m.Text.Contains("on the host not within")).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == "LastBlowBeforeTheDeath") == clean, $"{what}: by that rule, of {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
        }

        [Test]
        private static void TheNewsOfTheDeathWasOnItsWay() => Case("as in the run", true);

        [Test]
        private static void OtherLastBlowsOfTheGuestAloneAreTold()
        {
            Case("the host's had not gone to its last blow", false, picture: "BackhandUp");
            Case("the guest had heard of the death", false, heard: 50.615, health: 50.615);
            Case("the guest knew that no health was left", false, health: 50.612);
            Case("the host's target died only later", false, died: 50.626, heard: 50.640, health: 50.640);
            Case("the news took too long", false, died: 50.36);
            Case("another enemy, elsewhere", false, x: "9.00");
        }
    }
}

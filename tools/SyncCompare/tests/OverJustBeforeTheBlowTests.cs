using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class OverJustBeforeTheBlowTests
    {
        // versus-match 2027-01-01_08-05-36, 272.0 s, the player's own wizard, as recorded.
        [Test]
        private static void TheOwnCastWasOverJustBeforeTheBlow()
        {
            const string Cast = "AirSpinBasic";
            foreach (var (what, own, hosts, over, blow, counted, clean) in new[]
            {
                ("as it was", true, -493, -53, -2, true, true),
                ("a friend's copy", false, -493, -53, -2, false, false),
                ("the host's began later than a press takes", true, -410, -53, -2, false, false),
                // The walk fits these two together, and there an older rule (CutOffByABlow) knows them: this one must not.
                ("the host's was due to end well before the blow", true, -530, -53, -2, false, true),
                ("it stood longer than it was ahead", true, -493, -90, -2, false, true),
            })
            {
                var s = new Session { TripMs = 7 };
                string slot = own ? "1" : "0";
                long t = Session.T0 + 50000;
                void Put(List<Ev> side, params (int At, string State)[] all)
                {
                    side.RemoveAll(e => (e.Kind == "wst" && e.Key == slot || e.Kind == "pic" && e.Key == "w" + slot) && e.T >= t - 1000 && e.T < t + 2500);
                    side.AddRange(all.Select(x => new Ev { T = t + x.At, Kind = "wst", Key = slot, F = new[] { x.State, x.State == Cast ? Cast : "-" } }));
                }
                Put(s.Host, (-900, "Idle"), (hosts, Cast), (-13, "Hurt"), (37, "Idle"));
                Put(s.Guest, (-900, "Idle"), (-533, Cast), (over, "Idle"), (blow, "Hurt"), (47, "Idle"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text).ToList();
                T.Check(c.Excused.Any(e => e.Rule == "OverJustBeforeTheBlow") == counted, $"{what}: counted, of {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }
    }
}

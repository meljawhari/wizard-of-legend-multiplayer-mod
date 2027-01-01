using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class RunLostBeforeABlowTests
    {
        // versus-match 2027-01-01_08-54-58, 311.6 s, the player's own wizard, as recorded: it ran for 66 ms in a frame of 82 ms of the host, and stood for 51 ms until the blow.
        [Test]
        private static void ARunInAFrameOfTheHostAndAStandBeforeTheBlow()
        {
            foreach (var (what, frame, ends, ran, clean) in new[]
            {
                ("as it was", 82, 4, -87, true),
                ("no long frame", 0, 4, -87, false),
                ("one long before", 82, -300, -87, false),
            })
            {
                var s = new Session { TripMs = 7 };
                long t = Session.T0 + 50000;
                void Put(List<Ev> side, params (int At, string State)[] all)
                {
                    side.RemoveAll(e => (e.Kind == "wst" && e.Key == "1" || e.Kind == "pic" && e.Key == "w1") && e.T >= t - 1000 && e.T < t + 2500);
                    side.AddRange(all.Select(x => new Ev { T = t + x.At, Kind = "wst", Key = "1", F = new[] { x.State, x.State.StartsWith("Use") || x.State.EndsWith("Basic") ? x.State : "-" } }));
                }
                Put(s.Host, (-577, "ShockTouchBasic"), (-96, "Idle"), (19, "Hurt"), (69, "Idle"), (251, "UseEarthAxe"), (350, "Hurt"), (402, "Idle"));
                Put(s.Guest, (-617, "ShockTouchBasic"), (-137, "Idle"), (ran, "Run"), (-21, "Idle"), (30, "Hurt"), (79, "Idle"), (211, "UseEarthAxe"), (345, "Hurt"), (394, "Idle"));
                if (frame > 0) s.Host.Add(new Ev { T = t + ends, Kind = "feel", Key = "-", F = new[] { "hitchMs", Session.N(frame) } });
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load()).Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }
    }
}

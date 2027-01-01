using System;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class SwingInTheHostsFrameTests
    {
        // versus-match 2027-01-01_08-05-36, 234.8 s, slot 1 on the host and on a friend's screen, as recorded.
        [Test]
        private static void ASwingDueInALongFrameThatABlowEnded()
        {
            const string Swing = "ShockTouchBasic";
            foreach (var (what, frame, ends, second, name, hostsBlow, blow, clean) in new[]
            {
                ("as it was", 161, 115, -19, Swing, 106, 116, true),
                ("the frame was over as the game wrote that blow", 152, 105, -19, Swing, 106, 116, true),
                ("no long frame", 0, 115, -19, Swing, 106, 116, false),
                ("the frame began after the swing was due", 110, 115, -19, Swing, 106, 116, false),
                ("the frame was over long before the blow", 161, 60, -19, Swing, 106, 116, false),
                ("another arcana", 161, 115, -19, "AirSpinBasic", 106, 116, false),
                ("no blow on the host", 161, 115, -19, Swing, -1, 116, false),
                ("no blow here", 161, 115, -19, Swing, 106, -1, false),
            })
            {
                var s = new Session { TripMs = 7 };
                long t = Session.T0 + 50000;
                void Put(System.Collections.Generic.List<Ev> side, params (int At, string State)[] all)
                {
                    side.RemoveAll(e => (e.Kind == "wst" && e.Key == "0" || e.Kind == "pic" && e.Key == "w0") && e.T >= t - 1000 && e.T < t + 2500);
                    side.AddRange(all.Where(x => x.State != "").Select(x => new Ev { T = t + x.At, Kind = "wst", Key = "0", F = new[] { x.State, x.State.EndsWith("Basic") ? x.State : "-" } }));
                }
                Put(s.Host, (-273, "Hurt"), (-223, "Idle"), (-124, Swing), (hostsBlow, hostsBlow < 0 ? "" : "Hurt"), (167, "Idle"));
                Put(s.Guest, (-268, "Hurt"), (-216, "Idle"), (-118, Swing), (second, name), (blow, blow < 0 ? "" : "Hurt"), (175, "Idle"));
                if (frame > 0) s.Host.Add(new Ev { T = t + ends, Kind = "feel", Key = "-", F = new[] { "hitchMs", Session.N(frame) } });
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load()).Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }
    }
}

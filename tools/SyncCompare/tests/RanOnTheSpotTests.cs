using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class RanOnTheSpotTests
    {
        // versus-match 2027-01-01_08-05-36, 222.4 to 223.6 s, slot 1 on the host and on a friend's screen, as recorded.
        private static readonly (int At, string State)[] Host = { (-221, "Run"), (-6, "Hurt"), (27, "Idle"), (44, "Run"), (591, "Hurt"), (624, "Idle"), (1187, "Hurt"), (1236, "Idle") };
        private static readonly (int At, string State)[] Friend = { (-224, "Run"), (-8, "Hurt"), (25, "Idle"), (41, "Run"), (589, "Hurt"), (622, "Idle"), (637, "Run"), (671, "Idle"), (1185, "Hurt"), (1234, "Idle") };

        private static List<string> Rows((int At, string State)[] host, (int At, string State)[] friend, string slot, double step)
        {
            var s = new Session { TripMs = 7 };
            long t = Session.T0 + 50000;
            foreach (var (side, all) in new[] { (s.Host, host), (s.Guest, friend) })
            {
                side.RemoveAll(e => (e.Kind == "wst" && e.Key == slot || e.Kind == "pic" && e.Key == "w" + slot) && e.T >= t - 500 && e.T < t + 2500);
                side.AddRange(all.Select(x => new Ev { T = t + x.At, Kind = "wst", Key = slot, F = new[] { x.State, "-" } }));
                // Where it stands after that stun, every 16 ms.
                side.RemoveAll(e => e.Kind == "wiz" && e.Key == slot && e.T >= t + 560 && e.T < t + 760);
                for (int ms = 560; ms < 760; ms += 16)
                    side.Add(new Ev { T = t + ms, Kind = "wiz", Key = slot, F = new[] { Session.N(5 + (side == s.Guest && ms > 640 ? step : 0)), "5.00", "100", "Idle", "1" } });
                side.ByTime();
            }
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load()).Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text).ToList();
        }

        [Test]
        private static void ARunOnTheSpotAfterALightStunIsNoFlicker()
        {
            (int, string)[] With(params (int At, string State)[] more) => Friend.Concat(more).OrderBy(x => x.At).ToArray();
            (int, string)[] Without(params int[] at) => Friend.Where(x => !at.Contains(x.At)).ToArray();
            const string Flickered = "flickered";
            foreach (var (what, host, friend, slot, step, clean) in new[]
            {
                ("as it was", Host, Friend, "0", 0.0, true),
                ("it went a step", Host, Friend, "0", 0.3, false),
                ("twice", Host, With((686, "Run"), (702, "Idle")), "0", 0.0, false),
                ("the stun before it was the friend's screen's alone", Host.Where(x => x.At != 591 && x.At != 624).Append((624, "Idle")).OrderBy(x => x.Item1).ToArray(), Friend, "0", 0.0, false),
                ("no run", Host, Without(637, 671), "0", 0.0, true),
                ("the player's own screen", Host, Friend, "1", 0.0, false),
            })
            {
                var found = Rows(host, friend, slot, step);
                T.Check(!found.Exists(m => clean || m.Contains(Flickered)) == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }
    }
}

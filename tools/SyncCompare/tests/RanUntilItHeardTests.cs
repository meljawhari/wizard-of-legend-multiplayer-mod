using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class RanUntilItHeardTests
    {
        // versus-match 2027-01-01_19-03-43, 173.4 to 174.3 s, slot 0 on the host and on client3, as recorded. 0 = the end of the stun.
        private static readonly (int At, string State)[] Host = { (-448, "Run"), (-365, "Idle"), (-315, "Hurt"), (-215, "Hurt"), (0, "Idle"), (33, "UseEarthAxe"), (82, "Hurt"), (182, "Hurt"), (392, "Idle") };
        private static readonly (int At, string State)[] Friend =
            { (-434, "Run"), (-365, "Idle"), (-313, "Hurt"), (-215, "Hurt"), (0, "Idle"), (15, "Run"), (32, "Idle"), (49, "UseEarthAxe"), (83, "Hurt"), (183, "Hurt"), (397, "Idle") };
        private static readonly (int At, string X, string Seq)[] HostStick = { (-15, "0.41", "9672"), (1, "0.92", "9673"), (19, "0.00", "9674") };
        private static readonly (int At, string X, string Seq)[] FriendStick = { (-16, "0.41", "9672"), (1, "0.92", "9673"), (17, "0.00", "9674") };

        private static Comparer Judge((int At, string State)[] host, (int At, string State)[] friend, (int At, string X, string Seq)[] hostStick, (int At, string X, string Seq)[] friendStick, string slot)
        {
            var s = new Session { TripMs = 7 };
            long t = Session.T0 + 50000;
            foreach (var (side, all, sticks) in new[] { (s.Host, host, hostStick), (s.Guest, friend, friendStick) })
            {
                side.RemoveAll(e => (e.Kind is "wst" or "stick" && e.Key == slot || e.Kind == "pic" && e.Key == "w" + slot) && e.T >= t - 1000 && e.T < t + 2000);
                side.AddRange(all.Select(x => new Ev { T = t + x.At, Kind = "wst", Key = slot, F = new[] { x.State, x.State.StartsWith("Use") ? x.State : "-" } }));
                side.AddRange(sticks.Select(x => new Ev { T = t + x.At, Kind = "stick", Key = slot, F = new[] { x.X, "0.00", x.Seq } }));
                // It slides on from the blow, so it is not on one spot (RanOnTheSpot does not answer for it).
                side.RemoveAll(e => e.Kind == "wiz" && e.Key == slot && e.T >= t - 30 && e.T < t + 170);
                for (int ms = -30; ms < 170; ms += 16)
                    side.Add(new Ev { T = t + ms, Kind = "wiz", Key = slot, F = new[] { Session.N(5 - 0.004 * ms), "5.00", "100", "Idle", "1" } });
                side.ByTime();
            }
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
        }

        [Test]
        private static void OnePictureOfRunUntilTheReleaseIsHereIsNoFlicker()
        {
            (int, string)[] Friends(params (int At, string State)[] more) => Friend.Where(x => x.At is not (15 or 32)).Concat(more).OrderBy(x => x.At).ToArray();
            (int, string, string)[] Sticks((int, string, string)[] of, params (int, string, string)[] last) => of.Take(2).Concat(last).ToArray();
            var frozen = Host.Select(x => x.At == -215 ? (x.At, "Frozen") : x).ToArray();
            foreach (var (what, host, friend, hostStick, friendStick, slot, clean) in new[]
            {
                ("as it was", Host, Friend, HostStick, FriendStick, "0", true),
                ("out of the ice", frozen, Friend.Select(x => x.At == -215 ? (x.At, "Frozen") : x).ToArray(), HostStick, FriendStick, "0", true),
                ("the release was here before it ran", Host, Friend, HostStick, Sticks(FriendStick, (9, "0.00", "9674")), "0", false),
                ("no release on the friend's screen", Host, Friend, HostStick, Sticks(FriendStick), "0", false),
                ("it stopped at another input", Host, Friend, HostStick, Sticks(FriendStick, (17, "0.00", "9670")), "0", false),
                ("the host's stick was out long after the stun", Host, Friend, Sticks(HostStick, (150, "0.00", "9674")), FriendStick, "0", false),
                ("the host's was in no stun", Host.Where(x => x.At is not (-315 or -215)).ToArray(), Friend, HostStick, FriendStick, "0", false),
                ("twice", Host, Friends((15, "Run"), (26, "Idle"), (32, "Run"), (41, "Idle")), HostStick, FriendStick, "0", false),
                ("the player's own screen", Host, Friend, HostStick, FriendStick, "1", false),
            })
            {
                var c = Judge(host, friend, hostStick, friendStick, slot);
                var found = c.Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text).ToList();
                T.Check((found.Count == 0) == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                T.Check(!clean || c.Excused.Any(e => e.Rule == "RanUntilItHeard"), $"{what}: clean without the rule");
            }
        }

        // The rule answers for no more than a glimpse: a run that could be seen is asked about by itself.
        [Test]
        private static void ALongerRunIsNotLeftOut()
        {
            var friend = Friend.Where(x => x.At is not (32 or 49)).Concat(new[] { (70, "Idle") }).OrderBy(x => x.Item1).ToArray();
            var c = Judge(Host, friend, HostStick, new[] { FriendStick[0], FriendStick[1], (60, "0.00", "9674") }, "0");
            T.Check(!c.Excused.Any(e => e.Rule == "RanUntilItHeard"), "a run of 55 ms was left out");
        }
    }
}

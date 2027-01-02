using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // A glimpse that a rule takes out of the count of its own screen is still what that screen showed, when the other one's glimpses are counted (O1341).
    internal static class WitnessTests
    {
        private static void Steps(List<Ev> side, int late, (int At, string State)[] states)
        {
            long t = Session.T0 + 50000;
            side.RemoveAll(e => e.Kind == "wst" && e.Key == "0" && e.T >= t - 1000 && e.T < t + 2000);
            side.AddRange(states.Select(x => new Ev { T = t + x.At + late, Kind = "wst", Key = "0", F = new[] { x.State, "-" } }));
        }

        private static List<string> Rows((int At, string State)[] host, (int At, string State)[] guest, int hostStood = 0)
        {
            var s = new Session { TripMs = 7 };
            Steps(s.Host, 0, host);
            Steps(s.Guest, 5, guest);
            if (hostStood > 0) s.Host.Add(new Ev { T = Session.T0 + 50400, Kind = "feel", Key = "-", F = new[] { "hitchMs", Session.N(hostStood) } });
            s.Host.ByTime();
            s.Guest.ByTime();
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load())
                .Mismatches.Where(m => m.Kind == "wst" && m.Text.Contains("flickered")).Select(m => m.Text).ToList();
        }

        // versus-match-air 2027-01-02_14-03-42, 150.9 s, as the host recorded it: Idle 15 ms, Run 17 ms, Idle 33 ms, then the cast.
        private static readonly (int At, string State)[] Cast = { (-217, "Hurt"), (0, "Idle"), (15, "Run"), (32, "Idle"), (65, "UseEarthAxe"), (98, "Hurt"), (900, "Idle") };
        private static readonly (int At, string State)[] Twice = { (-217, "Hurt"), (0, "Idle"), (13, "Run"), (26, "Idle"), (39, "Run"), (52, "Idle"), (65, "UseEarthAxe"), (98, "Hurt"), (900, "Idle") };
        private static readonly (int At, string State)[] Stood = { (-217, "Hurt"), (0, "Idle"), (65, "UseEarthAxe"), (98, "Hurt"), (900, "Idle") };

        [Test]
        private static void TheSameShortStepsBeforeACastAreNoFlickerOfTheGuest()
        {
            var found = Rows(Cast, Cast);
            T.Check(found.Count == 0, $"as recorded: {string.Join(" | ", found)}");
            found = Rows(Stood, Twice);
            T.Check(found.Any(x => x.Contains("guest flickered")), $"only the guest's ran: {string.Join(" | ", found)}");
        }

        // The other way round: the guest's glimpses are left out of its count, here as ones that lay within a long frame of the host.
        private static readonly (int At, string State)[] Quick = { (-217, "Hurt"), (0, "Idle"), (15, "Run"), (32, "Idle"), (47, "Run"), (64, "Idle"), (80, "Hurt"), (900, "Idle") };
        private static readonly (int At, string State)[] Still = { (-217, "Hurt"), (0, "Idle"), (80, "Hurt"), (900, "Idle") };

        [Test]
        private static void TheSameShortStepsAreNoFlickerOfTheHost()
        {
            var found = Rows(Quick, Quick, hostStood: 500);
            T.Check(found.Count == 0, $"both alike: {string.Join(" | ", found)}");
            found = Rows(Quick, Still, hostStood: 500);
            T.Check(found.Any(x => x.Contains("host flickered")), $"only the host's ran: {string.Join(" | ", found)}");
        }
    }
}

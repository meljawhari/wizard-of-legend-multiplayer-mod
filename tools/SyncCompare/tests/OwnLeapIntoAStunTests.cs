using System;
using System.Linq;

namespace SyncCompare.Tests
{
    // The own leap that began just before the word of a blow (OwnLeapIntoAStun.cs), and beside it those that stay faults.
    internal static class OwnLeapIntoAStunTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // moments-random-versus 2027-01-02_11-02-09, 335.6 s
        [Test]
        private static void AnOwnLeapBeginsAsTheWordOfTheBlowComes()
        {
            foreach (var (what, hostHit, leaps, hit, ended, name, hostCasts, clean) in new[]
            {
                ("as recorded", 50.599, 50.601, 50.603, "Hurt", "Player1", false, true),
                ("the host's was never struck", 0, 50.601, 50.603, "Hurt", "Player1", false, false),
                ("it was not struck here", 50.599, 50.601, 50.603, "Idle", "Player1", false, false),
                ("the host's was struck long after the press", 50.900, 50.601, 50.903, "Hurt", "Player1", false, false),
                ("a leap in the middle of the cast", 50.599, 50.401, 50.603, "Hurt", "Player1", false, false),
                ("the host's made that cast, and no leap", 50.599, 50.601, 50.603, "Hurt", "Player1", true, false),
                ("a friend's leap", 50.599, 50.601, 50.603, "Hurt", "Player2", false, false),
            })
            {
                var s = new Session(1) { TripMs = 20 };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T >= Session.T0 + 49000 && e.T <= Session.T0 + 53000);
                    side.Add(New(49, "wst", "1", "Idle", "-"));
                    side.Add(New(51.5, "wst", "1", "Idle", "-"));
                }
                if (hostCasts) s.Host.Add(New(50.580, "wst", "1", "UseWindSlam", "UseWindSlam"));
                if (hostHit > 0) s.Host.Add(New(hostHit, "wst", "1", "Hurt", "-"));
                s.Guest.Add(New(50.601, "wst", "1", "UseWindSlam", "UseWindSlam"));
                s.Guest.Add(New(leaps, "atk", "2022", "-", name, "24.00", "-23.00"));
                s.Guest.Add(New(hit, "wst", "1", ended, "-"));
                foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "atk").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                T.Check(c.Excused.Any(e => e.Rule == "OwnLeapIntoAStun") == clean, $"{what}: counted");
            }
        }
    }
}

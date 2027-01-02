using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class RunWithItsStandTests
    {
        // spells-versus-fire-guest at 120 pictures, 2027-01-02_08-07-12, 185.4 s, the host's wizard, as recorded: it ran for 45 ms, all of it in a frame of 127 ms of the guest.
        [Test]
        private static void AShortRunInOneFrameOfTheGuestGoesWithTheStandAfterIt()
        {
            foreach (var (what, frame, ends, ran, copyRan, clean) in new[]
            {
                ("as it was", 127, 55, 45, 0, true),
                ("longer than a glimpse, without a long frame", 0, 55, 66, 0, false),
                ("longer than a glimpse, the frame was over before the copy stood", 127, -300, 66, 0, false),
                ("longer than a glimpse, the frame began after the copy had stood", 127, 2000, 66, 0, false),
                ("longer than the frame", 127, 55, 190, 0, false),
                ("the copy ran for long after the frame", 127, 55, 45, 300, false),
            })
            {
                var found = Play(hostRuns: true, frame, ends, ran, copyRan);
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // The other way round: the guest's own wizard, and the long frame is the host's.
        [Test]
        private static void TheSameOfTheGuestsOwnInOneFrameOfTheHost()
        {
            foreach (var (what, frame, ends, ran, clean) in new[] { ("in one frame", 127, 55, 45, true), ("no long frame", 0, 55, 66, false), ("one that was over before it stood", 127, -300, 66, false) })
            {
                var found = Play(hostRuns: false, frame, ends, ran, 0);
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // ran: how long it ran on the one screen. The other game had a frame of so many ms, which ended so long after the run began.
        // copyRan: how long the other one ran after that frame.
        private static List<string> Play(bool hostRuns, int frame, int ends, int ran, int copyRan)
        {
            var s = new Session { TripMs = 7 };
            long t = Session.T0 + 50000;
            string key = hostRuns ? "0" : "1";
            List<Ev> runs = hostRuns ? s.Host : s.Guest, stands = hostRuns ? s.Guest : s.Host;
            void Put(List<Ev> side, params (int At, string State)[] all)
            {
                side.RemoveAll(e => (e.Kind == "wst" && e.Key == key || e.Kind == "pic" && e.Key == "w" + key) && e.T >= t - 1000 && e.T < t + 2700);
                side.AddRange(all.Select(x => new Ev { T = t + x.At, Kind = "wst", Key = key, F = new[] { x.State, "-" } }));
            }
            Put(runs, (-890, "Hurt"), (-744, "Hurt"), (-534, "Hurt"), (-205, "Idle"), (0, "Run"), (ran, "Idle"), (1624, "Hurt"), (1712, "Hurt"), (1786, "Hurt"), (1938, "Hurt"), (2202, "Idle"));
            Put(stands, (-892, "Hurt"), (-744, "Hurt"), (-535, "Hurt"), (-198, "Idle"), (1623, "Hurt"), (1718, "Hurt"), (1792, "Hurt"), (1937, "Hurt"), (2206, "Idle"));
            if (copyRan > 0)
                foreach (var (at, state) in new[] { (ends + 5, "Run"), (ends + 5 + copyRan, "Idle") })
                    stands.Add(new Ev { T = t + at, Kind = "wst", Key = key, F = new[] { state, "-" } });
            if (frame > 0) stands.Add(new Ev { T = t + ends, Kind = "feel", Key = "-", F = new[] { "hitchMs", Session.N(frame) } });
            s.Host.ByTime();
            s.Guest.ByTime();
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load()).Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text).ToList();
        }
    }
}

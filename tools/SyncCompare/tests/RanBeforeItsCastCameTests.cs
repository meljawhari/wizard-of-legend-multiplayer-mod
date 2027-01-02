using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class RanBeforeItsCastCameTests
    {
        // clear-view-versus-who 2027-01-02_07-12-43, 19.9 to 20.7 s, slot 0 on the host and on client2. 0 = the end of the stun; the copy's cast is a millisecond later than written, as the common clock has it.
        private static readonly (int At, string State)[] Host = { (-347, "Hurt"), (-331, "Hurt"), (0, "Idle"), (17, "UseFlameSeekers"), (415, "Run"), (900, "Idle") };
        private static readonly (int At, string State)[] Friend = { (-348, "Hurt"), (-332, "Hurt"), (0, "Idle"), (15, "Run"), (65, "UseFlameSeekers"), (464, "Run"), (950, "Idle") };
        private static readonly (int At, string X)[] Stick = { (-12, "-0.95"), (0, "-0.94"), (34, "0.00"), (400, "-0.15") };

        private static (int At, string State)[] With((int At, string State)[] of, params (int From, int To, string State)[] changes) =>
            of.Select(x => changes.Where(c => c.From == x.At).Select(c => (c.To, c.State)).DefaultIfEmpty(x).First()).ToArray();

        private static Comparer Judge((int At, string State)[] host, (int At, string State)[] friend, (int At, string X)[] stick, string slot)
        {
            var s = new Session { TripMs = 14 };
            long t = Session.T0 + 50000;
            foreach (var (side, all) in new[] { (s.Host, host), (s.Guest, friend) })
            {
                side.RemoveAll(e => (e.Kind is "wst" or "stick" && e.Key == slot || e.Kind == "pic" && e.Key == "w" + slot) && e.T >= t - 1000 && e.T < t + 2000);
                side.AddRange(all.Select(x => new Ev { T = t + x.At, Kind = "wst", Key = slot, F = new[] { x.State, x.State.StartsWith("Use") ? x.State : "-" } }));
                side.AddRange(stick.Select((x, n) => new Ev { T = t + x.At, Kind = "stick", Key = slot, F = new[] { x.X, "0.00", (574 + n).ToString() } }));
                side.ByTime();
            }
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
        }

        [Test]
        private static void ACopyMayRunAfterAStunUntilTheCastIsThere()
        {
            var ice = With(Host, (-331, -331, "Frozen"));
            foreach (var (what, host, friend, stick, slot, clean) in new[]
            {
                ("as it was", Host, Friend, Stick, "0", true),
                ("out of the ice", ice, With(Friend, (-332, -332, "Frozen")), Stick, "0", true),
                ("as late as it may be", Host, With(Friend, (65, 83, "UseFlameSeekers")), Stick, "0", true),
                ("later than that", Host, With(Friend, (65, 86, "UseFlameSeekers")), Stick, "0", false),
                ("it ran for longer than the cast was late", Host, With(Friend, (0, -17, "Idle"), (15, -16, "Run"), (65, 45, "UseFlameSeekers")), Stick, "0", false),
                ("another cast", Host, With(Friend, (65, 65, "UseFireMinion")), Stick, "0", false),
                ("the host's stood for longer", With(Host, (17, 60, "UseFlameSeekers")), With(Friend, (65, 108, "UseFlameSeekers")), Stick, "0", false),
                ("the copy got up long before the host's", With(Host, (0, 40, "Idle"), (17, 57, "UseFlameSeekers")), With(Friend, (65, 100, "UseFlameSeekers")), Stick, "0", false),
                ("the stick was at rest", Host, Friend, new[] { (-12, "-0.95"), (0, "0.00"), (400, "-0.15") }, "0", false),
                ("the player's own screen", Host, Friend, Stick, "1", false),
            })
            {
                var c = Judge(host, friend, stick, slot);
                var found = c.Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text).ToList();
                T.Check((found.Count == 0) == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                T.Check(clean == c.Excused.Any(e => e.Rule == "RanBeforeItsCastCame"), $"{what}: the rule answered {(clean ? "not" : "all the same")}");
            }
        }
    }
}

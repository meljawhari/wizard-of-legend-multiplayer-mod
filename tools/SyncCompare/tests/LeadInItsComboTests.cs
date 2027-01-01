using System.Linq;
using static SyncCompare.Tests.Session;

namespace SyncCompare.Tests
{
    internal static class LeadInItsComboTests
    {
        private static Ev New(int ms, string kind, string key, params string[] f) => new() { T = T0 + 90000 + ms, Kind = kind, Key = key, F = f };

        // versus-match 2026-12-31_03-21-30, 21.3 to 21.9 s, slot 2 on client3: the host's wizard began the combo as a frame of 58 ms was over, 86 ms after the player's.
        [Test]
        private static void StrokesThatAFrameOfTheHostLeftNoTimeFor()
        {
            (int At, string What)[] Run(int blow, params int[] strokes) =>
                strokes.Select(at => (at, "ShockTouchBasic")).Concat(new[] { (-7, "Run"), (blow, "Hurt"), (blow + 267, "Idle") }).OrderBy(x => x.Item1).ToArray();
            var hosts = Run(672, 458, 559);
            var guests = Run(703, 372, 477, 577, 676);
            // versus-match 2026-12-31_04-23-59, 227.4 s, slot 1: a frame of 110 ms between the host's first two strokes. What its player saw, and what a friend did.
            var hung = Run(896, 620, 814);
            var own = Run(935, 580, 679, 779, 878);
            var friends = Run(900, 620, 719, 819);
            foreach (string slot in new[] { "1", "2" }) // the guest's own wizard, and a friend's copy
                foreach (var (what, there, here, frame, over, clean) in new[]
                {
                    ("as in the run", hosts, guests, 58.28, 458, true),
                    ("the host had no long frame", hosts, guests, 0, 0, false),
                    ("the long frame was over before the press", hosts, guests, 58.28, 360, false),
                    ("the host had time for the third", Run(772, 458, 559), Run(803, 372, 477, 577, 676), 58.28, 458, false),
                    ("no blow ended it", hosts.Where(x => x.What != "Hurt").ToArray(), guests.Where(x => x.What != "Hurt").ToArray(), 58.28, 458, false),
                    ("the blow is the guest's alone", hosts.Where(x => x.What != "Hurt").ToArray(), guests, 58.28, 458, false),
                    ("the host never struck", Run(672), guests, 58.28, 458, false),
                    ("the host began much later than its frame explains", Run(872, 658, 759), Run(903, 372, 477, 577, 676, 777), 58.28, 458, false),
                    ("a long frame within the combo, a friend's screen", hung, friends, 109.91, 820, true),
                    ("a long frame within the combo, the player's screen", hung, own, 109.91, 820, true),
                    ("a friend's screen, 194 ms apart, and no long frame", hung, friends, 0, 0, false),
                    ("a friend's screen, 194 ms apart, the long frame was before the combo", hung, friends, 109.91, 600, false),
                    ("194 ms apart, and no long frame", hung, own, 0, 0, false),
                    ("194 ms apart, the long frame was before the combo", hung, own, 109.91, 600, false),
                    ("194 ms apart, the long frame came after the second", hung, own, 60, 880, false),
                    ("194 ms apart, a long frame of a third of that", hung, own, 40, 820, false),
                    ("the host had time for the third after its long frame", Run(996, 620, 814), Run(1000, 620, 719, 819), 109.91, 820, false),
                })
                {
                    // The friend's third stroke, 81 ms before the blow, would be let off by CutOffByABlow on the player's own screen: that is another rule.
                    if (what.StartsWith("a friend's screen, ") && slot == "1") continue;
                    var s = new Session(0);
                    foreach (var (side, all) in new[] { (s.Host, there), (s.Guest, here) })
                    {
                        side.RemoveAll(e => e.Kind == "wst" && e.Key == slot && e.T > T0 + 88000);
                        side.Add(New(-1000, "wst", slot, "Idle", "-"));
                        foreach (var (at, state) in all) side.Add(New(at, "wst", slot, state, state == "ShockTouchBasic" ? state : "-"));
                        if (side == s.Host && frame != 0) side.Add(New(over, "feel", "-", "hitchMs", frame.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
                        side.ByTime();
                    }
                    var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                    var found = c.Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text).ToList();
                    T.Check(found.Count == 0 == clean, $"slot {slot}, {what}: clean should be {clean}: {string.Join(" | ", found)}; {string.Join(" ", c.Excused.Select(e => e.ToString()))}");
                }
        }
    }
}

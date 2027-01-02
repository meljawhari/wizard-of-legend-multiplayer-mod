using System;
using System.Linq;

namespace SyncCompare.Tests
{
    // The ice of a frost knight that is struck twice in one moment (IceInTheHand.cs), and beside it those that stay faults.
    internal static class IceInTheHandTests
    {
        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(50000 + ms), Kind = kind, Key = key, F = f };

        [Test]
        private static void TheIceBreaksWhereItWasLastSeen()
        {
            foreach (var (what, kind, guardHost, guardGuest, knightX, iceX, clean) in new[]
            {
                ("as recorded", "FrostKnight", 19, 31, 7.75, 7.10, true), ("the host's guard was seen for long", "FrostKnight", 200, 31, 7.75, 7.10, false), ("the guest's guard was seen for long", "FrostKnight", 19, 200, 7.75, 7.10, false),
                ("another enemy", "FrostMage", 19, 31, 7.75, 7.10, false), ("the knight stood elsewhere", "FrostKnight", 19, 31, 6.50, 7.10, false), ("ice of something else", "FrostKnight", 19, 31, 7.75, 4.50, false),
            })
            {
                var s = new Session(0);
                foreach (bool isHost in new[] { true, false })
                {
                    var side = isHost ? s.Host : s.Guest;
                    double at = isHost ? 31 : 129, x = isHost ? 7.89 : knightX;
                    side.Add(New(-20000, "esp", "9394", kind, "7.93", "45.48"));
                    side.Add(New(-800, "est", "9394", "Attack"));
                    side.Add(New(at - (isHost ? guardHost : guardGuest), "est", "9394", "Guard"));
                    side.Add(New(at, "ene", "9394", Session.N(x), "45.48", "240", "Guard", "1", "Block"));
                    side.Add(New(at, "est", "9394", "Hurt"));
                    side.Add(New(at + 1, "cos", "9705", "IcicleBreakEffect", isHost ? "8.68" : Session.N(iceX), isHost ? "46.48" : "47.30", "1.00", "90", "4-4-4-4", "Actor"));
                }
                // Recordings with effects of the old form are not judged by place.
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "cos").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                T.Check(c.Excused.Any(e => e.Rule == "IceOfAGuardTooShortToBeSeen") == clean, $"{what}: counted");
            }
        }
    }
}

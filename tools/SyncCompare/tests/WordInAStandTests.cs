using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // The rule of WordInAStand.cs, by the times of versus-match-chaos 2027-01-02_07-35-18, 34.4 s, and beside it what stays a fault.
    internal static class WordInAStandTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        [Test]
        private static void AFriendFreeWhileTheWordWaitedInAStandOfTheHost()
        {
            // ms after the host's wizard was free: what it did 20 ms later (or nothing), the next blow there, the end and length of the host's long frame, the next blow on the guest
            foreach (var (what, then, again, ends, frame, shown, clean) in new[]
            {
                ("as recorded", "", 97, 98, 82, 98, true), ("it had begun to walk", "Run", 97, 98, 82, 98, true), ("the blow before the picture after it", "", 97, 93, 76, 98, true),
                ("longer than a glimpse", "", 150, 151, 136, 151, true), ("no long frame", "", 97, 98, 0, 98, false), ("it began three pictures after it", "", 97, 98, 50.5, 98, false),
                ("longer, and it began three pictures after it", "", 150, 151, 103, 151, false), ("a picture after it", "", 120, 98, 82, 121, false), ("it cast", "ShockTouchBasic", 97, 98, 82, 98, false),
                ("the next blow came late", "", 97, 98, 82, 125, false),
            })
            {
                var s = new Session();
                const double Free = 50.205;
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "feel" && e.T > Session.T0 + 49000 && e.T < Session.T0 + 52000 || e.Kind == "wst" && e.Key == "0" && e.T >= Session.T0 + 49000 && e.T < Session.T0 + 52000);
                    for (double t = 49.05; t < 52; t += 0.1) side.Add(New(t, "feel", "-", "frameMs", side == s.Host ? "14.10" : "16.97"));
                }
                if (frame > 0) s.Host.Add(New(Free + ends / 1000.0, "feel", "-", "hitchMs", Session.N(frame)));
                void Step(List<Ev> side, double at, string state) => side.Add(New(at, "wst", "0", state, "-"));
                Step(s.Host, 50, "Hurt");
                Step(s.Host, Free, "Idle");
                if (then != "") Step(s.Host, Free + 0.02, then);
                Step(s.Host, Free + again / 1000.0, "Hurt");
                Step(s.Host, 50.7, "Idle");
                Step(s.Guest, 50.010, "Hurt");
                Step(s.Guest, Free + shown / 1000.0, "Hurt");
                Step(s.Guest, 50.71, "Idle");
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                T.Check(c.Excused.Any(e => e.Rule is "FreeWhileItsWordWaitedInAStand") == clean, $"{what}: counted, of {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
            }
        }
    }
}

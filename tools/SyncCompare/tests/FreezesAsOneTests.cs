using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // Blows of cold that came in one picture and made one ice (FreezesAsOne.cs), and beside it those that stay faults.
    internal static class FreezesAsOneTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // Of these kinds nothing may be left, and the rule must have been counted, if clean; and the other way round.
        private static void Check(string what, bool clean, Session s, string rule, params string[] kinds)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => kinds.Contains(m.Kind)).Select(m => m.Kind + " " + m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: {rule} counted");
        }

        // ground-aims 2026-12-31_19-49-48: eight blows, 0.1 to 0.17 s apart. The third and the fourth came to the guest in one picture.
        [Test]
        private static void TwoBlowsInOnePictureFreezeOnce()
        {
            foreach (var (what, frameMs, together, never, otherNumber, iceIsLate, clean) in new[]
            {
                ("as recorded", 158, true, -1, false, false, true), ("no long picture", 9, true, -1, false, false, false), ("in two pictures", 158, false, -1, false, false, false),
                ("another freeze never came", 158, true, 6, false, false, false), ("other numbers", 158, true, -1, true, false, false), ("no ice after the two", 158, true, -1, false, true, false),
            })
            {
                var s = new Session(0) { TripMs = 20 };
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(49, "wst", "2", "Idle", "-"));
                double[] blows = { 50.0, 50.109, 50.235, 50.344, 50.491, 50.661, 50.819, 50.977 };
                for (int i = 0; i < blows.Length; i++)
                {
                    s.Host.Add(New(blows[i], "wst", "2", "Frozen", "-"));
                    s.Host.Add(New(blows[i] + 0.002, "dmg", "w2", "10", "0", "2"));
                    double number = i == 2 && together ? 50.386 : i == 3 ? 50.386 : blows[i] + 0.02;
                    s.Guest.Add(New(number, "dmg", "w2", otherNumber && i == 3 ? "15" : "10", "0", "2"));
                    if (i == 2 || i == never) continue;
                    s.Guest.Add(New(i == 3 ? iceIsLate ? 50.460 : 50.411 : blows[i] + 0.015, "wst", "2", "Frozen", "-"));
                }
                s.Guest.Add(New(50.387, "feel", "-", frameMs > 33 ? "hitchMs" : "frameMs", frameMs + ".00"));
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(51.5, "wst", "2", "Idle", "-"));
                Check(what, clean, s, "FrozeOnceForBlowsOfOnePicture", "wst");
            }
        }
    }
}

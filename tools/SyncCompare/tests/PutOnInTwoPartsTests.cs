// PutOnInTwoParts.cs: one screen has a stroke in two parts, the other in one that was set on. The numbers are those of fault-wan-200 at 120 frames 2027-01-02_07-46-55, 70.5 s, on both screens 20.5 s earlier.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class PutOnInTwoPartsTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static void Pic(List<Ev> side, double ends, string clip, string from, string to, int ms, int real) =>
            side.Add(New(ends, "pic", "e900", clip, from, to, ms.ToString(), real.ToString(), "0.00", "683"));

        private static void Boss(List<Ev> side, double slides, string state)
        {
            side.Add(New(45, "esp", "900", "AirBoss", "100.00", "100.00"));
            side.Add(New(slides, "est", "900", state));
        }

        [Test]
        private static void AStrokeThatWasSetOnIsHeldAgainstBothParts()
        {
            // how far the whole one came and for how long it was there, from the same moment each time; how long the second part was there, and where it began
            foreach (var (what, state, to, ms, secondMs, secondFrom, clean) in new[]
            {
                ("as recorded", "AirBossTwisterSlide", "0.60", 314, 89, "0.50", true),
                ("a stroke of another attack, set on just so", "AirBossDash", "0.60", 314, 89, "0.50", true),
                ("it went on by itself, and was not set on", "AirBossTwisterSlide", "0.60", 410, 89, "0.50", false),
                ("set on from much earlier", "AirBossTwisterSlide", "0.60", 214, 89, "0.50", false),
                ("it ended elsewhere", "AirBossTwisterSlide", "0.75", 417, 89, "0.50", false),
                ("the host's stood at its beginning for long", "AirBossTwisterSlide", "0.60", 314, 189, "0.50", false),
                ("the host's second part was set back, not on", "AirBossTwisterSlide", "0.60", 314, 89, "0.20", false),
            })
                foreach (bool swapped in new[] { false, true })
                {
                    double ends = 50.047 + (ms + 9) / 1000.0;
                    var s = new Session(0);
                    var (two, one) = swapped ? (s.Guest, s.Host) : (s.Host, s.Guest);
                    Boss(two, 49.637, state);
                    Boss(one, 49.802, state);
                    Pic(two, 49.874, "FlyingCharge", "0.00", "0.34", 230, 234);
                    Pic(two, 50.115, "FlyingForehand", "0.00", "0.34", 234, 241);
                    Pic(two, 50.213 + (secondMs - 89) / 1000.0, "FlyingForehand", secondFrom, "0.61", secondMs, secondMs + 9);
                    Pic(two, 50.467 + (secondMs - 89) / 1000.0, "FlyingBackhandAlt", "0.00", "0.61", 245, 254);
                    Pic(one, 50.047, "FlyingCharge", "0.00", "0.33", 226, 236);
                    Pic(one, ends, "FlyingForehand", "0.00", to, ms, ms + 9);
                    Pic(one, ends + 0.262, "FlyingBackhandAlt", "0.00", "0.61", 253, 262);
                    foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                    var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                    var found = c.Mismatches.Where(m => m.Kind == "pic").Select(m => m.Text).ToList();
                    bool together = c.Excused.Any(e => e.Rule == "PutPartsTogether");
                    T.Check(together == clean, $"{what}, swapped {swapped}: put together should be {clean}");
                    T.Check(found.Count == 0 == clean, $"{what}, swapped {swapped}: clean should be {clean}: {string.Join(" | ", found)}");
                }
        }

        // The whole is judged, not let off: one that looked the other way all the time stays a difference.
        [Test]
        private static void TheWholeIsStillJudged()
        {
            foreach (var (what, left, clean) in new[] { ("the other way", "1.00", false), ("the same way", "0.00", true) })
            {
                var s = new Session(0);
                Boss(s.Host, 49.637, "AirBossTwisterSlide");
                Boss(s.Guest, 49.802, "AirBossTwisterSlide");
                foreach (var (ends, from, to, ms) in new[] { (50.115, "0.00", "0.34", 234), (50.213, "0.50", "0.61", 89) })
                    s.Host.Add(New(ends, "pic", "e900", "ForehandRight", from, to, ms.ToString(), (ms + 7).ToString(), "0.00", "683"));
                s.Guest.Add(New(50.370, "pic", "e900", "ForehandRight", "0.00", "0.60", "314", "323", left, "683"));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                T.Check(c.Excused.Any(e => e.Rule == "PutPartsTogether"), $"{what}: put together");
                var found = c.Mismatches.Where(m => m.Kind == "pic").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: {string.Join(" | ", found)}");
            }
        }
    }
}

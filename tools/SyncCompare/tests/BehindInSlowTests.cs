using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // Who is a few hundredths of a second behind as the time slows down is half a second behind in it (StrokesInSlow.cs), and beside it those that stay faults.
    internal static class BehindInSlowTests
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

        private static Ev Pic(double ends, string key, string clip, string from, string to, int ms, int real) => New(ends, "pic", key, clip, from, to, ms.ToString(), real.ToString(), "0.00", "500");

        private static void Slow(List<Ev> side, double from, double to)
        {
            side.RemoveAll(e => e.Kind == "slow");
            side.Add(New(from, "slow", "-", "1"));
            side.Add(New(to, "slow", "-", "0"));
        }

        [Test]
        private static void AWizardsStrokeComesLateInTheSlowMotionOfTheHost()
        {
            // The strokes of Piercing Shock on slot 2: when each ended, and how long it was in the game's time. The two slow motions begin 12 ms apart: PutOffBySlowMotion alone allows 40 times that.
            foreach (var (what, slow, last, lastMs, clean) in new[] { ("as recorded", true, 51.673, 151, true), ("no slow motion", false, 51.673, 151, false), ("it was later by the game's time too", true, 51.673, 260, false) })
            {
                var s = new Session(0) { TripMs = 20 };
                foreach (var (side, begins, ends, ms, from, to) in new[]
                {
                    (s.Host, 49.494, new[] { 50.469, 50.652, 50.819, 51.001, last, 52.221 }, new[] { 258, 166, 150, 165, lastMs, 356 }, 51.148, 52.006),
                    (s.Guest, 49.464, new[] { 50.427, 50.595, 50.777, 50.960, 51.142, 52.221 }, new[] { 251, 151, 165, 166, 166, 363 }, 51.160, 52.034),
                })
                {
                    side.Add(New(49, "wst", "2", "Idle", "-"));
                    side.Add(New(begins, "wst", "2", "UsePiercingShock", "UsePiercingShock"));
                    side.Add(New(52.219, "wst", "2", "Idle", "-"));
                    for (int i = 0; i < 6; i++)
                        side.Add(Pic(ends[i], "w2", "ForehandDown", i == 0 ? "0.10" : "0.30", i == 5 ? "1.02" : "0.62", ms[i], (int)Math.Round((ends[i] - (i == 0 ? begins : ends[i - 1])) * 1000)));
                    if (slow) Slow(side, from, to);
                    else side.RemoveAll(e => e.Kind == "slow");
                }
                Check(what, clean, s, "PutOffBySlowMotion", "pic");
            }
        }

        [Test]
        private static void AnArrowLaidOnTheBowByOneWhoseCopyHadJustBegun()
        {
            foreach (var (what, slow, turn, died, copyBegan, wentAt, clean) in new[]
            {
                ("as recorded", true, "unsent", 50.156, 50.159, 50.156, true), ("no slow motion", false, "unsent", 50.156, 50.159, 50.156, false), ("it had left the bow", true, null, 50.156, 50.159, 50.156, false),
                ("the copy had time enough", true, "unsent", 50.156, 50.080, 50.156, false), ("it stayed after its archer", true, "unsent", 50.156, 50.159, 50.900, false),
            })
            {
                var s = new Session(0) { TripMs = 20 };
                foreach (var (side, began, dies) in new[] { (s.Host, 50.0, died), (s.Guest, copyBegan, 50.174) })
                {
                    side.Add(New(45, "esp", "900", "FrostArcher", "100.00", "100.00"));
                    foreach (var (at, state) in new[] { (45.0, "Idle"), (49.7, "Hurt"), (began, "Attack"), (dies, "Dead") }) side.Add(New(at, "est", "900", state));
                    side.Add(New(dies + 0.002, "edie", "900"));
                    if (slow) Slow(side, side == s.Host ? 49.966 : 49.985, 50.8);
                    else side.RemoveAll(e => e.Kind == "slow");
                    side.Add(New(58, "prj", "9009", "e901", "IceArrow", "0.00", "0.00", "4-4-4-4", "Actor"));
                }
                s.Host.Add(New(50.016, "prj", "9010", "e900", "IceArrow", "100.00", "100.00", "4-4-4-4", "Actor"));
                s.Host.Add(turn != null ? New(50.07, "turn", "p9010", "-", "1.00", turn) : New(50.07, "turn", "p9010", "90", "1.00"));
                s.Host.Add(New(wentAt, "went", "p9010", "100.00", "100.00"));
                Check(what, clean, s, "LaidOnByOneThatDiedAsItsCopyBegan", "prj");
            }
        }
    }
}

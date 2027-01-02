// LandedFromAShortFall.cs: one screen has a Thunder Drop's fall and landing as two pieces, the other as one, because a long frame took a part of the fall.
// The numbers are those of spells-versus-lightning-guest at 120 frames 2027-01-02_13-20-37, 218.5 s, on both screens 168.038 s earlier.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class LandedFromAShortFallTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static void Slam(List<Ev> side, double ends, string from, string to, int ms, int real, string left = "0.00") =>
            side.Add(New(ends, "pic", "w0", "GroundSlamRight", from, to, ms.ToString(), real.ToString(), left, "500"));

        [Test]
        private static void AShortFallLandsWithoutAPieceOfItsOwn()
        {
            // the long frame and when it ended; how much later than recorded this screen cast, burst; where its one piece began and ended; to which side it was
            foreach (var (what, skill, frame, frameEnds, castLater, burstLater, from, to, left, clean) in new[]
            {
                ("as recorded", "UseThunderDrop", 116, 50.371, 0.0, 0.0, "0.20", "1.03", "0.00", true),
                ("no long frame", "UseThunderDrop", 0, 50.371, 0.0, 0.0, "0.20", "1.03", "0.00", false),
                ("a frame too short for what is missing", "UseThunderDrop", 30, 50.371, 0.0, 0.0, "0.20", "1.03", "0.00", false),
                ("the long frame came after the landing", "UseThunderDrop", 116, 50.700, 0.0, 0.0, "0.20", "1.03", "0.00", false),
                ("it landed later after its cast", "UseThunderDrop", 116, 50.371, -0.08, 0.0, "0.20", "1.03", "0.00", false),
                ("it burst later after its cast", "UseThunderDrop", 116, 50.371, 0.0, 0.08, "0.20", "1.03", "0.00", false),
                ("it ended elsewhere", "UseThunderDrop", 116, 50.371, 0.0, 0.0, "0.20", "0.85", "0.00", false),
                ("it did not begin with the fall", "UseThunderDrop", 116, 50.371, 0.0, 0.0, "0.05", "1.03", "0.00", false),
                ("it looked the other way", "UseThunderDrop", 116, 50.371, 0.0, 0.0, "0.20", "1.03", "1.00", false),
                ("another arcana", "UseWindSlam", 116, 50.371, 0.0, 0.0, "0.20", "1.03", "0.00", false),
            })
                foreach (bool swapped in new[] { false, true })
                {
                    var s = new Session(0);
                    foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "wst" && e.Key == "0" || e.Kind == "pic" && e.Key == "w0");
                    var (one, two) = swapped ? (s.Guest, s.Host) : (s.Host, s.Guest);
                    one.Add(New(50.021 + castLater, "wst", "0", skill, skill));
                    Slam(one, 50.371, "0.50", "0.93", 213, 348);
                    one.Add(New(50.379, "feel", "-", "slowMs", "26.78")); // the next frame, in which the fall was first seen: 28 ms after the long one
                    if (frame > 0) one.Add(New(frameEnds, "feel", "-", frame > 50 ? "hitchMs" : "slowMs", frame.ToString()));
                    one.Add(New(50.434 + burstLater, "atk", "519", "w0", skill, "100.00", "100.00"));
                    one.Add(New(50.797, "wst", "0", "Idle", "-"));
                    Slam(one, 50.799, from, to, 428, 428, left);
                    two.Add(New(50.000, "wst", "0", skill, skill));
                    Slam(two, 50.264, "0.50", "1.00", 251, 262);
                    Slam(two, 50.399, "0.20", "0.45", 126, 135);
                    two.Add(New(50.406, "atk", "519", "w0", skill, "100.00", "100.00"));
                    two.Add(New(50.767, "wst", "0", "Idle", "-"));
                    Slam(two, 50.771, "0.38", "1.02", 351, 372);
                    foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                    var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                    var found = c.Mismatches.Where(m => m.Kind == "pic").Select(m => m.Text).ToList();
                    T.Check(c.Excused.Any(e => e.Rule == "LandedFromAShortFall") == clean, $"{what}, swapped {swapped}: the rule should apply: {clean}");
                    T.Check(found.Count == 0 == clean, $"{what}, swapped {swapped}: clean should be {clean}: {string.Join(" | ", found)}");
                }
        }
    }
}

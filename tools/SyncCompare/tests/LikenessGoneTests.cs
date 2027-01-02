using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // A blow at a likeness of ice that had just burst on the host (LikenessGone.cs), and beside it those that stay faults.
    internal static class LikenessGoneTests
    {
        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + (long)ms, Kind = kind, Key = key, F = f };
        private static Ev Sound(double ms, string name, string x, string y) => New(ms, "snd", "9001", name, x, y, "1", "0", "0", "-1.00", "1.00");
        private static Ev Spark(double ms, string x, string y) => New(ms, "cos", "9002", "HitSparkEmitter", x, y, "4.00", "90", "4-4-4-4", "Effect");
        private static Ev Burst(double ms, string slot, string x, string y) => New(ms, "atk", "90" + slot, "w" + slot, "IceDash", x, y);

        // clear-view-versus-who 2027-01-02_04-03-58, 43.5 s: both likenesses burst in one picture on the host, wizard 0's first. On the guest its own, of wizard 1, struck the friend's.
        [Test]
        private static void TheOwnBurstStrikesALikenessThatHasJustBurstOnTheHost()
        {
            foreach (var (what, clean) in new[]
            {
                ("as recorded", true),
                ("it burst on the host well before", false), ("it burst on the host after the blow", false), ("it did not burst on the host", false), ("it stays here", false),
                ("the host had the blow", true), ("away from it", false), ("the host never had the burst that struck", false),
            })
            {
                var s = PlacesTests.Newer();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    // Both have one of each name long before, so that the names are known.
                    side.Add(Sound(-9000, "ImpactIce", "0.00", "0.00"));
                    side.Add(Spark(-9000, "0.00", "0.00"));
                    side.Add(Sound(-9000, "IceBreak", "0.00", "0.00"));
                }
                double gone = what == "it burst on the host well before" ? -60 : what == "it burst on the host after the blow" ? 30 : 0;
                if (what != "it did not burst on the host")
                {
                    s.Host.Add(Burst(gone, "0", "21.82", "-25.46"));
                    s.Host.Add(Sound(gone, "IceBreak", "21.82", "-26.46"));
                }
                if (what != "the host never had the burst that struck") s.Host.Add(Burst(0, "1", "21.49", "-26.32"));
                s.Host.Add(Sound(0, "IceBreak", "21.49", "-27.32"));
                s.Guest.Add(Burst(-4, "1", "21.49", "-26.32"));
                s.Guest.Add(Sound(-4, "IceBreak", "21.49", "-27.32"));
                string x = what == "away from it" ? "22.72" : "21.82";
                s.Guest.Add(Sound(12, "ImpactIce", x, "-25.46"));
                s.Guest.Add(Spark(12, what == "away from it" ? "22.65" : "21.75", "-25.65"));
                if (what == "the host had the blow")
                {
                    s.Host.Add(Sound(16, "ImpactIce", "21.82", "-25.46"));
                    s.Host.Add(Spark(16, "21.75", "-25.65"));
                }
                if (what != "it stays here")
                {
                    s.Guest.Add(Burst(62, "0", "21.82", "-25.46"));
                    s.Guest.Add(Sound(62, "IceBreak", "21.82", "-26.46"));
                }

                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Text.Contains("ImpactIce") || m.Text.Contains("HitSparkEmitter")).Select(m => m.Text).ToList();
                bool sound = found.Any(t => t.Contains("ImpactIce"));
                T.Check(!sound == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                if (what == "as recorded") T.Check(found.Count == 0 && c.Excused.Any(e => e.Rule == "AtALikenessGoneOnTheHost"), $"{what}: counted, {string.Join(" | ", found)}");
            }
        }
    }
}

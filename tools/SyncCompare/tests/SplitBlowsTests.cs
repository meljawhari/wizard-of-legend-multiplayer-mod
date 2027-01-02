using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // SplitBlows.cs: both wizards as leap-strike at 120 pictures a second 2027-01-02_10-02-45 recorded them at 110.4 s, and beside them what stays a difference.
    internal static class SplitBlowsTests
    {
        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + (long)Math.Round(ms), Kind = kind, Key = key, F = f };

        [Test]
        private static void TheFirstBlowOfAFrameShowsUntilTheLastOneComes()
        {
            // hostSecond: when the host had the later blow. word: when the guest heard it (-1: never). left: the part of the guest's picture that was to the left.
            foreach (var (what, slot, hostSecond, word, hostLeft, left, clean) in new[]
            {
                ("slot 0 as recorded", "0", 458, 476, "1.00", "0.49", true), ("slot 1 as recorded", "1", 458, 476, "0.00", "0.51", true),
                ("the host drew the first one too", "0", 474, 476, "1.00", "0.49", false), ("the second never came", "0", 458, -1, "1.00", "0.49", false),
                ("the word came two frames later", "0", 458, 500, "1.00", "0.20", false), ("wrong for longer than until the word", "0", 458, 476, "1.00", "0.20", false),
                ("wrong to its end", "0", 458, 476, "1.00", "0.00", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                    side.RemoveAll(e => (e.Kind == "slow" || e.Kind is "wst" or "wiz" or "blow" && e.Key == slot || e.Kind is "pic" or "move" && e.Key == "w" + slot)
                        && Math.Abs(e.T - Session.T0 - 50500) < 2500);
                void Blow(List<Ev> side, double at, string number)
                {
                    side.Add(New(at, "blow", slot, number, "stuns"));
                    side.Add(New(at, "wst", slot, "Hurt", "-"));
                }
                Blow(s.Host, 384, "81");
                Blow(s.Host, 457, "82");
                Blow(s.Host, hostSecond, "85");
                Blow(s.Host, 504, "86");
                Blow(s.Guest, 395, "81");
                Blow(s.Guest, 454, "82");
                if (word > 0) Blow(s.Guest, word, "85");
                Blow(s.Guest, 513, "86");
                s.Host.Add(New(461, "pic", "w" + slot, "HurtDown", "0.00", "0.23", "58", "74", "0.00", "250"));
                s.Host.Add(New(508, "pic", "w" + slot, "HurtRight", "0.00", "0.13", "33", "47", hostLeft, "250"));
                s.Guest.Add(New(457, "pic", "w" + slot, "HurtDown", "0.00", "0.18", "46", "60", "0.00", "250"));
                s.Guest.Add(New(515, "pic", "w" + slot, "HurtRight", "0.00", "0.08", "41", "58", left, "250"));
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(1000, "wst", slot, "Idle", "-"));
                    side.ByTime();
                }
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "pic" && m.Text.Contains("shows Hurt to another side")).Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                if (clean) T.Check(c.Excused.Any(e => e.Rule == "UntilTheLastBlowOfItsFrameCame"), $"{what}: counted");
            }
        }
    }
}

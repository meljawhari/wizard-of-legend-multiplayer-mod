// No rule of the comparison may ask with a fixed number whether two things came in the same picture: a slow one breaks it (O137, O208).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SyncCompare.Tests
{
    internal static class WindowsTests
    {
        private const int Shortest = 2, Longest = 20;

        // From where the tests were built, not from where they are started, and not by CallerFilePath: that stays the old folder's in a copy that was not built again.
        private static string Folder()
        {
            for (string? up = AppContext.BaseDirectory; up != null; up = Path.GetDirectoryName(up))
                if (File.Exists(Path.Combine(up, "windows.tsv"))) return up;
            throw new FileNotFoundException("windows.tsv");
        }

        [Test]
        private static void EveryShortWindowIsOnTheListWithItsReason()
        {
            var listed = File.ReadAllLines(Path.Combine(Folder(), "windows.tsv")).Where(l => l != "" && l[0] != '#').Select(l => l.Split('\t')).ToList();
            T.Check(listed.All(f => f.Length == 6 && f[5].Length > 0), "each row has its reason");
            var rows = listed.Select(f => string.Join(" ", f.Take(4))).ToList();
            var there = Directory.GetFiles(Folder(), "*.cs").SelectMany(f => In(Path.GetFileName(f), File.ReadAllLines(f))).ToList();
            T.Check(!there.Except(rows).Any(), "not in windows.tsv: ask with Recording.SameFrame or AtMostAFrame, or say there why it is a time: " + string.Join("; ", there.Except(rows)));
            T.Check(!rows.Except(there).Any(), "in windows.tsv, but gone: " + string.Join("; ", rows.Except(there)));
            T.Check(In("A.cs", new[] { "        private bool Beside(Rec a)", "            const int TogetherMs = 5, LateMs = 50;" }).SequenceEqual(new[] { "A.cs Beside TogetherMs 5" }), "it finds one");
            T.Check(In("A.cs", new[] { "        private bool Beside(Rec a)", "            return Math.Abs(a.T - b.T) <= 7;" }).SequenceEqual(new[] { "A.cs Beside <= 7" }), "and one without a name");
        }

        private static IEnumerable<string> In(string file, string[] lines)
        {
            string method = "";
            foreach (string line in lines)
            {
                string code = Regex.Replace(line, "//.*", "");
                if (Regex.Match(code, @"^        (?:private|internal|public)[^=;]*?\b(\w+)(?:<\w+>)?\(") is { Success: true } m) method = m.Groups[1].Value;
                bool whole = Regex.IsMatch(code, "^        (?:private|internal) const");
                if (code.Contains("const "))
                    foreach (Match c in Regex.Matches(code, @"\b(\w*Ms) = (\d+)\b"))
                        if (int.Parse(c.Groups[2].Value) is >= Shortest and <= Longest) yield return $"{file} {(whole ? "-" : method)} {c.Groups[1].Value} {c.Groups[2].Value}";
                foreach (Match c in Regex.Matches(code, @"\.T\)? (<=|<) (\d+)\b"))
                    if (int.Parse(c.Groups[2].Value) is >= Shortest and <= Longest) yield return $"{file} {method} {c.Groups[1].Value} {c.Groups[2].Value}";
            }
        }

        // A recording at 60 pictures a second, with one slow picture.
        private static Recording With(string usual, params (long At, string What, string Ms)[] slow)
        {
            var s = new Session();
            s.Guest.RemoveAll(e => e.Kind == "feel" && e.F[0] == "frameMs");
            for (int i = 0; i < 900; i++) s.Guest.Add(new Ev { T = Session.T0 + 1000 + i * 100, Kind = "feel", Key = "-", F = new[] { "frameMs", usual } });
            foreach (var (at, what, ms) in slow) s.Guest.Add(new Ev { T = Session.T0 + at, Kind = "feel", Key = "-", F = new[] { what, ms } });
            var sorted = s.Guest.OrderBy(e => e.T).ToList();
            s.Guest.Clear();
            s.Guest.AddRange(sorted);
            return Recording.Parse(s.GuestText(), "guest");
        }

        // cast-back-flak-early 2027-01-02_04-57-34: an attack at 12450 and its shot at 12460, in the frame of 39.49 ms whose row stands at 12490, so reckoned from 12450.51 on.
        // Here the row is at 50000 and the frame began at 49960.51.
        [Test]
        private static void WhatWasWrittenOneCallBeforeAFramesReckonedBeginningIsOfThatFrame()
        {
            var r = With("8.30", (50000, "slowMs", "39.49"));
            bool Same(long a, long b) => r.SameFrame(Session.T0 + a, Session.T0 + b) && r.SameFrame(Session.T0 + b, Session.T0 + a);
            T.Check(Same(49960, 49970), "the attack, half a millisecond before the beginning, and its shot");
            T.Check(!Same(49957, 49970), "3.5 ms before the beginning is the frame before");
            T.Check(!With("8.30").SameFrame(Session.T0 + 49960, Session.T0 + 49970), "without a slow frame 10 ms are two pictures");
            T.Check(!r.InOneFrame(Session.T0 + 49960, Session.T0 + 50000), "40 ms did not lie within a frame of 39.49");
            // The same edge for what is looked up: asked from either end, and also further apart than half a usual frame on each side of the moment.
            var rows = new[] { 49950, 49960, 49999 }.Select(t => new Rec { T = Session.T0 + t }).ToList();
            T.Check(r.OfItsFrame(rows, Session.T0 + 49960).SequenceEqual(rows.Skip(1)), "of the frame of the attack");
            T.Check(r.OfItsFrame(rows, Session.T0 + 49999).SequenceEqual(rows.Skip(1)), "of the frame of a late entry");
        }

        // The host's boss died just after its attack began, and the guest's never began it: what came with the attack is missing there, but only what came in that picture.
        [Test]
        private static void WhatCameLaterThanTheAttackThatADeathEndedIsNotOfIt()
        {
            foreach (var (what, at, clean) in new[] { ("with the attack", 50.0, true), ("in its picture", 50.004, true), ("two pictures after it", 50.02, false) })
            {
                var s = new Session();
                void Add(List<Ev> side, double t, string kind, string key, params string[] f) => side.Add(new Ev { T = Session.T0 + (long)System.Math.Round(t * 1000), Kind = kind, Key = key, F = f });
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    Add(side, 48, "esp", "900", "AirBoss", "1.00", "2.00");
                    Add(side, 48, "est", "900", "Chase");
                    Add(side, side == s.Host ? 50.04 : 50.14, "est", "900", "Dead");
                }
                Add(s.Host, 50, "est", "900", "Attack");
                Add(s.Host, at, "cos", "902", "WindBurstEffect", "1.00", "2.00");
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    var sorted = side.OrderBy(e => e.T).ToList();
                    side.Clear();
                    side.AddRange(sorted);
                }
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "cos").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        [Test]
        private static void TheSamePictureHoweverSlow()
        {
            foreach (var (what, slow, apart, same, atMostOne) in new[]
            {
                ("one call", ("", ""), 1, true, true), ("7 ms, as the spark of O137", ("", ""), 7, true, true), ("the next picture", ("", ""), 16, false, true), ("two pictures on", ("", ""), 33, false, false),
                ("12 ms are not one usual picture", ("", ""), 12, false, true), ("12 ms in a slow one", ("slowMs", "40.00"), 12, true, true), ("30 ms in a slow one", ("slowMs", "40.00"), 30, true, true),
                ("90 ms in a long one", ("hitchMs", "120.00"), 90, true, true), ("over the end of a long one", ("hitchMs", "120.00"), 125, false, true), ("two after a long one", ("hitchMs", "120.00"), 150, false, false),
            })
            {
                // The slow picture ended 50.000 s in; the first thing came as it had just begun.
                long ms = slow.Item2 == "" ? 0 : (long)double.Parse(slow.Item2, System.Globalization.CultureInfo.InvariantCulture);
                var r = ms > 0 ? With("16.70", (50000, slow.Item1, slow.Item2)) : With("16.70");
                long first = Session.T0 + 50000 - ms + (ms > 0 ? 3 : 0);
                T.Check(r.SameFrame(first, first + apart) == same && r.SameFrame(first + apart, first) == same, $"{what}: the same picture should be {same}");
                T.Check(r.AtMostAFrame(first, first + apart) == atMostOne, $"{what}: at most one picture on should be {atMostOne}");
                T.Check(r.NotBefore(first, first + apart) == same && r.NotAfter(first + apart, first) == same && r.NotBefore(first + apart, first), $"{what}: before and after");
            }
            // At 120 pictures a second 7 ms are the next one; at a steady 30, 12 ms are still the same.
            T.Check(!With("8.30").SameFrame(Session.T0 + 50000, Session.T0 + 50007), "7 ms at 120 pictures a second");
            T.Check(With("33.30").SameFrame(Session.T0 + 50000, Session.T0 + 50012), "12 ms at 30 pictures a second");

            var with = With("16.70", (50000, "hitchMs", "120.00"));
            var rows = new[] { 49860, 49900, 49990, 50017 }.Select(t => new Rec { T = Session.T0 + t }).ToList();
            T.Check(with.OfItsFrame(rows, Session.T0 + 49950).SequenceEqual(rows.Skip(1).Take(2)), "what was made in the long picture");
            T.Check(with.WithinAFrameOf(rows, Session.T0 + 49950).SequenceEqual(rows), "with the one before and the one after");
        }
    }
}

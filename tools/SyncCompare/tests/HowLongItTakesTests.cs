using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace SyncCompare.Tests
{
    // A comparison must take about as long for each minute of a run. A rule that goes through a whole recording for each event is not felt with the short
    // sessions of the other tests: the first guest of playthrough-loop 2026-12-28_13-56-09 took 190 to 400 s that way, and 20 s without.
    internal static class HowLongItTakesTests
    {
        private const int Rounds = 240, RoundMs = 13000; // 52 minutes
        // Some five times what it needs (3 to 8 s, by how full the computer is). With the rules of combined-649, three of which read all rows "feel" for each picture
        // or state, it needs 60 to 100 s.
        private const int LimitMs = 45000;

        // The end of the usual session again and again: two wizards that cast, an enemy that attacks, and what a game writes down about itself.
        private static Session Long()
        {
            var s = new Session();
            s.TripMs = 60;
            foreach (var (screen, late) in new[] { (s.Host, 0), (s.Guest, 30) })
            {
                var again = screen.FindAll(e => e.T >= At(72) && e.T < At(72) + RoundMs && (e.Kind is "wst" or "pic" or "cos" or "move"));
                screen.RemoveAll(e => e.T >= At(98) && e.Kind != "feel");
                for (int round = 1; round <= Rounds; round++)
                    foreach (var e in again)
                    {
                        var copy = e.Copy();
                        copy.T += (round + 1) * (long)RoundMs;
                        screen.Add(copy);
                    }
                Add(98, "esp", "77", "Knight", "3.00", "3.00");
                Add(98, "hp", "e77", "55");
                Add(98, "est", "77", "Idle");
                for (int i = 1; i < Rounds * RoundMs / 1000; i++)
                {
                    double t = 98 + i;
                    foreach (string wizard in new[] { "0", "1" }) Add(t, "wiz", wizard, "3.00", "4.00", "100", "Run", "1");
                    Add(t, "ene", "77", "3.00", "3.00", "55", "Chase");
                    Add(t, "est", "77", i % 2 == 0 ? "Chase" : "Attack");
                    Add(t, "pic", "e77", i % 2 == 0 ? "AttackRight" : "RunRight", "0.00", "0.95", "990", "990", "0.00"); // over as the next state begins
                    Add(t + 0.2, "num", "w0", "armor", i % 2 == 0 ? "0.25" : "0.00");
                    Add(t + 0.3, "atk", "0", "e77", "KnightSlash", "3.00", "3.00");
                    Add(t + 0.4, "prj", (1000 + i).ToString(), "e77", "Arrow", "3.00", "3.00");
                    Add(t + 0.5, "snd", (1000 + i).ToString(), "WaterArcBasic", "3.00", "3.00", "1", "0");
                    for (int k = 0; k < 10; k++)
                    {
                        Add(t + 0.1 * k, "feel", "-", "frameMs", "8.50");
                        Add(t + 0.1 * k, "feel", "-", "offDist", "0.10");
                    }
                    if (i % 5 == 0) Add(t, "feel", "-", "hitchMs", "60.00");
                }
                var inOrder = screen.OrderBy(e => e.T).ToList();
                screen.Clear();
                screen.AddRange(inOrder);

                void Add(double seconds, string kind, string key, params string[] f) => screen.Add(new Ev { T = At(seconds) + late, Kind = kind, Key = key, F = f });
            }
            return s;
        }

        private static long At(double seconds) => Session.T0 + (long)Math.Round(seconds * 1000);

        [Test(Long = true)]
        private static void ALongRunIsComparedInSeconds()
        {
            var s = Long();
            // And it is still judged at its end.
            var strange = s.Guest.Last(e => e.Kind == "est" && e.Key == "77" && e.F[0] == "Attack" && e.T < s.Guest[^1].T - 20000);
            strange.F[0] = "Taunt";
            string hostText = s.HostText(), guestText = s.GuestText();
            var took = new Work();
            var c = new Comparer(Recording.Parse(hostText, "host"), Recording.Parse(guestText, "guest"), Rules.Load(), null);
            long ms = took.Ms;
            T.Notes.Add($"{s.Host.Count + s.Guest.Count} rows in {ms} ms");
            T.Check(ms < LimitMs, $"{s.Host.Count} rows of {Rounds * RoundMs / 60000} minutes took {ms} ms (limit {LimitMs}): which rule goes through all of them for each event?");
            var wrong = c.Mismatches;
            T.Check(wrong.Count is > 0 and <= 2 && wrong.TrueForAll(m => m.Kind == "est" && m.Text.Contains("Taunt")),
                "only the strange state should be told: " + string.Join(" | ", wrong.Take(5).Select(m => $"{m.T - Session.T0} {m.Kind} {m.Text}")) + $" ({wrong.Count})");
        }
    }
}

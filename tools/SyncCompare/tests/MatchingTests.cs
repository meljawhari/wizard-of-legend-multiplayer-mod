using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class MatchingTests
    {
        private sealed class One
        {
            internal int Number;
        }

        // The search as it was in AttackPlaces: every row of the comparison rests on just these pairs.
        private sealed class Plain
        {
            internal readonly Dictionary<One, One> HostOf = new Dictionary<One, One>();
            private readonly Func<One, IEnumerable<One>> _fitting;

            internal Plain(Func<One, IEnumerable<One>> fitting) => _fitting = fitting;

            internal bool Place(One host, HashSet<One> tried)
            {
                foreach (var g in _fitting(host))
                {
                    if (!tried.Add(g) || (HostOf.TryGetValue(g, out var other) && !Place(other, tried))) continue;
                    HostOf[g] = host;
                    return true;
                }
                return false;
            }
        }

        private static List<One> Some(int count) => Enumerable.Range(0, count).Select(i => new One { Number = i }).ToList();

        // By the dice: many or few of each, in the order of time, turned about, or in no order at all; some are taken out again, as for one that is taken for the next of its series.
        [Test]
        private static void ThePairsAreThoseOfThePlainSearch()
        {
            var dice = new Random(7);
            int freed = 0, leftOver = 0;
            for (int round = 0; round < 3000; round++)
            {
                var hosts = Some(1 + dice.Next(14));
                var guests = Some(1 + dice.Next(14));
                int chance = 10 + dice.Next(90), order = dice.Next(3);
                var fitting = hosts.ToDictionary(h => h, _ => guests.Where(g => dice.Next(100) < chance).OrderBy(g => order == 0 ? g.Number : order == 1 ? -g.Number : dice.Next()).ToList());
                var plain = new Plain(h => fitting[h]);
                var matching = new Matching<One>(guests, h => fitting[h]);
                void Same(string when) => T.Check(guests.All(g => plain.HostOf.GetValueOrDefault(g) == (matching.Has(g) ? matching.HostOf(g) : null))
                    && matching.Pairs.Count() == plain.HostOf.Count, $"round {round}: other pairs {when}");
                foreach (var h in hosts)
                {
                    bool placed = plain.Place(h, new HashSet<One>());
                    if (!placed) leftOver++;
                    T.Check(matching.Place(h) == placed, $"round {round}: {h.Number} {(placed ? "has" : "has not")} its place");
                }
                Same("at first");
                foreach (var g in guests.Where(plain.HostOf.ContainsKey).ToList())
                {
                    bool moved = plain.Place(plain.HostOf[g], new HashSet<One> { g });
                    T.Check(matching.Place(matching.HostOf(g), g) == moved, $"round {round}: whose {g.Number} is can {(moved ? "" : "not ")}be another");
                    if (!moved) continue;
                    freed++;
                    plain.HostOf.Remove(g);
                    matching.Free(g);
                    Same("after one was freed");
                }
            }
            T.Check(freed > 500 && leftOver > 500, $"only {freed} freed, {leftOver} left over");
        }

        private static Comparer Compare(Session s) => new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load(), null);

        [Test]
        private static void AStreamOfBlowsIsComparedInSeconds()
        {
            var s = new Session(0);
            for (int i = 0; i < 2000; i++)
                foreach (var (screen, key) in new[] { (s.Host, 5000), (s.Guest, 8000) })
                    screen.Add(new Ev { T = Session.T0 + 50000 + i * 3 / 2, Kind = "atk", Key = $"{key + i}", F = new[] { "-", "TestWave", "500.00", i == 1999 && screen == s.Guest ? "504.00" : "500.00" } });
            s.Host.ByTime();
            s.Guest.ByTime();
            var watch = new Work();
            var c = Compare(s);
            T.Check(watch.Ms < 15000, $"took {watch.Ms} ms, of these atk {c.Pace.Took["atk"]}");
            var rows = c.Mismatches.Where(m => m.Kind == "atk").Select(m => m.Text).ToList();
            T.Check(rows.Count == 1 && rows[0].Contains("4.0 units apart"), $"{rows.Count} rows: {string.Join("; ", rows.Take(3))}; excused {string.Join(", ", c.Excused.Select(e => e.Rule))}; in holes {c.InHoles.Count}");
        }

        [Test]
        private static void APairThatTakesLongSaysOnWhat()
        {
            var took = new Dictionary<string, long> { ["snd"] = 9_000, ["atk"] = 170_400, ["wiz"] = 400, ["ene"] = 21_000 };
            T.Check(Pace.Slow(Pace.LongMs, took) == null, "told though it was not long");
            string? said = Pace.Slow(201_000, took);
            T.Check(said == "This pair took 201 s. The rules that took the longest: atk 170 s, ene 21 s, snd 9 s", said ?? "nothing said");
            var rules = Compare(new Session()).Pace.Took;
            T.Check(new[] { "wiz", "ene", "atk", "snd", "feel" }.All(rules.ContainsKey), "timed: " + string.Join(" ", rules.Keys));
        }

        // As in soak-coop-3p 2026-12-29_22-02-08: a stream in which each may be hundreds of others. Counted in steps the plain search took 800 million here, and with some left over it never ended.
        [Test]
        private static void ALongStreamTakesNoTime()
        {
            const int Many = 6000, Around = 430;
            foreach (int more in new[] { 0, 300 })
            {
                var guests = Some(Many);
                var hosts = Some(Many + more);
                var watch = new Work();
                var matching = new Matching<One>(guests, h => guests.GetRange(Math.Max(0, Math.Min(Many - 1, h.Number) - Around), Math.Min(Around, Many - Math.Max(0, Math.Min(Many - 1, h.Number) - Around))));
                int left = hosts.Count(h => !matching.Place(h));
                T.Check(left >= more && left <= more + 1, $"{left} of {hosts.Count} left over");
                T.Check(watch.Ms < 5000, $"{hosts.Count} took {watch.Ms} ms");
            }
        }
    }
}

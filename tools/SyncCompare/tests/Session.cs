using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SyncCompare.Tests
{
    /// <summary>Something one copy of the game showed; T is real time on the host clock.</summary>
    internal sealed class Ev
    {
        public long T;
        public string Kind = "", Key = "";
        public string[] F = Array.Empty<string>();

        public double Num(int field) => double.Parse(F[field], CultureInfo.InvariantCulture);
        public Ev Copy() => new Ev { T = T, Kind = Kind, Key = Key, F = (string[])F.Clone() };
    }

    internal static class Order
    {
        // List.Sort may put those of one moment in any order, and another one with each record that the session gets: an enemy's "Dead" came before its "edie" or
        // after it, and a test failed that nobody had touched (AStateThatTheTestHeldBackMayBeMissing, as the kind "lit" came).
        internal static void ByTime(this List<Ev> list)
        {
            int inOrder = 1;
            while (inOrder < list.Count && list[inOrder].T >= list[inOrder - 1].T) inOrder++;
            if (inOrder >= list.Count) return;
            var sorted = list.OrderBy(e => e.T).ToList();
            list.Clear();
            list.AddRange(sorted);
        }
    }

    /// <summary>
    /// A made-up session. The host plays the hub and two floors; the guest joins in the hub, loads the
    /// first floor 3.5 s slower and the second 2 s faster, and shows everything 20 ms + jitter late
    /// (its own wizard: early, it is predicted).
    /// </summary>
    internal sealed class Session
    {
        internal const long T0 = 5_000_000;             // the host's clock when its recording starts
        internal readonly List<Ev> Host = new List<Ev>();
        internal readonly List<Ev> Guest = new List<Ev>();
        internal long GuestClockOffset;                 // host clock minus guest clock
        internal int EstimateErrorMs;
        internal int SlowerMs;     // on top of each round trip in the recording
        internal int TripMs;       // every round trip in the recording; 0: they differ
        internal int Slot = 1;
        internal string Scenario = "test";
        internal double ConnectedAt = 5;                // seconds; the guest's recording begins there

        internal static string N(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        internal Session(int jitterMs = 0, int seed = 1, int slot = 1)
        {
            Slot = slot;
            // Nearly every test begins with one of a few sessions, and working one out took longer than half of its comparison. A test changes its records, so each gets its own.
            var (host, guest) = Built.GetOrAdd((jitterMs, seed, slot), _ =>
            {
                BuildHost();
                Host.ByTime(); // records of one time keep the order they were written in
                BuildGuest(seed, jitterMs);
                var built = (Copies(Host), Copies(Guest));
                Host.Clear();
                Guest.Clear();
                return built;
            });
            Host.AddRange(Copies(host));
            Guest.AddRange(Copies(guest));
        }

        private static readonly ConcurrentDictionary<(int Jitter, int Seed, int Slot), (Ev[] Host, Ev[] Guest)> Built = new();

        private static Ev[] Copies(IEnumerable<Ev> of) => of.Select(e => e.Copy()).ToArray();

        private Session(Session of, bool host)
        {
            (Slot, TripMs, SlowerMs, ConnectedAt) = (of.Slot, of.TripMs, of.SlowerMs, 0);
            Host = host ? of.Host : of.Guest;
            Guest = host ? of.Host : of.Guest;
        }

        /// <summary>What one screen showed, as host and as guest: nothing is different.</summary>
        internal Session Mirrored(bool host) => new Session(this, host);

        private void H(double seconds, string kind, string key, params string[] f) =>
            Host.Add(new Ev { T = T0 + (long)Math.Round(seconds * 1000), Kind = kind, Key = key, F = f });

        // When the floor is ready. The scene record comes 1.5 s earlier, the enemies 1 s. Ids start at 0 on both floors.
        private static readonly double[] HostFloor = { 30, 70 }, GuestFloor = { 33.5, 68 };

        private void BuildHost()
        {
            H(0, "scene", "-", "Title");
            H(2, "scene", "-", "PlayerRoom");
            for (int slot = 0; slot < 2; slot++)
            {
                string s = slot.ToString();
                H(9.5, "hp", "w" + s, "100");
                H(9.5, "gold", s, "0", (slot * 500).ToString());
                for (int i = 0; i <= 900; i++)
                {
                    double t = 10 + i * 0.1 + slot * 0.03;
                    if ((t > 27 && t < 30) || (t > 66 && t < 70)) continue;    // loading
                    H(t, "wiz", s, N(20 * Math.Sin(t * 0.7) + slot * 5), N(12 * Math.Cos(t * 0.5)), "100", "Run", "1");
                }
                for (double t = 11; t < 99; t += 1.3)
                {
                    if ((t > 26 && t < 30.5) || (t > 65 && t < 70.5)) continue;
                    H(t + slot * 0.1, "wst", s, "Run", "-");
                    H(t + slot * 0.1 + 0.4, "wst", s, "FireballState", "Fireball");
                    H(t + slot * 0.1 + 0.42, "prj", (t * 10).ToString("0"), "w" + s, "Fireball", "1.00", "2.00", "4-4-4-4", "Air");
                    H(t + slot * 0.1 + 0.62, "prj", (t * 10).ToString("0"), "w" + s, "Spark", "1.00", "2.00", "4-4-4-4", "Air");
                    H(t + slot * 0.1 + 0.43, "cos", (t * 10).ToString("0"), "Smoke", "1.00", "2.00");
                    H(t + slot * 0.1 + 0.8, "wst", s, "Idle", "-");
                    H(t + slot * 0.1 + 0.8, "pic", "w" + s, "ForehandRight", "0.00", "0.95", "390", "390", "0.00");
                    H(t + slot * 0.1 + 0.9, "move", "w" + s, "8.00", "0", "0.00", "0.00", "4", "0", "0", "0");
                }
            }
            for (int i = 0; i < 990; i++) H(i * 0.1, "feel", "-", "frameMs", "8.50");
            H(28.5, "scene", "-", "Floor1");
            H(68.5, "scene", "-", "Floor2");
            H(41, "room", "-", "Room2");
            H(55, "room", "-", "Room3");
            for (int floor = 0; floor < 2; floor++)
            {
                double f = HostFloor[floor];
                H(f - 1.2, "til", "256,-256", "256.00", "-256.00", "terrain=a" + floor, "Wall=e" + floor);
                H(f - 1.2, "til", "272,-256", "272.00", "-256.00", "terrain=b" + floor, "Wall=f" + floor);
                for (int id = 0; id < 6; id++)
                {
                    string e = id.ToString(), prefab = (id + floor) % 2 == 0 ? "Knight" : "Archer";
                    double born = id < 5 ? f - 1 : f + 12;                       // 5 comes with a later wave
                    double dies = id == 0 ? f + 1.5 : f + 14 + id * 2;           // 0 dies while the guest still loads floor 1
                    H(born, "esp", e, prefab, N(id * 10), "0.00");
                    H(born + 0.01, "hp", "e" + e, "55");
                    H(born + 0.02, "est", e, "Idle");
                    for (double t = Math.Max(born, f) + 0.05; t < dies; t += 0.1)
                        H(t, "ene", e, N(id * 10 + 3 * Math.Sin(t)), N(2 * Math.Cos(t)), "55", "Chase");
                    if (id > 0)
                    {
                        H(dies - 8, "est", e, "Chase");
                        H(dies - 7.5, "est", e, "Attack");
                        H(dies - 7.4, "prj", "0", "e" + e, "Arrow", "0.00", "0.00", "4-4-4-4", "Air");
                        H(dies - 7.9, "warn", "0", "-", "AimLine", N(id * 10), "0.00");
                        H(dies - 7.4, "atk", "0", "-", "ArrowBurst", N(id * 10), "0.00");
                        H(dies - 6, "hp", "e" + e, "40");
                        H(dies - 5.8, "hp", "e" + e, "25");
                        H(dies - 5, "est", e, "Chase");
                    }
                    H(dies, "hp", "e" + e, "0");
                    H(dies, "est", e, "Dead");
                    H(dies, "dead", "e" + e);
                    H(dies + 0.05, "edie", e);
                    H(dies + 0.1, "gold", "1", (floor * 100 + id * 10 + 10).ToString(), "500");
                }
                H(f + 9, "hp", "w1", (80 - floor * 30).ToString());
                H(f + 16, "min", "0", "Skeleton", "3.00", "4.00");
                H(f + 16.5, "min", "1", "Skeleton", "5.00", "4.00");
            }
            H(11.44, "turn", "p110", "-", "1.00");                                // it says what a recording of today says
            H(12, "num", "w0", "armor", "0.00");
            H(43.7, "num", "w0", "armor", "0.25");
            H(44.1, "sign", "w0", "Charged", "1");
            H(48.1, "sign", "w0", "Charged", "0");
            H(32, "item", "0", "+Anchor");                                        // while the guest loads
            H(48, "item", "1", "+Boots");
            H(54, "hit", "e4", "15", "0", "w0");
            H(54, "dmg", "e4", "15", "0", "0");
            H(12, "chg", "1", "Dash", "2");
            H(47, "chg", "1", "Dash", "1");
            H(49, "chg", "1", "Dash", "2");
            H(80, "item", "1", "-Boots");
            H(9.5, "run", "loop", "0");
            H(9.5, "mus", "-", "Hub");
            H(28.6, "mus", "-", "Earth");
            H(68.6, "mus", "-", "Ice");
            H(86, "mus", "-", "Boss");
            for (int i = 0; i < 30; i++)
            {
                double t = 36 + i;
                if (t > 64 && t < 71) continue;
                H(t, "snd", i.ToString(), i % 3 == 0 ? "MenuMove" : i % 3 == 1 ? "EnemyHurt" + i % 5 : "WaterArcBasic", N(i), "2.00", "1", "0");
            }
            H(46, "stay", "WindHowl", "1");                                       // the game itself forgets it
            H(58, "stay", "WindHowl", "0");
            H(46, "lit", "FireAura", "1");
            H(58, "lit", "FireAura", "0");
            for (int floor = 0; floor < 2; floor++)
            {
                double f = HostFloor[floor];
                H(f + 0.05, "run", "stage", (floor + 1).ToString());
                H(f + 0.05, "run", "mapOpen", "0");
                for (int i = 1; i <= 20; i++) H(f + 4 + i * 0.3, "run", "mapOpen", (i * 3).ToString());
            }
            H(62, "run", "floorTime", "3150");
            H(50.2, "slow", "-", "1");
            H(51.05, "slow", "-", "0");
            H(57, "slow", "-", "1");                                              // a parry
            H(57.06, "slow", "-", "0");
            H(43, "loot", "101", "Gold", "2", "3.00", "4.00");
            H(43, "loot", "102", "Health", "", "5.00", "4.00");
            H(44.5, "lgon", "101");
            H(50, "loot", "103", "Relic", "Boots", "7.00", "4.00");                 // stays there
            H(51, "loot", "104", "Gold", "0", "1.00", "1.00");
            H(51.1, "lgon", "104");
            H(90, "hp", "w0", "0");
            H(90, "dead", "w0");
        }

        private void BuildGuest(int seed, int jitterMs)
        {
            void G(double seconds, string kind, string key, params string[] f) =>
                Guest.Add(new Ev { T = T0 + (long)(seconds * 1000), Kind = kind, Key = key, F = f });
            G(5, "scene", "-", "Title");
            G(8, "scene", "-", "PlayerRoom");
            G(GuestFloor[0] - 1.5, "scene", "-", "Floor1");
            G(GuestFloor[1] - 1.5, "scene", "-", "Floor2");

            string own = Slot.ToString();
            var delays = new Dictionary<string, Random>();  // one per kind: a new kind changes nothing for the others
            var last = new Dictionary<string, long>();      // messages about one thing arrive in order
            var states = new Dictionary<string, (long Before, long Now)>(); // when each wizard's last two began on the guest, -1 = it missed it
            foreach (var h in Host)
            {
                if (h.T < T0 + 9000 || h.Kind == "scene") continue;
                var g = h.Copy();
                string about = h.Kind == "prj" ? h.F[0] : h.Kind is "esp" or "est" or "ene" or "edie" ? "e" + h.Key
                             : h.Kind is "wiz" or "wst" or "item" or "gold" ? "w" + h.Key : h.Kind == "run" ? "run " + h.Key : h.Key;
                if (!delays.TryGetValue(h.Kind, out var random)) delays[h.Kind] = random = new Random(seed * 1000 + h.Kind.Sum(c => c));
                int delay = 20 + random.Next(jitterMs + 1);
                g.T += about == "w" + own && h.Kind is "wiz" or "wst" ? -delay : delay;
                for (int floor = 0; floor < 2; floor++)
                {
                    long f = T0 + (long)(HostFloor[floor] * 1000), mine = T0 + (long)(GuestFloor[floor] * 1000);
                    if (h.T <= f && h.T > f - 1500 && h.Kind != "wiz") g.T = h.T + mine - f;    // part of loading the floor
                    else if (h.T > f && g.T < mine)
                    {
                        // Missed it while loading; what lasts is there once loaded.
                        g.T = h.Kind is "item" or "gold" or "hp" or "num" or "sign" or "run" or "mus" or "stay" or "lit" ? mine : -1;
                        if (h.Kind == "hp" && h.Key == "e0") g.T = -1;
                    }
                }
                // A picture comes and goes with its state on the same screen, whatever the way of the news.
                if (h.Kind == "pic")
                {
                    var (before, now) = states.GetValueOrDefault(about, (-1, -1));
                    if (before < 0 || now < 0) continue;
                    long shown = now - before - 10;
                    (g.T, g.F[2], g.F[3], g.F[4]) = (now, N(0.95 * shown / 390), shown.ToString(), shown.ToString());
                    Guest.Add(g);
                    continue;
                }
                if (g.T < 0)
                {
                    if (h.Kind == "wst") states[about] = (states.GetValueOrDefault(about).Now, -1);
                    continue;
                }
                string order = about + (h.Kind == "wiz" || h.Kind == "ene" ? "+" : "");
                g.T = Math.Max(g.T, Math.Max(last.GetValueOrDefault(order), h.Kind == "ene" ? last.GetValueOrDefault(about) : 0));
                last[order] = g.T;
                if (h.Kind == "wst") states[about] = (states.GetValueOrDefault(about, (-1, -1)).Now, g.T);
                Guest.Add(g);
            }
            // The enemy that died meanwhile is not in the world the guest was given.
            Guest.RemoveAll(g => g.T < T0 + 40000 && ((g.Kind is "esp" or "est" or "ene" or "edie" && g.Key == "0") || g.Key == "e0"));
        }

        internal string HostText() => Text("host", "0", Host, t => t, new List<Ev>());

        /// <summary>The guest's file: stamped with its own clock plus its estimate of the offset, as the recorder does.</summary>
        internal string GuestText()
        {
            var random = new Random(7);
            long connected = T0 + (long)(ConnectedAt * 1000);
            var estimates = new List<(long From, long Offset)>();
            var clks = new List<Ev>();
            for (long t = connected, last = Guest.Max(e => e.T); t <= last; t += 2000)
            {
                int rtt = 40 + random.Next(100);
                long offset = GuestClockOffset + (long)((random.NextDouble() - 0.5) * 2 * EstimateErrorMs * (rtt - 40) / 100);
                estimates.Add((t, offset));
                clks.Add(new Ev { T = t, Kind = "clk", Key = "-", F = new[] { offset.ToString(), (TripMs > 0 ? TripMs : rtt + SlowerMs).ToString() } });
            }
            return Text("guest", Slot.ToString(), Guest,
                t => t - GuestClockOffset + estimates[(int)Math.Min(estimates.Count - 1, (t - connected) / 2000)].Offset, clks);
        }

        private string Text(string role, string slot, List<Ev> events, Func<long, long> stamp, List<Ev> clks)
        {
            var text = new StringBuilder("WOLREC 1\n");
            var all = new List<Ev>(clks.Count + events.Count);
            var inOrder = new List<Ev>(events);
            inOrder.ByTime();
            int next = 0;
            foreach (var e in inOrder)
            {
                while (next < clks.Count && clks[next].T <= e.T) all.Add(clks[next++]); // of one moment, the clock first
                all.Add(e);
            }
            all.AddRange(clks.Skip(next));
            void Line(long t, string kind, string key, string[] f)
            {
                text.Append(t).Append('\t').Append(kind).Append('\t').Append(key);
                foreach (string field in f) text.Append('\t').Append(field.Length == 0 ? "-" : field); // as RecordWriter.Text: no recording has an empty field
                text.Append('\n');
            }
            all.RemoveAll(e => clks.Count > 0 && e.T < clks[0].T);
            Line(stamp(all[0].T), "hdr", "-", new[] { role, slot, "1.2.0", "8", Scenario, "2026-12-27T00:00:00Z" });
            foreach (var e in all) Line(stamp(e.T), e.Kind, e.Key, e.F);
            Line(stamp(all[^1].T), "end", "-", Array.Empty<string>());
            return text.ToString();
        }
    }
}

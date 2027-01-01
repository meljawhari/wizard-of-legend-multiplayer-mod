#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    // rooms-*: which rooms belong to which part, and how two screens' floors are compared. Without the game, so
    // that the unit tests can check it. RoomSweepProof does the rest.
    internal static class RoomSweepPlan
    {
        internal const int Halves = 2;

        // The floor of an area, and what the names of its own rooms contain (LayoutGenerator.tierPrefixDict).
        internal static readonly string[][] Areas =
        {
            new[] { "Ice", "_pr_" }, new[] { "Earth", "_fr_" }, new[] { "Fire", "_bl_" }, new[] { "Air", "_sp_" }, new[] { "Lightning", "_li_" },
        };

        internal static int Parts => Areas.Length * Halves;

        internal static string FloorOf(int part) => Areas[part / Halves][0];

        /// <summary>The rooms of one part, 0 to Parts - 1: a half of those that only its area has, and a share of the others.</summary>
        internal static List<string> Part(IEnumerable<string> all, int part)
        {
            var names = all.Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
            var own = names.Where(n => n.Contains(Areas[part / Halves][1])).Where((n, i) => i % Halves == part % Halves);
            var shared = names.Where(n => !Areas.Any(a => n.Contains(a[1]))).Where((n, i) => i % Parts == part);
            return own.Concat(shared).ToList();
        }

        /// <summary>
        /// Of the rooms still to come, those that this attempt at a floor offers the generator. With all of them it can
        /// fail again and again (many have one door), and the game never stops trying: half of them the second time,
        /// then none, which leaves the game's own lists.
        /// </summary>
        internal static List<string> Offer(IEnumerable<string> toCome, int attempt)
        {
            var names = toCome.OrderBy(n => n, StringComparer.Ordinal).ToList();
            return attempt <= 1 ? names : attempt == 2 ? names.Where((n, i) => i % 2 == 0).ToList() : new List<string>();
        }

        /// <summary>One thing that stands on a floor: room and what it is, then its place.</summary>
        internal static string Line(string what, float x, float y) =>
            string.Format(CultureInfo.InvariantCulture, "{0}\t{1:F2}\t{2:F2}", what, x, y);

        /// <summary>What only one of the two has, or has further away than this. Each thing counts once.</summary>
        internal static List<string> Differences(IEnumerable<string> host, IEnumerable<string> guest, float within)
        {
            var mine = guest.Select(Parse).GroupBy(t => t.What).ToDictionary(g => g.Key, g => g.ToList());
            var found = new List<string>();
            foreach (var thing in host.Select(Parse))
            {
                Thing? nearest = null;
                if (mine.TryGetValue(thing.What, out var same))
                    nearest = same.Where(t => thing.Away(t) <= within).OrderBy(t => thing.Away(t)).FirstOrDefault();
                if (nearest == null) found.Add("only host: " + thing);
                else same!.Remove(nearest);
            }
            found.AddRange(mine.Values.SelectMany(left => left).Select(t => "only guest: " + t));
            return found;
        }

        /// <summary>
        /// The enemies of a room that one screen has had. A card brings an enemy that lies there inactive for about a second. An orb whose
        /// summoner dies in that time gets up for one frame of the host's and falls at once, and a guest shows it falling only
        /// (rooms-lightning-2 2026-12-27_22-53-27). So being there counts, not being up.
        /// </summary>
        internal sealed class Seen
        {
            private const float ThereSec = 0.5f; // the other screen must have had it too
            private readonly Dictionary<int, float> _since = new Dictionary<int, float>();

            internal readonly Dictionary<int, string> Kinds = new Dictionary<int, string>();
            /// <summary>One of them could be fought.</summary>
            internal bool AnyLived { get; private set; }

            internal void Look(int id, string kind, bool fallen, bool living, float now)
            {
                if (!_since.ContainsKey(id)) _since[id] = now;
                if (For(id, now) <= ThereSec) return;
                if (!fallen) Kinds[id] = kind;
                AnyLived |= living;
            }

            internal float For(int id, float now) => now - _since[id];
        }

        private sealed class Thing
        {
            public string What = "";
            public float X, Y;

            public float Away(Thing other) => Math.Max(Math.Abs(X - other.X), Math.Abs(Y - other.Y));
            public override string ToString() => string.Format(CultureInfo.InvariantCulture, "{0} at {1:F1},{2:F1}", What, X, Y);
        }

        private static Thing Parse(string line)
        {
            string[] p = line.Split('\t');
            return new Thing { What = p[0], X = float.Parse(p[1], CultureInfo.InvariantCulture), Y = float.Parse(p[2], CultureInfo.InvariantCulture) };
        }
    }
}
#endif

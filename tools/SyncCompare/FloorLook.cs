using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    /// <summary>Compares the tiles of generated floors ("til" records, one for each square of a floor).</summary>
    internal static class FloorLook
    {
        private const int ApartMs = 1000;   // the records of one floor come at once

        private sealed class Floor
        {
            internal long T;
            internal readonly Dictionary<string, Rec> Squares = new Dictionary<string, Rec>();
        }

        internal static void Compare(Recording host, Recording guest, Timeline time, int withinMs, int arriveMs, Action<long, string> report)
        {
            var hosts = FloorsOf(host);
            var guests = FloorsOf(guest);
            for (int i = 0; i < guests.Count; i++)
            {
                var mine = guests[i];
                if (mine.T > time.End || (i + 1 < guests.Count && guests[i + 1].T <= time.Start)) continue;
                var theirs = hosts.LastOrDefault(f => f.T <= mine.T + withinMs);
                if (theirs == null) continue;   // built before the host's recording began
                var squares = theirs.Squares.Keys.Union(mine.Squares.Keys).ToList();
                var wrong = new List<string>();
                var parts = new Dictionary<string, int>();
                foreach (string key in squares)
                {
                    var differs = Differences(theirs.Squares.GetValueOrDefault(key), mine.Squares.GetValueOrDefault(key));
                    if (differs.Count == 0) continue;
                    wrong.Add(key);
                    foreach (string part in differs) parts[part] = parts.GetValueOrDefault(part) + 1;
                }
                if (wrong.Count == 0) continue;
                var first = theirs.Squares.GetValueOrDefault(wrong[0]) ?? mine.Squares[wrong[0]];
                report(Math.Max(mine.T, time.Start), $"the floor looks different on the guest in {wrong.Count} of {squares.Count} squares, "
                    + $"first at {first.Num(0):0}, {first.Num(1):0} "
                    + $"({string.Join(", ", parts.OrderByDescending(p => p.Value).Select(p => $"{p.Key} in {p.Value}"))})");
            }
            for (int i = 0; i < hosts.Count; i++)
            {
                long built = hosts[i].T, until = built + arriveMs;
                bool stayed = i + 1 == hosts.Count || hosts[i + 1].T > until;
                if (built >= time.Start && until <= time.End && stayed
                    && !guests.Any(f => f.T >= built - withinMs && f.T <= until))
                    report(built, $"the host built a floor, the guest never did within {Words.Sec(arriveMs)}");
            }
        }

        // After its place a square has the terrain and each layer drawn there as "name=number". Older
        // recordings have a single number without a name.
        private static List<string> Differences(Rec? host, Rec? guest)
        {
            if (host == null || guest == null) return new List<string> { "tiles on one side only" };
            var a = PartsOf(host);
            var b = PartsOf(guest);
            return a.Keys.Union(b.Keys).Where(name => a.GetValueOrDefault(name) != b.GetValueOrDefault(name)).ToList();
        }

        private static Dictionary<string, string> PartsOf(Rec square) =>
            square.F.Skip(2).Select(f => f.Split('=')).ToDictionary(p => p.Length > 1 ? p[0] : "some layer", p => p[^1]);

        private static List<Floor> FloorsOf(Recording recording)
        {
            var floors = new List<Floor>();
            foreach (var r in recording.Of("til").OrderBy(r => r.T))
            {
                if (floors.Count == 0 || r.T - floors[floors.Count - 1].T > ApartMs) floors.Add(new Floor { T = r.T });
                floors[floors.Count - 1].Squares[r.Key] = r;
            }
            return floors;
        }
    }
}

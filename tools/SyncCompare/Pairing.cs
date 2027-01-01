using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // Which event of the host is which event of the guest. Both lists are in order of time.
    internal static class Pairing
    {
        // As many pairs as possible, each at most `tol` apart and in the same order on both sides; of all ways
        // to do that the one that is closest in time. So a volley that is late, but within the limit, is not
        // taken for the one after it, and a missing event is reported at its own time.
        // lag: how much later the guest usually shows such things. It only decides between ways with equally many pairs.
        internal static List<(T Host, T Guest)> InOrder<T>(List<T> host, List<T> guest, Func<T, long> time, long tol, long lag = 0)
        {
            var pairs = new List<(T, T)>();
            int h = 0, g = 0;
            while (h < host.Count && g < guest.Count)
            {
                // Up to a gap that no pair can span.
                int fromHost = h, fromGuest = g;
                long last = Math.Min(time(host[h]), time(guest[g]));
                while (true)
                {
                    if (h < host.Count && time(host[h]) - last <= tol && (g == guest.Count || time(host[h]) <= time(guest[g]))) last = time(host[h++]);
                    else if (g < guest.Count && time(guest[g]) - last <= tol) last = time(guest[g++]);
                    else break;
                }
                Part(host.GetRange(fromHost, h - fromHost), guest.GetRange(fromGuest, g - fromGuest), time, tol, lag, pairs);
            }
            return pairs;
        }

        /// <summary>Of those of one moment: as many pairs as possible, and of all ways to do that the one with the shortest ways in all, whatever their order. In the
        /// order of the host's.</summary>
        internal static List<(T Host, T Guest)> ByPlace<T>(List<T> host, List<T> guest, Func<T, long> time, Func<T, T, double> off, long tol)
        {
            var guestOf = new int[host.Count];
            Array.Fill(guestOf, -1);
            // One more pair at a time, each time over the shortest chain of changes (Bellman-Ford). A pair, once there, stays one.
            while (true)
            {
                var cost = new double[guest.Count];
                var from = new int[guest.Count]; // the one of the host's that would take it
                Array.Fill(cost, double.MaxValue);
                Array.Fill(from, -1);
                var hostOf = new int[guest.Count];
                Array.Fill(hostOf, -1);
                for (int h = 0; h < host.Count; h++)
                    if (guestOf[h] >= 0) hostOf[guestOf[h]] = h;
                for (bool changed = true; changed;)
                {
                    changed = false;
                    for (int h = 0; h < host.Count; h++)
                    {
                        double start = guestOf[h] < 0 ? 0 : cost[guestOf[h]] == double.MaxValue ? double.MaxValue : cost[guestOf[h]] - off(host[h], guest[guestOf[h]]);
                        if (start == double.MaxValue) continue;
                        for (int g = 0; g < guest.Count; g++)
                        {
                            if (g == guestOf[h] || Math.Abs(time(host[h]) - time(guest[g])) > tol) continue;
                            double to = start + off(host[h], guest[g]);
                            if (to >= cost[g] - 1e-9) continue;
                            (cost[g], from[g], changed) = (to, h, true);
                        }
                    }
                }
                int end = -1;
                for (int g = 0; g < guest.Count; g++)
                    if (hostOf[g] < 0 && cost[g] < double.MaxValue && (end < 0 || cost[g] < cost[end])) end = g;
                if (end < 0) break;
                while (end >= 0)
                {
                    int h = from[end], before = guestOf[h];
                    guestOf[h] = end;
                    end = before;
                }
            }
            var pairs = new List<(T, T)>();
            for (int h = 0; h < host.Count; h++)
                if (guestOf[h] >= 0) pairs.Add((host[h], guest[guestOf[h]]));
            return pairs;
        }

        private static void Part<T>(List<T> host, List<T> guest, Func<T, long> time, long tol, long lag, List<(T, T)> pairs)
        {
            // best[h, g]: pairs and their total distance among the events from h and g on.
            var best = new (int Pairs, long Apart)[host.Count + 1, guest.Count + 1];
            bool Better((int Pairs, long Apart) a, (int Pairs, long Apart) b) =>
                a.Pairs > b.Pairs || (a.Pairs == b.Pairs && a.Apart < b.Apart);
            long Late(int h, int g) => time(guest[g]) - time(host[h]);
            bool Near(int h, int g) => Math.Abs(Late(h, g)) <= tol;
            long Apart(int h, int g) => Math.Abs(Late(h, g) - lag);
            (int Pairs, long Apart) Paired(int h, int g) => (best[h + 1, g + 1].Pairs + 1, best[h + 1, g + 1].Apart + Apart(h, g));

            for (int h = host.Count - 1; h >= 0; h--)
                for (int g = guest.Count - 1; g >= 0; g--)
                {
                    var most = Better(best[h, g + 1], best[h + 1, g]) ? best[h, g + 1] : best[h + 1, g];
                    if (Near(h, g) && !Better(most, Paired(h, g))) most = Paired(h, g);
                    best[h, g] = most;
                }

            for (int h = 0, g = 0; h < host.Count && g < guest.Count;)
            {
                if (Near(h, g) && best[h, g] == Paired(h, g)) pairs.Add((host[h++], guest[g++]));
                else if (best[h, g] == best[h + 1, g]) h++;
                else g++;
            }
        }
    }
}

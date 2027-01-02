using System;
using System.Collections.Generic;

namespace SyncCompare
{
    // At which pace a body plays its pictures is in the time that the whole of one takes there (the last field of "pic"). The air boss's pictures all took 547 ms instead of 683 on both guests, for 7 s,
    // as his entrance had left him the pace of his laugh there and not on the host (EntrancePace, O1303). The limit for the speed of one picture is 25 %, and a quarter faster is 20 % apart: nothing told of it.
    // One picture can be caught by a slow or a stun that comes a moment later here. Three in a row at the same other pace, for a second in all, are no such moment: in the 500 newest runs of
    // 2 January that was the air boss alone, and of 35 other stretches none had more than two pictures.
    internal sealed partial class Comparer
    {
        private const double AnotherPace = 0.08, SamePace = 0.02;
        private const int InARow = 3, PaceOverMs = 1000;

        /// <summary>Tells of an enemy whose pictures go at another pace than on the host for a while.</summary>
        private void TellAnotherPace(string key, List<Shown> host, List<Shown> guest, long within)
        {
            if (key[0] != 'e') return;
            var row = new List<(Shown Host, Shown Guest)>();
            foreach (var g in guest)
            {
                if (g.WholeMs <= StillMs || Nearest(g) is not { } h || h.WholeMs <= StillMs) continue;
                if (row.Count > 0 && Math.Abs(Pace(h, g) / Pace(row[0].Host, row[0].Guest) - 1) > SamePace) Ends();
                if (Math.Abs(Pace(h, g) - 1) > AnotherPace) row.Add((h, g));
            }
            Ends();

            static double Pace(Shown h, Shown g) => h.WholeMs / g.WholeMs;

            Shown? Nearest(Shown g)
            {
                Shown? best = null;
                foreach (var h in host)
                    if (h.Clip == g.Clip && Math.Abs(h.Began - g.Began) <= within && (best == null || Math.Abs(h.Began - g.Began) < Math.Abs(best.Began - g.Began))) best = h;
                return best;
            }

            void Ends()
            {
                double ms = 0;
                foreach (var (h, g) in row) ms += Math.Min(h.GameMs, g.GameMs);
                if (row.Count >= InARow && ms >= PaceOverMs)
                    Report("pic", row[0].Guest.Began, FormattableString.Invariant($"{Entity(key, row[0].Guest.Began)}: {row.Count} pictures in a row, from {row[0].Guest.Clip} on, went at {Pace(row[0].Host, row[0].Guest):0.00} times the host's pace on the guest, for {ms:0} ms"));
                row.Clear();
            }
        }
    }
}

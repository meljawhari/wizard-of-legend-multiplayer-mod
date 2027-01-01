using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // The second fire of a Flame Buster runs after the first and faster, and where it reaches it both burst into a ring of five. The host's picture stood for 114 ms between the two casts, so
    // its second fire set off 106 ms later than on both guests, and the first had flown on for as long: the ring came 1.6 units further along the way (playthrough-earth 2026-12-30_17-08-13,
    // 405.6 s). The guests' had burst 0.15 s before the host's did, so no word can put that right.
    internal sealed partial class Comparer
    {
        private const string Buster = "FlameBuster";

        // Everything that comes with the ring: the five fires, their strikes, the smoke and the sounds. Only if both fires began at the same places on both screens, only as much later as the
        // long picture of that screen lasted, no further than the first fire flies meanwhile, and only what is as far aside as the ring is.
        private bool OfTwoFiresThatMetLater(Rec h, Rec g, int place)
        {
            const double SamePlace = 0.5, Fastest = 16.0 / 1000; // units per ms, as it sets off
            const int LeastMs = 40, PictureMs = 25, Rounding = 5;
            return Rings(_host, h, place).Any(there => Rings(_guest, g, place).Any(here =>
            {
                if (there.Who != here.Who || Apart(there.First, here.First) > SamePlace || Apart(there.Second, here.Second) > SamePlace) return false;
                long hosts = there.Second.T - there.First.T, guests = here.Second.T - here.First.T, late = Math.Abs(hosts - guests);
                var (stood, slow) = hosts > guests ? (_host, there) : (_guest, here);
                if (late < LeastMs || !stood.Hitches(slow.First.T, slow.Second.T).Any(f => f.T <= slow.Second.T + SameFrameMs && f.Num(1) >= late - PictureMs)) return false;
                double x = there.X - here.X, y = there.Y - here.Y;
                return Math.Sqrt(x * x + y * y) <= Fastest * (late + PictureMs) + SamePlace
                    && Math.Sqrt(Math.Pow(h.Num(place) - g.Num(place) - x, 2) + Math.Pow(h.Num(place + 1) - g.Num(place + 1) - y, 2)) <= SamePlace;
            }));

            static double Apart(Rec a, Rec b) => Math.Sqrt(Math.Pow(a.Num(2) - b.Num(2), 2) + Math.Pow(a.Num(3) - b.Num(3), 2));

            static IEnumerable<(string Who, Rec First, Rec Second, double X, double Y)> Rings(Recording game, Rec one, int place)
            {
                const int LastsMs = 300, SeriesMs = 1000, Least = 5;
                const double Beside = 1.5;
                foreach (var fires in Between(game.InOrder("prj"), one.T - LastsMs - SeriesMs, one.T + Rounding).Where(r => r.F[0].StartsWith('w') && r.F[1] == Buster).GroupBy(r => r.F[0]))
                {
                    var all = fires.ToList();
                    for (int i = 2; i + Least <= all.Count; i++)
                    {
                        if (all[i + Least - 1].T - all[i].T > Rounding || all[i].T - all[i - 1].T <= Rounding || all[i - 1].T - all[i - 2].T <= Rounding
                            || all[i].T - all[i - 2].T > SeriesMs || one.T - all[i].T > LastsMs) continue;
                        var ring = all.GetRange(i, Least);
                        double x = ring.Average(r => r.Num(2)), y = ring.Average(r => r.Num(3));
                        if (Math.Sqrt(Math.Pow(one.Num(place) - x, 2) + Math.Pow(one.Num(place + 1) - y, 2)) <= Beside) yield return (fires.Key, all[i - 2], all[i - 1], x, y);
                    }
                }
            }
        }
    }
}

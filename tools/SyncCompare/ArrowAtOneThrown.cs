using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A phantom archer points its drawn bow at its target in each picture until it lets go (PhantomArcher.AimTowardsTarget). From 2.8 units away a blow threw an enemy at 19 units a second just then:
        // the host's arrow went after it, 0.07 s into the throw, and the guest's, whose archer let go 0.05 s sooner, to where it had just begun: -157 and 179 degrees (spells-chaos
        // 2027-01-02_04-40-00, 69.4 s). Only if the same enemy is being struck on both screens, each arrow points at it where its own screen had it as it was let go, both from close by, and the
        // host's enemy was where the guest's arrow went within a moment.
        private bool ArrowAtOneThrownCloseBy(Rec h, Rec g)
        {
            const string Arrow = "PhantomArrow";
            const int LooksMs = 60, StepMs = 10, MomentMs = 150; // the recorder looks at its way up to two pictures after it was let go
            const double Close = 4, Sure = 4, Body = 1, OnItsWay = 0.3; // whole degrees; it aims at the middle of the body
            if (h.Kind != "prj" || h.F[1] != Arrow || g.F[1] != Arrow || h.F[0] != g.F[0] || !h.F[0].StartsWith('w')
                || TurnOf(_host, h) is not { } there || TurnOf(_guest, g) is not { } here || !Says(there) || !Says(here)) return false;
            return _host.ByKey("ene").Keys.Any(enemy => AimedAt(_host, h, there, enemy).Any(a => AimedAt(_guest, g, here, enemy).Any(b => CameBy(enemy, a.T, b.X, b.Y))));

            static IEnumerable<(long T, double X, double Y)> AimedAt(Recording game, Rec arrow, Rec turn, string enemy)
            {
                double way = turn.Num(0) * Math.PI / 180;
                for (long t = Math.Max(arrow.T, turn.T - LooksMs); t <= turn.T; t += StepMs)
                {
                    if (game.InOrder("est", enemy).FindLast(s => s.T <= t)?.F[0] != "Hurt" || PlaceAt(game.InOrder("ene", enemy), t) is not (double x, double y)) continue;
                    double dx = x - arrow.Num(2), dy = y + Body - arrow.Num(3);
                    if (Math.Sqrt(dx * dx + dy * dy) <= Close && Between(Math.Cos(way), Math.Sin(way), dx, dy) <= Sure) yield return (t, x, y);
                }
            }

            bool CameBy(string enemy, long let, double x, double y) => Enumerable.Range(-MomentMs / StepMs, 2 * MomentMs / StepMs + 1).Any(i =>
                PlaceAt(_host.InOrder("ene", enemy), let + i * StepMs) is var (hx, hy) && Math.Sqrt(Math.Pow(hx - x, 2) + Math.Pow(hy - y, 2)) <= OnItsWay);
        }
    }
}

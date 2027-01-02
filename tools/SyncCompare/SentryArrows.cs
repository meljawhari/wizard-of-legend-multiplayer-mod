using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // The arrows of an Air Sentry. Each screen shoots at its enemy where that screen shows it, from half a unit away or two. A guest shows an enemy some hundredths of a second
    // late, and one that is being struck is thrown at 10 to 20 units a second: both arrows began at the same point and flew 49 degrees apart (spells-air 2026-12-29_03-10-53, 256.0 s),
    // and 103 with the enemy 0.4 units away (04-18-39, 254.9 s). The host's way would lead a guest's past it. Each screen records at whom an arrow flies and where that one was ("aims").
    // A wizard the same: in versus one was thrown 0.2 units from where the host had it, half a unit from the orb, and the arrows flew 21 degrees apart (soak-versus-4p 2026-12-30_08-25-10, 1724.6 s).
    internal sealed partial class Comparer
    {
        private bool AimsAtTheEnemyAsShownHere(Rec h, Rec g)
        {
            const string Arrow = "Arrow";
            const double Sure = 4, TooClose = 0.05, Written = 0.015; // degrees; units: written with two digits, nearer than this says no way
            if (h.Kind != "prj" || h.F[1] != Arrow || g.F[1] != Arrow || !h.F[0].StartsWith('w') || h.F[0] != g.F[0]
                || TurnOf(_host, h) is not { } there || TurnOf(_guest, g) is not { } here || !Says(there) || !Says(here)) return false;
            return AimOf(_guest, g) is { } its && (its.Key.StartsWith('e') || its.Key.StartsWith('w')) && FliesAt(its, here)
                && AimsOf(_host, h).Any(a => a.Key == its.Key && FliesAt(a, there) && WasThere(a, its));

            static bool FliesAt(Rec aim, Rec turn)
            {
                // From 0.064 units the two digits alone are 13 degrees: written to 129, flown to 122 (spells-air 2027-01-01_19-53-02, 34.0 s).
                double x = aim.Num(2) - aim.Num(0), y = aim.Num(3) - aim.Num(1), way = turn.Num(0) * Math.PI / 180, far = Math.Sqrt(x * x + y * y);
                return far < TooClose || Between(Math.Cos(way), Math.Sin(way), x, y) <= Sure + Math.Atan(Written / far) * 180 / Math.PI;
            }

            // The guest's place of the enemy is one that the host's had by then, not longer ago than any enemy may be late.
            bool WasThere(Rec told, Rec shown)
            {
                const int StepMs = 20;
                string kind = told.Key.StartsWith('w') ? "wiz" : "ene";
                var path = _host.InOrder(kind, told.Key[1..]);
                bool Near(double x, double y) => Math.Sqrt(Math.Pow(x - shown.Num(2), 2) + Math.Pow(y - shown.Num(3), 2)) <= _rules[kind].Distance;
                if (Near(told.Num(2), told.Num(3))) return true;
                if (PlaceAt(path, told.T) is not var (nowX, nowY)) return false;
                for (int ago = StepMs; ago <= _rules[kind].WithinMs; ago += StepMs)
                    if (PlaceAt(path, told.T - ago) is var (x, y) && Near(told.Num(2) + x - nowX, told.Num(3) + y - nowY)) return true;
                return false;
            }
        }

        private static List<Rec> AimsOf(Recording game, Rec arrow)
        {
            const double Same = 0.05;
            return game.WithinAFrameOf(game.InOrder("aims"), arrow.T)
                .Where(a => Math.Abs(a.Num(0) - arrow.Num(2)) <= Same && Math.Abs(a.Num(1) - arrow.Num(3)) <= Same).ToList();
        }

        private static Rec? AimOf(Recording game, Rec arrow) => AimsOf(game, arrow).FirstOrDefault();

        // Such an arrow flies on and ends at a wall, where it makes a spark and a gust: as far apart as the two ways lead (the same run, 259.8 s: 1.7 units).
        private bool WhereSuchAnArrowEnds(Rec h, Rec g)
        {
            const int FliesMs = 600, FrameMs = 20, OneBeatMs = 60, StaysMs = 400; // it stays where it ended for a moment, and only then is its end written down
            const double Beside = 0.75;
            if (h.F[0] is not ("HitSparkEmitter" or "WindWallHitEffect")) return false;
            var here = Arrows(_guest, g);
            return Arrows(_host, h).Any(a => here.Any(b => Math.Abs(a.T - b.T) <= OneBeatMs && AimsAtTheEnemyAsShownHere(a, b)));

            static List<Rec> Arrows(Recording game, Rec end) => Between(game.InOrder("prj"), end.T - FliesMs, end.T).Where(p => p.F[1] == "Arrow"
                && Between(game.InOrder("went", "p" + p.Key), end.T - FrameMs, end.T + StaysMs).Any(w => Math.Pow(w.Num(0) - end.Num(1), 2) + Math.Pow(w.Num(1) - end.Num(2), 2) <= Beside * Beside)).ToList();
        }
    }
}

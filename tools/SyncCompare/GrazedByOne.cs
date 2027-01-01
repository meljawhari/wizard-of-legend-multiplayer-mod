using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The own wizard's dash began 0.33 units to the left of the host's, which is within the limit, and so did the arrow of its air channel. On its way it grazed something that the host's passed by:
        // a sound, and it flew on (moments-random-fight 2026-12-31_16-34-20, 101.8 s). Only an own shot that both screens have, beside the host's by no more than a shot may be, that flew on after
        // it, and nearer to that place than the host's by no more than that; and nothing broke there on either screen.
        private bool GrazedByAnOwnShotBesideTheHosts(string name, Rec sound)
        {
            const int FliesMs = 1500, MomentMs = 200;
            const double Reach = 1.2, ItsPlace = 1, SameWay = 5, Rounded = 0.1;
            if (!name.StartsWith("Impact", StringComparison.Ordinal) || _guest.Slot == "0") return false;
            string own = "w" + _guest.Slot;
            if (new[] { _host, _guest }.Any(game => new[] { "cos", "hid" }.Any(kind => Between(game.InOrder(kind), sound.T - MomentMs, sound.T + MomentMs)
                .Any(c => c.F[0].EndsWith("BreakEffect", StringComparison.Ordinal) && Off(c, 1) <= ItsPlace)))) return false;
            var hosts = Flown(_host);
            return Flown(_guest).Any(mine => mine.Beside <= Reach && hosts.Any(its => its.Shot.F[1] == mine.Shot.F[1] && Math.Abs(its.Shot.T - mine.Shot.T) <= SameStepMs && Math.Abs(its.Way - mine.Way) <= SameWay
                && Aside(its.Shot, mine.Shot) is var aside && aside <= _rules["prj"].Distance && mine.Beside < its.Beside && its.Beside - mine.Beside <= aside + Rounded));

            double Off(Rec r, int place) => Math.Sqrt(Math.Pow(r.Num(place) - sound.Num(1), 2) + Math.Pow(r.Num(place + 1) - sound.Num(2), 2));
            static double Aside(Rec a, Rec b) => Math.Sqrt(Math.Pow(a.Num(2) - b.Num(2), 2) + Math.Pow(a.Num(3) - b.Num(3), 2));

            // Its way from where it began to where it ended, and how far that place lies beside it. It must have passed there.
            List<(Rec Shot, double Way, double Beside)> Flown(Recording game)
            {
                var all = new List<(Rec, double, double)>();
                foreach (var shot in Between(game.InOrder("prj"), sound.T - FliesMs, sound.T).Where(p => p.F[0] == own))
                {
                    if (game.InOrder("went", "p" + shot.Key).Find(w => w.T >= shot.T) is not { } end || game == _guest && end.T <= sound.T) continue;
                    double x = end.Num(0) - shot.Num(2), y = end.Num(1) - shot.Num(3), far = Math.Sqrt(x * x + y * y);
                    if (far < 1) continue;
                    double atX = sound.Num(1) - shot.Num(2), atY = sound.Num(2) - shot.Num(3), on = (atX * x + atY * y) / far;
                    if (on > 0 && on <= far) all.Add((shot, Math.Atan2(y, x) * 180 / Math.PI, Math.Abs(atX * y - atY * x) / far));
                }
                return all;
            }
        }
    }
}

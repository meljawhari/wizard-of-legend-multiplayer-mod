using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A boss that dashes takes a wizard in its way along, and the guest's own one follows a trip later (BodyShoves.cs of the mod). What its player lets go in that moment leaves from where the
        // wizard is on that screen, and from further along the same way on the host: the air boss took a wizard along at 24 to 34 units a second in the middle of its Fire Arcs, and the second arc began
        // 2.9 units apart, each at its own wizard and with the same way to it (fault-dropout-on-death 2027-01-02_08-25-27 at 120, 77.0 s). No word can come sooner. BodiesOffBy knows wizards that
        // are apart only by the places written every 0.1 s before it, and that was 1.9 of these units. Only what left at the same place of its wizard on both screens, only while an enemy rushed
        // along beside the host's, and only if the guest's stood where the host's had just been and came after it within a trip.
        private bool LetGoAsTheHostsWasTakenAlong(Rec h, Rec g)
        {
            const double Near = 0.75, Beside = 1.5, RushPerMs = 0.012, SameWay = 0.8; // 12 units a second: Shove.RushSpeed of the mod
            if (_guest.Slot == "0" || h.F[0] != "w" + _guest.Slot || Math.Abs(h.T - g.T) > LongestTripMs) return false;
            List<Rec> there = _host.InOrder("wiz", _guest.Slot), here = _guest.InOrder("wiz", _guest.Slot);
            if (PlaceAt(there, h.T) is not var (x, y)) return false;
            if (!Steps(there, h.T - LongestTripMs, h.T).Any(TakenAlong)) return false;

            // Where the guest's wizard was, if what it let go left at the same place of it. Its records are 0.1 s apart too, so anywhere on its way between two of them.
            double ownX = x + g.Num(2) - h.Num(2), ownY = y + g.Num(3) - h.Num(3);
            return Passes(here, g.T, g.T, ownX, ownY) && Passes(there, h.T - LongestTripMs, h.T, ownX, ownY) && Passes(here, g.T, h.T + LongestTripMs, x, y);

            bool TakenAlong((Rec From, Rec To) step)
            {
                if (Way(step) is not var (wayX, wayY, speed) || speed < RushPerMs) return false;
                return _host.Of("ene").Select(r => r.Key).Distinct().Any(id =>
                {
                    var path = _host.InOrder("ene", id);
                    return Steps(path, step.From.T + 1, step.To.T - 1).Any(rush => Way(rush) is var (rushX, rushY, fast) && fast >= RushPerMs && wayX * rushX + wayY * rushY >= SameWay
                        && Math.Max(step.From.T, rush.From.T) is var t && PlaceAt(path, t) is var (bossX, bossY) && PlaceAt(there, t) is var (wizardX, wizardY)
                        && Math.Sqrt(Math.Pow(bossX - wizardX, 2) + Math.Pow(bossY - wizardY, 2)) <= Beside);
                });
            }

            static (double X, double Y, double Speed)? Way((Rec From, Rec To) step)
            {
                double x = step.To.Num(0) - step.From.Num(0), y = step.To.Num(1) - step.From.Num(1), far = Math.Sqrt(x * x + y * y);
                return far > 0 && step.To.T > step.From.T ? (x / far, y / far, far / (step.To.T - step.From.T)) : null;
            }

            static bool Passes(List<Rec> path, long from, long to, double x, double y) =>
                Steps(path, from, to).Any(s => FromTheWay(s.From.Num(0), s.From.Num(1), s.To.Num(0), s.To.Num(1), x, y) <= Near);

            // From one record to the next, all that touch this time.
            static IEnumerable<(Rec From, Rec To)> Steps(List<Rec> path, long from, long to)
            {
                for (int i = Math.Max(1, FirstAtOrAfter(path, from)); i < path.Count && path[i - 1].T <= to; i++)
                    if (path[i].T - path[i - 1].T <= SampleMs) yield return (path[i - 1], path[i]);
            }
        }
    }
}

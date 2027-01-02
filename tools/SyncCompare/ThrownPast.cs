using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // An own shot that met an enemy just as another blow threw it away, so fast that no record of the host's enemy lies where the guest's shot met it.
    internal sealed partial class Comparer
    {
        // For OwnShotMetTheSameOneEarlier. A Chaos Beam threw a knight off at 39 units a second. The guest's own weapon met it at 8.4, 33 ms after that blow; the host's enemy is written at 7.7 and 34 ms later
        // at 9.0, and the host's weapon caught up with it at 11.4 (spells-chaos 2027-01-02_03-54-29, 46.8 s: bursts 3.6 units apart). So the way between two records counts too, but only what
        // one blow threw it along: struck before both bursts, on both screens by the same one, and the place passed after the host's blow and before the host's burst. Without such a blow an enemy may
        // have jumped there, and a place between two records says nothing.
        private bool ThrownPast(string enemy, Rec h, Rec g, Rec met)
        {
            const double BesideTheWay = 0.3;
            var path = _host.InOrder("ene", enemy[1..]);
            var here = Before(_guest, g);
            return Before(_host, h).Where(there => here.Any(b => b.F[2] == there.F[2] && Math.Abs(b.T - there.T) <= LongestTripMs)).Any(blow =>
                path.Zip(path.Skip(1), (a, b) => (From: a, To: b)).Any(step => step.To.T > blow.T && step.To.T <= h.T && step.To.T - step.From.T <= SampleMs
                    && FromTheWay(step.From.Num(0), step.From.Num(1), step.To.Num(0), step.To.Num(1), met.Num(0), met.Num(1)) <= BesideTheWay));

            List<Rec> Before(Recording game, Rec burst) =>
                Between(game.InOrder("hit"), burst.T - LongestTripMs, burst.T - 1).Where(r => r.Key == enemy).ToList();
        }
    }
}

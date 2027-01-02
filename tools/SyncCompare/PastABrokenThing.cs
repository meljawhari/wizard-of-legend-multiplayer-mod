using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // Two of the Chaos Weapons of a guest's own wizard came to a health crystal one after the other. The blast of the first broke it. On the host the second touched it in the very
        // picture in which it broke and burst there; on its player's own screen it came a picture later, found nothing and flew on for the rest of its time, 2.4 units
        // (step-ways 2027-01-02_08-28-01, 55.46 s). That screen is ahead by the way of the press: its weapon had burst before any word of the host's could be there.
        // Only if both set off at one place and flew one way at one pace; if the thing broke on both screens as long after that, to one step of the physics; if the one burst beside
        // it in the very picture in which it broke; and if the other one was past it and in a later picture.
        private bool FlewPastWhatHadJustBroken(Rec h, Rec g)
        {
            const int FliesMs = 600; // a weapon flies for 0.35 s
            const int PhysicsStepMs = 20;
            const double SamePlace = 0.1, SameStart = 0.3, Beside = 1.3, Aside = 0.3, SamePace = 0.1;
            return Burst(_host, h, _guest, g) || Burst(_guest, g, _host, h);

            static bool Burst(Recording at, Rec burst, Recording past, Rec later) => SetsOff(at, burst).Any(a => SetsOff(past, later).Any(b => OneWay(a, burst, b, later)
                && Broken(at, a.T, burst).Any(x => at.SameFrame(x.T, burst.T) && Broken(past, b.T, burst).Any(y => y.F[0] == x.F[0] && Far(x, 1, y, 1) <= SamePlace
                    && Math.Abs((x.T - a.T) - (y.T - b.T)) <= PhysicsStepMs && y.T < later.T && !past.SameFrame(y.T, later.T)))));

            // Its burst has the name of its cast, or that and the name of its element.
            static IEnumerable<Rec> SetsOff(Recording game, Rec burst) => Between(game.InOrder("atk"), burst.T - FliesMs, burst.T - 1)
                .Where(a => a.F[0] == burst.F[0] && burst.F[1].StartsWith(a.F[1], StringComparison.Ordinal) && Far(a, 2, burst, 2) > Beside);

            static bool OneWay(Rec a, Rec burst, Rec b, Rec later)
            {
                double near = Far(a, 2, burst, 2), far = Far(b, 2, later, 2);
                if (Far(a, 2, b, 2) > SameStart || far <= near) return false;
                double x = (later.Num(2) - b.Num(2)) / far, y = (later.Num(3) - b.Num(3)) / far;
                double aside = Math.Abs((burst.Num(2) - b.Num(2)) * y - (burst.Num(3) - b.Num(3)) * x), pace = near / (burst.T - a.T) / (far / (later.T - b.T));
                return aside <= Aside && Math.Abs(pace - 1) <= SamePace;
            }

            static IEnumerable<Rec> Broken(Recording game, long from, Rec burst) => new[] { "cos", "hid" }.SelectMany(kind => Between(game.InOrder(kind), from, from + FliesMs))
                .Where(c => (c.F[0].Contains("BreakEffect", StringComparison.Ordinal) || c.F[0].EndsWith("DebrisEmitter", StringComparison.Ordinal)) && Far(c, 1, burst, 2) <= Beside);

            static double Far(Rec a, int i, Rec b, int j) => Math.Sqrt(Math.Pow(a.Num(i) - b.Num(j), 2) + Math.Pow(a.Num(i + 1) - b.Num(j + 1), 2));
        }
    }
}

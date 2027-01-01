using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // Two kinds of rows where the recordings differ and the games do not: a shot that bounced between its beginning and the recorder's look, and the last moment of a level.
    internal sealed partial class Comparer
    {
        // The Water Bounce was thrown at a wall a step away. The recorder looks at a shot's way about 34 ms after it began: before the bounce on the host, after it on the guest
        // (playthrough-earth 2026-12-29_20-50-34, 377.2 s: 90 degrees against -90; 185.6, 237.4 and 252.0 s).
        // Its whole flight is told by its end: the same shot from the same place ended at the same place at the same age. A ball that flew another way ends elsewhere.
        private bool BouncedBeforeTheLook(Rec h, Rec g)
        {
            const int SameAgeMs = 60, LeastMs = 100;
            const double SamePlace = 0.5, SameEnd = 1, OfItsWay = 0.25;
            if (h.F[1] != "WaterBounce" || g.F[1] != h.F[1] || h.F[0] != g.F[0] || Far(h, 2, g, 2) > SamePlace) return false;
            if (EndOf(_host, h) is not { } there || EndOf(_guest, g) is not { } here) return false;
            double apart = Far(there, 0, here, 0), way = Far(h, 2, there, 0);
            return there.T - h.T >= LeastMs && Math.Abs(there.T - h.T - (here.T - g.T)) <= SameAgeMs && apart <= SameEnd && apart <= OfItsWay * way;
        }

        // The level was over on both screens: wizards and enemies stood still for good, and the next level came within a second. What the host's enemies or its counter of the floor did in that
        // last moment has no more time to reach a guest, and goes with the floor (soak-coop-3p 2026-12-29_22-02-08, 572.5 s: the sixth enemy is counted; 629.2 s: an archer goes back; 1516.5 s: two
        // mages stand). Only if neither world has a sign of life for longer than LeftMs after it, until the next level.
        private bool InTheLastMomentOfALevel(Rec one)
        {
            const int LeftMs = 350, NextWithinMs = 1100, TogetherMs = 300;
            long? Closes(Recording game)
            {
                var next = game.InOrder("scene").Find(s => s.T > one.T);
                return next != null && next.T - one.T <= NextWithinMs && !new[] { "ene", "wiz" }.Any(kind => Between(game.InOrder(kind), one.T + LeftMs, next.T - 1).Any()) ? next.T : null;
            }
            return one.Kind is "est" or "run" && Closes(_host) is { } there && Closes(_guest) is { } here && Math.Abs(there - here) <= TogetherMs;
        }
    }
}

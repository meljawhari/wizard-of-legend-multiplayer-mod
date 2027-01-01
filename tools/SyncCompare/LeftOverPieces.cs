using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The host's game had stood still for a quarter of a second as the round began, so its copy of a guest's wizard was 1.6 units behind as that wizard threw its Frost Chakrams. The three bursts
        // of ice round it were as far off, each on its own. Two of them had another piece of the host's within the limit, so only one was left on each screen, and those two were no pair: they stand on
        // two sides of the wizard, 3.2 units apart (versus-match-air 2026-12-31_17-48-58, 71.4 s). Only effects of one burst: each of the two has its own partner on the other screen, in the frame of
        // the other one of the two, at the very same point of a wizard or an enemy, and both are off by the same way. How far that body may be off is for the rule of the bodies. The blows on two
        // wizards who ran through each other are two bursts (relics-duel-11 2026-12-30_12-44-25, 185.3 s: BlowsOfTwoDashesThatCrossed), and a piece that lies elsewhere has no such partner.
        private bool EachHasItsPartnerBesideABody(Rec h, Rec g, int place)
        {
            const double SamePoint = 0.1;
            if (h.Kind != "cos") return false;
            return Of(_guest, g).Any(mine => BesideABodyThatIsOff(h, mine, place, SamePoint) && Of(_host, h).Any(its => BesideABodyThatIsOff(its, g, place, SamePoint)
                && Math.Abs(mine.Num(place) - h.Num(place) - g.Num(place) + its.Num(place)) <= SamePoint
                && Math.Abs(mine.Num(place + 1) - h.Num(place + 1) - g.Num(place + 1) + its.Num(place + 1)) <= SamePoint));

            List<Rec> Of(Recording game, Rec one) => game.OfItsFrame(game.InOrder("cos"), one.T).Where(r => !ReferenceEquals(r, one) && r.F[0] == one.F[0] && r.F.Length > place + 1).ToList();
        }
    }
}

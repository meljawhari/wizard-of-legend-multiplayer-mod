using System;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The ice of a frost knight's shield breaks at the hand where it was last seen. Struck twice in one moment the knight goes on guard and is stunned a picture or two later, so the
        // guard was drawn on the host and not on the guests, whose ice broke at the hand of the swing before, 1.8 units away (clear-view-cost 2027-01-01_20-49-06, 33.3 s; the guard lasted
        // 19 ms on the host, 26 to 31 on the guests). Only the same knight, at one place on both, and only if its guard was as short as that on both screens.
        private bool IceOfAGuardTooShortToBeSeen(Rec h, Rec g)
        {
            const double SameKnightsPlace = 0.5;
            return h.F[0] == "IcicleBreakEffect" && g.F[0] == h.F[0] && Knight(_host, h) is { } there && Knight(_guest, g) is { } here && there.Key == here.Key
                && Math.Sqrt(Math.Pow(there.Num(0) - here.Num(0), 2) + Math.Pow(there.Num(1) - here.Num(1), 2)) <= SameKnightsPlace;

            // The last place of the knight whose ice it was.
            static Rec? Knight(Recording game, Rec ice)
            {
                const int LongestGuardMs = 50, LooksMs = 500;
                const double HandsReach = 2.1;
                return game.OfItsFrame(game.InOrder("est"), ice.T).Where(s => s.F[0] is "Hurt" or "Dead")
                    .Where(s => game.InOrder("esp").Any(e => e.Key == s.Key && e.F[0] == "FrostKnight" && e.T <= s.T))
                    .Where(s => game.InOrder("est", s.Key).FindLast(before => before.T < s.T) is { } guard && guard.F[0] == "Guard" && s.T - guard.T <= LongestGuardMs)
                    .Select(s => Between(game.InOrder("ene", s.Key), ice.T - LooksMs, ice.T).LastOrDefault())
                    .FirstOrDefault(at => at != null && Math.Sqrt(Math.Pow(at.Num(0) - ice.Num(1), 2) + Math.Pow(at.Num(1) - ice.Num(2), 2)) <= HandsReach);
            }
        }
    }
}

using System;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A Creeping Tendril that has caught somebody leaves drops along its way as it ends, eight for each whole unit: none if that one stood closer than one unit
        // (CreepingTendril.OnDestroy). An enemy stands a little elsewhere on each screen, so one shows the drops and the other does not (spells-water 2026-12-29_02-57-16,
        // 159.8 s: 0.98 units on the host, 1.08 on the guest; 02-49-10, 21.2 s: 0.58 and 1.25). In all eight casts of the two runs the drops went by the length on both.
        // Only if both screens have that tendril and the one that grew from it, and the lengths say so. Where the enemy stands is judged by the rules for enemies.
        private static bool TendrilTooShortForDrops(Rec drops, Recording shown, Recording other)
        {
            const string Drops = "WaterDropTrailEmitter", Tendril = "UseCreepingTendril";
            const int CatchesWithinMs = 60, EndsAfterMs = 100, EndsWithinMs = 400, SameCastMs = 200;
            const double Written = 0.01, OnItsWay = 1.0, SamePlace = 1.0, Most = 1.0; // Written: places have two digits
            if (drops.F[0] != Drops) return false;

            // The attack of one that grew from another is where the other caught somebody.
            double? Length(Recording on, Rec first) => Between(on.InOrder("atk"), first.T, first.T + CatchesWithinMs)
                .FirstOrDefault(a => a != first && a.F[1] == Tendril && a.F[0] == first.F[0]) is { } next ? Far(first, 2, next, 2) : null;

            foreach (var here in Between(shown.InOrder("atk"), drops.T - EndsWithinMs, drops.T - EndsAfterMs).Where(a => a.F[1] == Tendril))
            {
                if (!(Length(shown, here) is { } length) || length < 1 - Written || Far(here, 2, drops, 1) > length + OnItsWay) continue;
                foreach (var there in Between(other.InOrder("atk"), here.T - SameCastMs, here.T + SameCastMs).Where(a => a.F[1] == Tendril && a.F[0] == here.F[0]))
                    if (Far(there, 2, here, 2) <= SamePlace && Length(other, there) is { } less && less < 1 + Written && length - less <= Most) return true;
            }
            return false;
        }
    }
}

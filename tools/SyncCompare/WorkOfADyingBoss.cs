using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The ice queen's two blizzards sound (BlizzardLoop) as their first strike ends, about 264 ms after they were made (Blizzard.FixedUpdate), and go with her. On the host she died 331 ms after she had
        // made them. The guest had begun her attack 114 ms later, as news of a state take longer than that of a death, and there she died 226 ms after it: the sound was not due yet
        // (boss-sync 2027-01-02_14-05-44, second recording, 18.4 s). OfAnAttackThatDeathCutSooner knows that, but only for a sound beside the enemy; the blizzards had flown 3.8 and 6.3 units from her.
        // So a sound counts as that of her attack too if it lies on the way of a thing that this attack made on both screens, at one place, and that went with her on both, and only if the guest's thing
        // was younger at her death than the host's was as it sounded.
        private bool OfWhatItHadMade(Rec sound, Rec began, Rec died, Rec copyBegan, Rec copyDied)
        {
            const int GoesWithItMs = 150;
            const double SamePlace = 0.1, OnItsWay = 0.1;
            IEnumerable<Rec> Made(Recording game, Rec from, long until, Rec death) => Between(game.InOrder("atk"), from.T, until + 1)
                .Where(a => a.F[1] == from.F[0] && EndOf(game, a) is { } end && end.T >= death.T && end.T - death.T <= GoesWithItMs);
            return Made(_host, began, sound.T, died).Any(its => EndOf(_host, its) is { } end
                && OffTheWay(sound.Num(1), sound.Num(2), its.Num(2), its.Num(3), end.Num(0), end.Num(1)) <= OnItsWay
                && Made(_guest, copyBegan, copyDied.T, copyDied).Any(copy => Off(copy, 2, its, 2) <= SamePlace && copyDied.T - copy.T < sound.T - its.T));
        }
    }
}

using System;
using System.Collections.Generic;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The flight of a leaping wizard is written down without its owner, as an attack with the name of its body, so the rule for strikes of a cast that the host's blow was before (CastIntoAStun)
        // did not know whose it is. A guest's own Wind Slam leapt off 2 ms before the word of the blow that had met the host's wizard as the press was on its way (moments-random-versus
        // 2027-01-02_11-02-09, 335.6 s); the cast itself was known. Only the leap off, in the frame in which the own cast begins, only if that very blow ends the cast here and the host's wizard never made it.
        private bool OwnLeapIntoAStun(Rec flight)
        {
            if (flight.F[0] != "-" || flight.F[1] != "Player" + _guest.Slot) return false;
            List<Rec> mine = _guest.InOrder("wst", _guest.Slot);
            int i = mine.FindLastIndex(s => IsCast(s) && _guest.SameFrame(s.T, flight.T));
            return i >= 0 && i + 1 < mine.Count && IsStruck(mine[i + 1]) && CastIntoAStun(mine[i].T)
                && !_host.InOrder("wst", _guest.Slot).Exists(s => s.F[0] == mine[i].F[0] && Math.Abs(s.T - mine[i].T) <= SameStepMs);
        }
    }
}

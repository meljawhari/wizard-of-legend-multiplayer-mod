using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A friend's leap landed and struck on a guest's screen 14 ms after the host's wizard had fallen as it came down (the test drops it in that very picture; there is no pit), and 20 ms before the
        // word of that was there (Earth Jump, moments-random-fight 2026-12-31_16-34-20, 246.7 s). For the own wizard CastIntoAStun says it. Only if both leapt together, the host's struck nothing in
        // that leap and ended in a fall, the copy's too, right after its strike and at the same place, and no later than the word of a state takes.
        private bool LandedBeforeTheWordOfItsFall(Rec strike)
        {
            const int FramesMs = 35;
            const double SamePlace = 0.5;
            if (!strike.F[0].StartsWith('w') || strike.F[0] == "w" + _guest.Slot) return false;
            string slot = strike.F[0][1..];
            List<Rec> mine = _guest.InOrder("wst", slot), its = _host.InOrder("wst", slot);
            int g = mine.FindLastIndex(s => s.T <= strike.T);
            if (g < 0 || g + 1 >= mine.Count || mine[g].F[0] != strike.F[1] || mine[g + 1].F[0] != "Fall") return false;
            int h = its.FindIndex(s => s.F[0] == strike.F[1] && Math.Abs(s.T - mine[g].T) <= SameStepMs);
            if (h < 0 || h + 1 >= its.Count || its[h + 1].F[0] != "Fall") return false;
            long fell = its[h + 1].T, told = mine[g + 1].T;
            return strike.T >= fell - FramesMs && told - strike.T <= FramesMs && told - fell <= _rules["wst"].GlimpseMs + RoundTrip(fell)
                && PlaceAt(_host.InOrder("wiz", slot), fell) is var (x, y) && Math.Sqrt(Math.Pow(x - strike.Num(2), 2) + Math.Pow(y - strike.Num(3), 2)) <= SamePlace
                && !Between(_host.InOrder("atk"), its[h].T, fell + FramesMs).Any(a => a.F[0] == strike.F[0] && a.F[1] == strike.F[1]);
        }
    }
}

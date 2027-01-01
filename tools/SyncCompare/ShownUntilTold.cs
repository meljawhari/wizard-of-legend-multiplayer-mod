using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The own wizard began a cast in the frame in which the word of a blow came, 4 ms before it was read; the host had struck it 9 ms before and refused the cast. Thunder Drop lays its field, its
        // mark and its bolt as it begins, before there is any attack by which OfAStoppedCast could know it, and its end takes the field away (moments-random-fight 2026-12-31_16-34-20, 43.3 s).
        // Only for Thunder Drop, and only what it shows so: its field, no further off than it leaps, and up to two frames later what lies at the wizard.
        private bool OfACastThatTheBlowMetAsItBegan(Rec shown)
        {
            const int BlowMs = 35;
            const double OnIt = 0.5, Leaps = 6; // it leaps 5.5 units (jumpRange)
            const string Drop = "UseThunderDrop", Field = "LightningField";
            string own = _guest.Slot;
            var mine = _guest.InOrder("wst", own);
            int c = mine.FindLastIndex(s => _guest.NotAfter(s.T, shown.T) && IsCast(s));
            if (own == "0" || c < 0 || c + 1 >= mine.Count || shown.T - mine[c].T > BlowMs) return false;
            Rec cast = mine[c], blow = mine[c + 1];
            if (cast.F[0] != Drop || !IsBlow(blow) || !_guest.AtMostAFrame(cast.T, blow.T) || !CastIntoAStun(cast.T)) return false;
            if (_host.InOrder("wst", own).Exists(s => s.F[0] == cast.F[0] && Math.Abs(s.T - cast.T) <= SameStepMs)) return false;
            return PlaceAt(_guest.InOrder("wiz", own), shown.T) is var (x, y) && Math.Sqrt(Math.Pow(x - shown.Num(1), 2) + Math.Pow(y - shown.Num(2), 2)) <= (shown.F[0] == Field ? Leaps : OnIt);
        }
    }
}

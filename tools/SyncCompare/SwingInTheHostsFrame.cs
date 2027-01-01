using System;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A held basic arcana swings again as soon as the swing before is over. The host's next one was due while its game stood in one long frame, and the blow that ended the row came as that frame was over: the
        // host's wizard never began it. The copies swung in time and were ended by the same blow (versus-match 2027-01-01_08-05-36, 234.8 s: a frame of 161 ms, the swing due 21 ms into it, both friends'
        // copies swung, and the host "did so in a different order"). Only the same swing right after itself, if the first of the two is on both, if the moment in which the second was due and the host's blow lie in
        // that one frame, and if the same blow ends it here.
        private bool DueInTheHostsLongFrame(Rec swing)
        {
            int glimpse = _rules["wst"].GlimpseMs;
            var here = _guest.InOrder("wst", swing.Key);
            var there = _host.InOrder("wst", swing.Key);
            // Of the two either can be the one without a partner.
            int i = here.IndexOf(swing);
            if (i >= 0 && i + 1 < here.Count && here[i + 1].F[0] == swing.F[0]) i++;
            if (i < 1 || i + 1 >= here.Count || swing.F[0] is "Idle" or "Run" || IsBlow(swing) || here[i - 1].F[0] != swing.F[0] || !IsBlow(here[i + 1])) return false;
            int its = there.FindLastIndex(r => r.F[0] == swing.F[0] && Math.Abs(r.T - here[i - 1].T) <= glimpse);
            if (its < 0 || its + 1 >= there.Count || there[its + 1].F[0] != here[i + 1].F[0]) return false;
            long due = there[its].T + here[i].T - here[i - 1].T, blow = there[its + 1].T;
            return Math.Abs(blow - here[i + 1].T) <= glimpse && _host.Hitches(blow - SameFrameMs, due).Any(f => f.Num(1) >= _rules["feel"].FrameMs && f.T - f.Num(1) <= due);
        }
    }
}

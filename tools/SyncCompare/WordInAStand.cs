using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // The word that a friend's wizard is free leaves with the host's next sending, one of 60 a second. If the host's game stood still in the very frame of that sending, the word left only as
    // that frame was over, or nearly so, and the next blow came right behind it. A copy leaves its stun at that word only (PlayerStateSync.StunEnds), so it had one picture or none to show it.
    internal sealed partial class Comparer
    {
        // versus-match-chaos 2027-01-02_07-35-18, 34.4 s: free for 97 ms, drawn once, then a frame of 82 ms that began 16 ms after it, with the blow in it. Slot 2 had one picture between the
        // two words, slot 1 none. Only standing and walking: a press ends the stun of a copy by itself, so a cast in that time is told. Only if the blow before was here in time,
        // and the next one no later than that and one picture of this guest: else it had the time to show it.
        private bool FreeWhileItsWordWaitedInAStand(FreeTime free, List<Rec> host, Rec first, Rec blow)
        {
            long from = free.First.T, to = free.Again.T, late = first.T - free.Before.T;
            return WordWaitedInAStand(from, to) && late <= TwoOfThemMs + RoundTrip(from) / 2
                && blow.T - to - Math.Max(0, late) <= _guest.UsualPicture(from, Math.Max(to, blow.T))
                && host.Skip(IndexIn(host, free.First)).TakeWhile(r => r != free.Again).All(r => r.F[0] is "Idle" or "Run");
        }

        // All that was left after the next sending lay in one long frame of the host's, or the blow came before the picture after it.
        private bool WordWaitedInAStand(long from, long blow) => blow > from + SendingMs && StoodStillUntilTheBlow(from + SendingMs - SameFrameMs, blow);
    }
}

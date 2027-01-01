using System;
using System.Collections.Generic;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A player's own wizard acts at once and the host's a trip later. So its cast is over that much sooner, and it stands until the blow comes; the host's cast would have been over just as the
        // blow came, and its wizard never stood (versus-match 2027-01-01_08-05-36, 272.0 s: cast 40 ms ahead, 480 ms long on both screens, and 51 ms of standing where 50 is a glimpse). Only the own wizard's
        // stand between a cast and a blow that are pairs, which follow each other directly on the host, and only if the host's cast, as long as the one here, was not over a frame before the blow.
        private bool OverJustBeforeTheBlow(Rec stand, List<Rec> own, Dictionary<Rec, Rec> pairOf, List<Rec> shown)
        {
            const int ToActMs = 50; // a frame to send the press, one to take it, one to act, as in Prevented: a cast further ahead than that has a cause of its own, which its own rule has to name
            int i = IndexIn(own, stand);
            if (stand.Key != _guest.Slot || stand.F[0] is not ("Idle" or "Run") || i < 1 || i + 1 >= own.Count) return false;
            Rec cast = own[i - 1], blow = own[i + 1];
            if (!IsCast(cast) || !IsBlow(blow) || !pairOf.TryGetValue(cast, out var its) || !pairOf.TryGetValue(blow, out var itsBlow)) return false;
            long ahead = its.T - cast.T, due = stand.T + ahead;
            return IndexIn(shown, itsBlow) == IndexIn(shown, its) + 1 && ahead > 0 && ahead <= RoundTrip(cast.T) + ToActMs
                && Math.Abs(blow.T - itsBlow.T) <= LongestTripMs && (due >= itsBlow.T || _host.AtMostAFrame(due, itsBlow.T));
        }
    }
}

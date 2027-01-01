using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A wizard stood in the ice of a boss, and cold met it every 0.1 s: each time the ice began anew. The guest's game stood still for 0.15 s, so two of those blows came in one picture: both numbers, and one ice for the
        // two. The host then had one freeze more, and as they are paired one by one, the last of the series was left over, a second later (ground-aims 2026-12-31_19-49-48, 165.8 s; before it
        // soak-versus-4p 2026-12-30_15-26-47, 1077.2 s, in a picture of 67 ms). Only a series of freezes with nothing between them, on both screens. The numbers tell which blows came: as many and the same ones on both. The guest may lack
        // one freeze for each blow that came in the picture of another, if that picture was as long as the host's blows lay apart, and one ice came of it.
        private bool FrozeOnceForBlowsOfOnePicture(Rec r, List<Rec> allHost, List<Rec> allGuest)
        {
            const string Ice = "Frozen";
            const int IceAfterMs = 60, LagMs = 150, JitterMs = 20;
            if (r.Kind != "wst" || r.F[0] != Ice) return false;
            int from = IndexIn(allHost, r), to = from;
            if (from < 0) return false;
            while (from > 0 && allHost[from - 1].F[0] == Ice) from--;
            while (to + 1 < allHost.Count && allHost[to + 1].F[0] == Ice) to++;
            long begin = allHost[from].T, end = allHost[to].T;
            var guests = Between(allGuest, begin - JitterMs, end + LagMs).ToList();
            guests = guests.SkipWhile(x => x.F[0] != Ice).Reverse().SkipWhile(x => x.F[0] != Ice).Reverse().ToList();
            int lacks = to - from + 1 - guests.Count;
            if (lacks <= 0 || guests.Exists(x => x.F[0] != Ice)) return false;

            var there = Between(_host.InOrder("dmg", "w" + r.Key), begin - JitterMs, end + JitterMs).ToList();
            var here = Between(_guest.InOrder("dmg", "w" + r.Key), begin - JitterMs, end + LagMs).ToList();
            if (there.Count != here.Count || !there.Select(x => x.F[0]).SequenceEqual(here.Select(x => x.F[0]))) return false;
            int together = 0;
            for (int i = 0, next; i < here.Count; i = next)
            {
                for (next = i + 1; next < here.Count && here[next].T == here[i].T;) next++;
                if (next - i < 2) continue;
                long apart = there[next - 1].T - there[i].T;
                bool oneIce = guests.Count(x => x.T >= here[i].T - JitterMs && x.T <= here[i].T + IceAfterMs) == 1;
                if (oneIce && _guest.LongestFrame(there[i].T, here[i].T + IceAfterMs) + JitterMs >= apart) together += next - i - 1;
            }
            return lacks <= together;
        }
    }
}

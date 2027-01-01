using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A friend's copy is out of a light stun and holds their next press until the host has said what came of it. What came with that press waits too, also that the stick was let go: for two pictures the
        // copy showed the run picture, on the spot, where the host's wizard stood (versus-match 2027-01-01_08-05-36, 223.1 s, both friends, 34 ms: that press was made before the blow was seen, PressQueue.WasCutByBlow).
        // That splits one stand into three glimpses, and with the two light stuns around it, which both screens show alike, it counted as a flicker. Only such a run: of another's wizard, right after a
        // stun that the host's has too, over within a glimpse, without a step, and while the host's stands until the copy does too.
        private bool RanOnTheSpot(List<Rec> copy, Rec run, List<Rec> host)
        {
            const double Spot = 0.05; // places are written with two digits
            int glimpse = _rules["wst"].GlimpseMs, i = IndexIn(copy, run);
            if (run.Kind != "wst" || run.Key == _guest.Slot || run.F[0] != "Run" || i < 2 || i + 1 >= copy.Count) return false;
            Rec stand = copy[i - 1], stun = copy[i - 2], after = copy[i + 1];
            if (stand.F[0] != "Idle" || stun.F[0] != "Hurt" || after.F[0] != "Idle" || run.T - stand.T >= glimpse || after.T - run.T >= glimpse) return false;
            int its = host.FindLastIndex(r => r.F[0] == "Hurt" && Math.Abs(r.T - stun.T) <= glimpse);
            if (its < 0 || its + 1 >= host.Count || host[its + 1].F[0] != "Idle" || its + 2 < host.Count && host[its + 2].T <= after.T) return false;
            var way = Between(_guest.InOrder("wiz", run.Key), stand.T, after.T + glimpse).ToList();
            return way.Count > 1 && way.All(w => Math.Abs(w.Num(0) - way[0].Num(0)) <= Spot && Math.Abs(w.Num(1) - way[0].Num(1)) <= Spot);
        }
    }
}

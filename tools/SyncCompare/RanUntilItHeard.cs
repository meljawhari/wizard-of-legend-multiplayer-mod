using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // RanUntilTheReleaseCame the other way round: on a guest's screen, of another player's wizard. That player let go of the stick in the very frame in which the stun ended, so their wizard stood as soon
        // as it was free. The copy was free in the same moment and looked at the stick once before that input was here: one picture of Run, without a step (versus-match 2027-01-01_19-03-43, 173.8 s, slot 0
        // on client3: input 9673 was the last with the stick out, 9674 came 2 ms after that picture had begun; on client2 it was there in time). No screen can know of a release that is still on its way,
        // and a copy that waited after every stun would be late each time. Only a run that is over within a glimpse, and that the very input ended with which the host's stick came to rest as its stun did.
        // A copy that had heard of the release before it ran, or ran on after it, is told as before.
        private bool RanUntilItHeard(List<Rec> copy, Rec run, List<Rec> host)
        {
            const int OneFrameMs = 34, SameNumberMs = 1000; // the numbers of the inputs start over after 18 minutes
            static bool AtRest(Rec stick) => stick.Num(0) == 0 && stick.Num(1) == 0;
            static bool Stuns(Rec state) => state.F[0] is "Hurt" or "Frozen";
            int i = IndexIn(copy, run);
            if (run.Kind != "wst" || run.Key == _guest.Slot || run.F[0] != "Run" || i < 2 || i + 1 >= copy.Count) return false;
            Rec stand = copy[i - 1], stun = copy[i - 2], after = copy[i + 1];
            if (stand.F[0] != "Idle" || !Stuns(stun) || after.F[0] != "Idle" || run.T - stand.T > OneFrameMs || after.T - run.T >= _rules["wst"].GlimpseMs) return false;
            var heard = Between(_guest.InOrder("stick", run.Key), run.T, after.T).FirstOrDefault(AtRest);
            var let = heard == null ? null : _host.InOrder("stick", run.Key).Find(r => AtRest(r) && r.F[2] == heard.F[2] && Math.Abs(r.T - heard.T) <= SameNumberMs);
            if (let == null) return false;
            int freed = host.FindIndex(r => r.F[0] == "Idle" && Math.Abs(r.T - let.T) <= OneFrameMs);
            return freed > 0 && host[freed - 1].F[0] == stun.F[0] && !(freed + 1 < host.Count && host[freed + 1].F[0] == "Run" && host[freed + 1].T <= let.T);
        }
    }
}

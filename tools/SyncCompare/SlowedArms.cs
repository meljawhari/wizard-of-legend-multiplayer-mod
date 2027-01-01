using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        private const string HeldLightning = "BallLightningLoop", LightningCast = "ShootBallLightning";

        // Somebody who holds a ball lightning has it crackle every 0.2 to 0.1 s, from when the arm is up until it is let go. held-casts raises the arm of the guest's own wizard slowly and
        // says so (kind "apart", "arm"): its first crackle comes 0.35 s later in each cast, so there were 4 in place of 7 (2026-12-29_04-33-05: 66 on the host, 40 on the guest).
        // Only the host's, of a cast of that wizard whose arm was slowed, until the guest's first one in that cast. Without one there, all of them count.
        private List<(long From, long To, Rec First)> SlowedArms()
        {
            const int CastApartMs = 200;
            var spans = new List<(long From, long To, Rec First)>();
            foreach (var slow in _guest.InOrder("apart").Where(r => r.Key == "arm"))
            {
                var casts = _guest.InOrder("wst", slow.Num(0).ToString("0"));
                int cast = casts.FindLastIndex(s => s.T <= slow.T);
                if (cast < 0 || casts[cast].F[0] != LightningCast) continue;
                long until = cast + 1 < casts.Count ? casts[cast + 1].T : long.MaxValue;
                var first = _guest.InOrder("snd").Find(s => s.T >= casts[cast].T && s.T < until && s.F[0] == HeldLightning);
                if (first != null) spans.Add((casts[cast].T - CastApartMs, first.T, first));
            }
            return spans;
        }

        // Why: above SlowedArms. Only where a test says that it slowed the arm, so never in play.
        private static bool BeforeTheSlowedArmWasUp(Rec r, List<(long From, long To, Rec First)> slowed) =>
            slowed.Exists(s => r.T >= s.From && r.T < s.To && Math.Abs(r.Num(1) - s.First.Num(1)) <= PartnerUnits && Math.Abs(r.Num(2) - s.First.Num(2)) <= PartnerUnits);
    }
}

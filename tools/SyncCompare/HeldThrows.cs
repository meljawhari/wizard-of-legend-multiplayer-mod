using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        private const string SpinOfAFireBoomerang = "FireSpinLoop", FireBoomerangShot = "FireBoomerang", ThrowsIt = "FlameArcherFireBoomerang";

        // A fire archer's boomerang sounds anew every 0.17 s for as long as it flies. last-shots holds the news of the throw back on the guest (kind "held", with the archer and this very state), so the
        // guest's is made 0.21 s later, and it ends where and when the host says, together with the host's: 7 sounds a throw there and 5 here, 21 and 15 in three throws (last-shots-1 at 120 pictures
        // a second, 2026-12-31_12-32-04 and _15-15-40; at 60 it was 21 and 18, too few to be told). Only the host's of the last part of such a flight, as long as the guest's began later,
        // and only while no other one flew.
        private List<(long From, long To)> ThrowsThatWereHeldBack()
        {
            const int HeldWithinMs = 1000, TogetherMs = 60;
            var spans = new List<(long From, long To)>();
            var hosts = _host.InOrder("prj").FindAll(IsOne);
            foreach (var late in _guest.InOrder("prj").Where(IsOne))
            {
                if (!late.F[0].StartsWith('e') || !_guest.InOrder("held", late.F[0][1..]).Exists(h => h.F[0] == ThrowsIt && h.T <= late.T && late.T - h.T <= HeldWithinMs)) continue;
                var first = hosts.FindLast(p => p.F[0] == late.F[0] && p.T <= late.T && late.T - p.T <= HeldWithinMs);
                if (first == null || EndOf(_host, first) is not { } over || EndOf(_guest, late) is not { } ended || Math.Abs(ended.T - over.T) > TogetherMs) continue;
                if (hosts.Exists(p => p != first && p.T < over.T && (EndOf(_host, p)?.T ?? long.MaxValue) > first.T)) continue;
                spans.Add((over.T - (late.T - first.T), over.T));
            }
            return spans;

            static bool IsOne(Rec shot) => shot.F.Length > 1 && shot.F[1] == FireBoomerangShot;
        }

        // Why: above ThrowsThatWereHeldBack. Only where a test held the throw back, so never in play.
        private static bool AfterTheHeldOneHadNoTime(Rec sound, List<(long From, long To)> spans) => spans.Exists(s => sound.T >= s.From && sound.T <= s.To);
    }
}

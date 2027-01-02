using System;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A guest's spark and sound of a blow at a likeness of ice show at once (ThingHits in the mod: those of a blow that meets the thing here do; whether it breaks is the host's). On the
        // host the likeness had just burst, so nothing was there to strike. Two stood side by side, both burst in one picture on the host, and on the guest the own one 66 ms before the
        // friend's: its burst struck that one (clear-view-versus-who 2027-01-02_04-03-58, 43.5 s, slot 1).
        // A likeness has no id and no record of a blow; it is known by the sound of its burst, IceBreak, a unit below it. Only at the place of one that burst here within a tenth of a second
        // after, and on the host at most one sending before the blow was due there (the same attack, and as long after its making as here), with no such spark or sound there.
        private bool AtALikenessGoneOnTheHost(Rec seen, string name)
        {
            const int SendingMs = 50, LaterMs = 100, StruckMs = 30, TripMs = 200, HadMs = 500;
            const double Below = 1, At = 0.5, SameBurst = 0.1, Reach = 1.5, Own = 0.3;
            if (seen.Kind == "snd" ? !name.StartsWith("Impact", StringComparison.Ordinal) : name != "HitSparkEmitter") return false;
            double x = seen.Num(1), y = seen.Num(2);
            return Between(_guest.InOrder("snd"), seen.T, seen.T + LaterMs).Any(here => here.F[0] == "IceBreak" && Away(here.Num(1) - x, here.Num(2) + Below - y) <= At
                && Between(_guest.InOrder("atk"), seen.T - StruckMs, seen.T).Any(blow => blow.F[0].StartsWith('w')
                    // Not the likeness's own burst, which is at its place.
                    && Away(blow.Num(2) - here.Num(1), blow.Num(3) - here.Num(2) - Below) is > Own and <= Reach
                    && Between(_host.InOrder("atk"), blow.T - TripMs, blow.T + TripMs).Any(due => due.F[0] == blow.F[0] && due.F[1] == blow.F[1]
                        && Away(due.Num(2) - blow.Num(2), due.Num(3) - blow.Num(3)) <= At
                        && Between(_host.InOrder("snd"), due.T + seen.T - blow.T - SendingMs, due.T + seen.T - blow.T).Any(there => there.F[0] == "IceBreak"
                            && Away(there.Num(1) - here.Num(1), there.Num(2) - here.Num(2)) <= SameBurst
                            && !Between(_host.InOrder(seen.Kind), there.T - HadMs, there.T + HadMs).Any(had => had.F[0] == name && Away(had.Num(1) - x, had.Num(2) - y) <= At)))));
        }
    }
}

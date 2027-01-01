using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // ground-aims holds the place of an enemy's attack back from the guest for 0.43 s and says so (kind "apart", "step": "...: overdue"). A copy does not wait for so long. A thunder rogue's stabs once more and three
        // times after that at whom it struck, 0.15 s apart, and the copy came to the second 0.19 to 0.23 s late, and was with the host's again by the last, in every run. The wizard is thrown about by the
        // blows, which are the host's: once it flew on one way, and the stab was 2.5 units from the host's (2027-01-01_12-20-01, 311.6 s).
        // Only in that step, only if both screens have as many stabs of this attack, each of the copy's comes no more than 0.25 s after the host's, and each stands at the same wizard where that one was just then.
        private bool StabbedLateAsItsPlaceWasHeld(Rec h, Rec g)
        {
            const string Stab = "ThunderRogueTeleStrike", Held = ": overdue";
            const int StepMs = 3000, SeriesMs = 700, EarlyMs = 50, LateMs = 250;
            const double Beside = 0.6;
            if (h.F[1] != Stab || g.F[1] != Stab) return false;
            var said = _guest.InOrder("apart").FindLast(r => r.Key == "step" && r.F.Length > 2 && r.F[1] == "1" && r.T <= g.T);
            if (said == null || !said.F[2].EndsWith(Held, StringComparison.Ordinal) || g.T - said.T > StepMs) return false;
            List<Rec> there = Series(_host, h), here = Series(_guest, g);
            if (there.Count != here.Count || !there.Contains(h) || !here.Contains(g)) return false;
            if (Enumerable.Range(0, here.Count).Any(i => here[i].T - there[i].T is < -EarlyMs or > LateMs)) return false;
            return _host.Of("wiz").Select(r => r.Key).Distinct().Any(slot => there.Skip(1).All(s => IsAt(_host, slot, s)) && here.Skip(1).All(s => IsAt(_guest, slot, s)));

            // From the first of them on, which goes to where the wizard stood as the attack began.
            static List<Rec> Series(Recording game, Rec one) => Between(game.InOrder("atk"), one.T - SeriesMs, one.T + SeriesMs).Where(r => r.F[1] == Stab).ToList();

            static bool IsAt(Recording game, string slot, Rec stab) => PlaceAt(game.InOrder("wiz", slot), stab.T) is var (x, y)
                && Math.Sqrt(Math.Pow(stab.Num(2) - x, 2) + Math.Pow(stab.Num(3) - y, 2)) <= Beside;
        }
    }
}

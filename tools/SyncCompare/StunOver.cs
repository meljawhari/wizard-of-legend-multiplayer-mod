using System;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The game shows a sign with a sound over a wizard whose stun is over, but not if the stun ends in the next blow or in death. Each screen counts the stun by its own clock. The host's wizard
        // was struck down 482 ms after the blow before, still in that stun; on its player's own screen it was over after 478 ms, and the word of the last blow came in the very same picture
        // (versus-match-chaos 2027-01-01_07-46-41, 58.9 s: free for 2 ms). Nobody ever saw it free, and it could do nothing. Only if no picture was drawn in between, the sign is over that
        // wizard, and the host's went from the same stun into the same blow. One picture of freedom is told.
        private bool StunOverAsTheNextBlowCame(Rec what)
        {
            const double Beside = 1, Above = 4; // the sign is 2.5 over the wizard
            if (what.F[0] is not ("StunRecoverEmote" or "StunRecover")) return false;
            return WizardsOf(_guest).Any(slot =>
            {
                var here = _guest.InOrder("wst", slot);
                int free = here.FindLastIndex(r => r.F[0] == "Idle" && _guest.SameFrame(r.T, what.T));
                if (free < 1 || free + 1 >= here.Count || here[free - 1].F[0] != "Hurt") return false;
                Rec blow = here[free + 1];
                if (!IsBlow(blow) || !_guest.SameFrame(here[free].T, blow.T) || !IsOver(slot)) return false;
                var there = _host.InOrder("wst", slot);
                return Enumerable.Range(1, Math.Max(0, there.Count - 1)).Any(i => there[i].F[0] == blow.F[0] && there[i - 1].F[0] == "Hurt"
                    && Math.Abs(there[i].T - blow.T) <= CaughtUpMs && Math.Abs(there[i - 1].T - here[free - 1].T) <= CaughtUpMs);
            });

            bool IsOver(string slot) => _guest.OfItsFrame(_guest.InOrder("wiz", slot), what.T).Any(w =>
                Math.Abs(w.Num(0) - what.Num(1)) <= Beside && what.Num(2) - w.Num(1) is > 0 and <= Above);
        }
    }
}

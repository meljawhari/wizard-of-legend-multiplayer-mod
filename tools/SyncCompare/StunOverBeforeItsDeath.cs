using System;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The next of kin of StunOverAsTheNextBlowCame: a tick of fire killed the host's wizard in its stun, and the game lets one die a picture after the blow. On its player's own screen the stun ended by its own
        // clock 19 ms after that tick, with sign and sound, 2 ms before the word of the damage and 17 before the word of the death (versus-match-chaos 2027-01-02_08-14-41, 189.5 s). That screen could not know.
        // Only the player's own wizard, only if the host's went from the same stun into its death and the blow of it had fallen there before the sign came here, and only if the word of the death was in time.
        private bool StunOverBeforeTheWordOfItsDeath(Rec what)
        {
            const double Beside = 1, Above = 4; // the sign is 2.5 over the wizard
            if (what.F[0] is not ("StunRecoverEmote" or "StunRecover")) return false;
            string slot = _guest.Slot;
            var here = _guest.InOrder("wst", slot);
            int free = here.FindLastIndex(r => r.F[0] == "Idle" && _guest.SameFrame(r.T, what.T));
            if (free < 1 || here[free - 1].F[0] != "Hurt") return false;
            int dead = here.FindIndex(free + 1, IsStruck);
            if (dead < 0 || here[dead].F[0] != "Dead") return false;
            var there = _host.InOrder("wst", slot);
            int died = there.FindLastIndex(r => r.F[0] == "Dead" && r.T <= here[dead].T);
            if (died < 1 || there[died - 1].F[0] != "Hurt" || Math.Abs(there[died - 1].T - here[free - 1].T) > CaughtUpMs) return false;
            if (here[dead].T - there[died].T > RoundTrip(what.T) + TwoFramesMs) return false;
            return _host.InOrder("hit", "w" + slot).Exists(hit => hit.T <= what.T && hit.T <= there[died].T && _host.AtMostAFrame(hit.T, there[died].T))
                && _guest.OfItsFrame(_guest.InOrder("wiz", slot), what.T).Any(w => Math.Abs(w.Num(0) - what.Num(1)) <= Beside && what.Num(2) - w.Num(1) is > 0 and <= Above);
        }
    }
}

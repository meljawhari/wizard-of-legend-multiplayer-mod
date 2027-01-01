using System.Linq;

namespace SyncCompare
{
    // The last blow of a friend's Blazing Blitz, struck on a guest while the news that its target had died was on the way: nobody could tell the guest then.
    internal sealed partial class Comparer
    {
        // Both wizards had gone to their last blow. The host's target was killed by somebody else 0.02 s before that blow was due, so the game left it out; the guest's struck 3 ms before the
        // death and the last of the health came, in one message (playthrough-earth 2026-12-30_17-08-13, 685.6 s, slot 1's screen; slot 2's heard of it in time). To wait for the
        // news with every last blow would make all of them late. Only if the host's shows the last blow's picture before that death: one that goes to it at a target that the host's knows as dead
        // is a fault (927.5 s of the same run, BLITZBODY). Only by a target beside the blow, and only if the guest had not heard that its health was gone.
        private bool LastBlowBeforeTheDeath(Rec blow)
        {
            const string Blitz = "UseBlazingBlitz";
            const double Beside = 2.0; // the flame rises a unit in front of the wizard, the target stands at it
            if (!blow.F[0].StartsWith('w') || blow.F[1] != Blitz) return false;
            string slot = blow.F[0].Substring(1);
            foreach (var died in Between(_host.InOrder("est"), blow.T - LongestTripMs, blow.T).Where(s => s.F[0] == "Dead"))
            {
                var heard = _guest.InOrder("est", died.Key).FirstOrDefault(s => s.F[0] == "Dead" && s.T >= died.T);
                if (heard == null || heard.T < blow.T || heard.T - died.T > LongestTripMs) continue;
                if (Between(_guest.InOrder("hp", "e" + died.Key), died.T, blow.T).Any(h => h.F[0] == "0")) continue;
                var stood = _guest.InOrder("ene", died.Key).LastOrDefault(e => e.T <= heard.T);
                if (stood == null || System.Math.Abs(stood.Num(0) - blow.Num(2)) > Beside || System.Math.Abs(stood.Num(1) - blow.Num(3)) > Beside) continue;
                var shown = _host.InOrder("wiz", slot).LastOrDefault(w => w.T <= died.T);
                if (shown != null && shown.F.Length > 5 && shown.F[3] == Blitz && shown.F[5].StartsWith("PBAoE")) return true;
            }
            return false;
        }
    }
}

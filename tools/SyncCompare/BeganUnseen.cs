using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The recorder calls a picture begun again once it stands 0.02 rounds before where it stood (LookWatch.Back). In a slow motion half a second can be less than that: two blows on a frost archer
        // set its picture back on every screen, and on one guest, whose time went at a hundredth of its speed, it had gone 5 ms of 417 until then. So that guest wrote down one picture of 787 ms that
        // went on through both blows (moments-random-fight 2026-12-31_18-38-05, 297.3 s). The record itself says that it was set back: 91 ms of the game's time went by in it, and it stood at 75.
        // Only an enemy that was struck again on both screens in the same moment, only while the time was slow on both from the beginning of the longer picture on, and only if that picture lacks some
        // of its time.
        // A wizard the same way, and there the blows have numbers: the picture began with one that stunned it, and the other screen had that very one, too, in the middle of its longer picture. Less time is
        // lost there, as its picture is the shorter one: the signature of a guest stopped the time 6 ms after a blow on its own screen and 52 ms after it on the host's. At the next one, 0.43 s on, the
        // picture had gone 5 ms of 250 there and 53 on the host (moments-random-versus 2027-01-02_12-19-48, 136.9 s: 98 ms went by in it, and it stood at 92). More than the writing can hide is enough:
        // of 81,000 such pictures outside of slow motions none lacked 3 to 5 ms.
        private bool BeganAgainUnseen(string key, Shown one, List<Shown> others, bool onGuest)
        {
            const int SameBlowMs = 60, LeastLostMs = 10; // where it stood is written to the hundredth: 4 ms of such a picture
            if (key[0] == 'w') return WizardBeganAgainUnseen(key, one, others, onGuest);
            if (key[0] != 'e') return false;
            var (here, there) = onGuest ? (_guest, _host) : (_host, _guest);
            var (slowHere, slowThere) = onGuest ? (_slowGuest.Value, _slowHost.Value) : (_slowHost.Value, _slowGuest.Value);
            var blow = here.InOrder("est", key[1..]).FindLast(s => here.NotAfter(s.T, one.Began));
            if (blow == null || blow.F[0] != "Hurt" || one.Began - blow.T > StillMs || !During(slowHere, one.Began, one.Began)) return false;
            return others.Exists(o => o.Clip == one.Clip && o.From == 0 && o.WholeMs > 0 && o.GameMs - o.Rounds * o.WholeMs >= LeastLostMs
                && there.InOrder("est", key[1..]).Exists(s => s.F[0] == "Hurt" && Math.Abs(s.T - blow.T) <= SameBlowMs && s.T > o.Began + StillMs && s.T < o.R.T - StillMs && During(slowThere, o.Began, s.T)));

        }

        private bool WizardBeganAgainUnseen(string key, Shown one, List<Shown> others, bool onGuest)
        {
            const int RowsMs = StillMs / 4; // what the rows of one moment lie apart
            const double HalfAHundredth = 0.005, WrittenMs = 2;
            var (here, there) = onGuest ? (_guest, _host) : (_host, _guest);
            var (slowHere, slowThere) = onGuest ? (_slowGuest.Value, _slowHost.Value) : (_slowHost.Value, _slowGuest.Value);
            var blow = here.InOrder("blow", key[1..]).FindLast(b => here.NotAfter(b.T, one.Began));
            if (blow == null || blow.F[1] != "stuns" || one.Began - blow.T > StillMs || !During(slowHere, one.Began, one.Began)) return false;
            var same = there.InOrder("blow", key[1..]).FindLast(b => b.F[0] == blow.F[0] && b.F[1] == "stuns" && Math.Abs(b.T - blow.T) <= 1000); // the numbers start over
            if (same == null || !there.InOrder("wst", key[1..]).Exists(s => s.F[0] == "Hurt" && Math.Abs(s.T - same.T) <= RowsMs)) return false;
            return others.Exists(o => o.Clip == one.Clip && o.From == 0 && o.WholeMs > 0 && o.GameMs - o.Rounds * o.WholeMs >= HalfAHundredth * o.WholeMs + WrittenMs
                && same.T > o.Began + StillMs && same.T < o.R.T - StillMs && During(slowThere, o.Began + RowsMs, same.T));
        }

        private static bool During(List<(long From, long Ms)> slow, long from, long to) => slow.Exists(s => from >= s.From && to <= s.From + s.Ms);
    }
}

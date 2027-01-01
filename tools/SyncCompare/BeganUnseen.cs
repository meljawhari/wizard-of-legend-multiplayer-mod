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
        private bool BeganAgainUnseen(string key, Shown one, List<Shown> others, bool onGuest)
        {
            const int SameBlowMs = 60, LeastLostMs = 10; // where it stood is written to the hundredth: 4 ms of such a picture
            if (key[0] != 'e') return false;
            var (here, there) = onGuest ? (_guest, _host) : (_host, _guest);
            var (slowHere, slowThere) = onGuest ? (_slowGuest.Value, _slowHost.Value) : (_slowHost.Value, _slowGuest.Value);
            var blow = here.InOrder("est", key[1..]).FindLast(s => here.NotAfter(s.T, one.Began));
            if (blow == null || blow.F[0] != "Hurt" || one.Began - blow.T > StillMs || !During(slowHere, one.Began, one.Began)) return false;
            return others.Exists(o => o.Clip == one.Clip && o.From == 0 && o.WholeMs > 0 && o.GameMs - o.Rounds * o.WholeMs >= LeastLostMs
                && there.InOrder("est", key[1..]).Exists(s => s.F[0] == "Hurt" && Math.Abs(s.T - blow.T) <= SameBlowMs && s.T > o.Began + StillMs && s.T < o.R.T - StillMs && During(slowThere, o.Began, s.T)));

            static bool During(List<(long From, long Ms)> slow, long from, long to) => slow.Exists(s => from >= s.From && to <= s.From + s.Ms);
        }
    }
}

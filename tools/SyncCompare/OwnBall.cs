using System;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The ball of a Water Dash gets its second strength where the dash ends. A fall or ice ended the host's as it began; a guest's own dash ran on until that was told, or to its end, and its ball
        // got it there: up to the 5 units of a dash further on (dash-ball 2027-01-02_00-27-58, 17.0 s). The mod then puts the ball where the host's is (DashEndPlace.cs), and where the balls burst
        // is compared as ever. Only the end of the same cast, before the word of that very end, and no further than a dash goes in the time that it ran longer.
        private bool OwnBallLetGoBeforeTheWord(Rec h, Rec g)
        {
            const string Dash = "WaterDash";
            string who = "w" + _guest.Slot;
            if (_guest.Slot == "0" || g.F[0] != who || g.F[1] != Dash) return false;
            var here = _guest.InOrder("wst", _guest.Slot);
            var there = _host.InOrder("wst", _guest.Slot);
            int own = here.FindLastIndex(s => s.F[0] == Dash && s.T < g.T && !_guest.SameFrame(s.T, g.T)), its = there.FindLastIndex(s => s.F[0] == Dash && s.T <= h.T);
            if (own < 0 || its < 0 || own + 1 >= here.Count || its + 1 >= there.Count || Math.Abs(here[own].T - there[its].T) > LongestTripMs) return false;
            Rec over = here[own + 1], cut = there[its + 1];
            if (cut.F[0] is not ("Fall" or "Frozen") || FirstAfter(_guest, over) != g || FirstAfter(_host, cut) != h) return false;
            Rec? told = over.F[0] == cut.F[0] ? over : over.F[0] == "PlayerSlide" && own + 2 < here.Count && here[own + 2].F[0] == cut.F[0] ? here[own + 2] : null;
            if (told == null || told.T < cut.T || told.T - cut.T > ToldWithin(cut.T)) return false;
            long longer = over.T - here[own].T - (cut.T - there[its].T);
            return longer > 0 && Apart(h, g) <= DashUnitsPerMs * longer;

            // The dash gives the ball that strength as it ends, in one and the same call of the game. That call can take longer than half a picture at 120 a second, so it is told by the order of the
            // lines (all can have one and the same time) and not by "the same picture" (dash-ball 2027-01-02_01-33-24, 16.5 s: 6 ms).
            Rec? FirstAfter(Recording game, Rec end) => game.InOrder("atk").Find(a => a.F[0] == who && a.F[1] == Dash && a.Index > end.Index) is { } first && game.AtMostAFrame(end.T, first.T) ? first : null;
        }
    }
}

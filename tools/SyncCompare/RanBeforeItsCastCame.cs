using System;
using System.Collections.Generic;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // RanUntilThePressCame the other way round: on a guest's screen, of another player's wizard. The host's wizard came out of its stun and cast in its next picture. A press right after a stun waits on a
        // guest until the host has said that its wizard was free (StunnedInput), so the copy, which got up in the same moment, cast 47 ms later. Until then it did what the stick said that it had: it ran
        // (clear-view-versus-who 2027-01-02_07-12-43, 20.2 s, slot 0 on client2: 49 ms, 50 by the common clock, which is no glimpse any more). Only a run between getting up and that same cast, if both got
        // up together out of the same, the host's stood for no more than one picture, and the cast came no later than RanUntilThePressCame lets it. The run is no longer than that, and one picture: by so
        // much sooner than the host's cast the copy may look at the stick.
        private bool RanBeforeItsCastCame(List<Rec> copy, Rec run, List<Rec> host)
        {
            static bool Held(Rec state) => state.F[0] is "Hurt" or "Frozen";
            int i = IndexIn(copy, run);
            if (run.Kind != "wst" || run.Key == _guest.Slot || run.F[0] != "Run" || i < 2 || i + 1 >= copy.Count) return false;
            Rec held = copy[i - 2], stand = copy[i - 1], cast = copy[i + 1];
            if (!Held(held) || stand.F[0] != "Idle" || IsStep(cast) || !IsCast(cast) || !_guest.AtMostAFrame(stand.T, run.T)) return false;

            int up = host.FindIndex(r => r.F[0] == "Idle" && Math.Abs(r.T - stand.T) <= OneFrameMs);
            if (up < 1 || up + 1 >= host.Count || host[up - 1].F[0] != held.F[0]) return false;
            Rec its = host[up + 1];
            long late = cast.T - its.T;
            if (its.F[0] != cast.F[0] || !_host.AtMostAFrame(host[up].T, its.T)) return false;
            if (late < 0 || late > RoundTrip(cast.T) + TwoOfThemMs + OneFrameMs || cast.T - run.T > late + OneFrameMs) return false;
            // It ran by the stick that it had heard of last.
            return _guest.InOrder("stick", run.Key).FindLast(r => r.T <= run.T) is { } stick && (stick.Num(0) != 0 || stick.Num(1) != 0);
        }
    }
}

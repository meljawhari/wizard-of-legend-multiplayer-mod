using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A held button made the host's copy of a wizard cast once more, the word that it was let go came 3 ms later, and the mod ended that cast (kind "xtra", OneTooManyThatEnded). It had cut the swing
        // before it, so the host's wizard stood for the rest of that: 133 ms, until a freeze that came on all screens. Its player and the friend were in the swing until then
        // (moments-random-fight 2026-12-31_16-34-20, 122.5 s). Only this stand, for no longer than a stroke has left, and if the other screen was in the swing before it, begun together, until the same end.
        // In slow motion the rest of a stroke takes eight times as long: 842 ms, until the round was over and the wizard fell on all screens (versus-match-chaos 2027-01-01_06-52-30, 85.0 s). So it is the
        // game's time that counts. Swings of 0.1 s follow each other there: the other screen's is the one that began nearest to it.
        private bool StoodAfterACastTooMany(Recording shown, Recording other, Rec stand)
        {
            const int RestOfAStrokeMs = 350;
            if (stand.F[0] != "Idle" || stand.Key == shown.Slot) return false;
            List<Rec> here = shown.InOrder("wst", stand.Key), there = other.InOrder("wst", stand.Key);
            int i = here.IndexOf(stand);
            if (i < 2 || i + 1 >= here.Count || shown.InOrder("xtra", "w" + stand.Key).Find(x => shown.SameFrame(x.T, stand.T)) is not { } ended) return false;
            Rec swing = here[i - 2], tooMany = here[i - 1], next = here[i + 1];
            if (tooMany.F[1] != ended.F[0] || swing.F[1] != ended.F[0] || GameMsWithTheRamp((shown == _host ? _slowHost : _slowGuest).Value, stand.T, next.T) > RestOfAStrokeMs) return false;
            int k = there.FindAll(s => s.F[1] == swing.F[1] && Math.Abs(s.T - swing.T) <= SameStepMs).OrderBy(s => Math.Abs(s.T - swing.T)).Select(s => there.IndexOf(s)).DefaultIfEmpty(-1).First();
            return k >= 0 && k + 1 < there.Count && there[k + 1].F[0] == next.F[0] && Math.Abs(there[k + 1].T - next.T) <= _rules["wst"].GlimpseMs;
        }
    }
}

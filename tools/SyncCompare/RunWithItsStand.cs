using System.Collections.Generic;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A wizard stood, ran for a moment and stood again, and all of that run lay in one long frame of the other game, where it stood all the time. The second stand then has no partner and is let off
        // (LostInAStall). The run was left alone by that: shorter than a glimpse while its stand was there, it now seemed to last until the next blow, and nobody had it on the other screen
        // (spells-versus-fire-guest 2027-01-02_08-07-12, 185.4 s: 45 ms of running in a frame of 127 ms, in which a garbage collection fell). So the run goes with its stand. Only if
        // LostInAStall explains the run by itself as well, and the other screen has nothing that was taken for it. It is a glimpse that was never told, with or without that frame: nothing else passes by this.
        private bool GoesWithItsStand(List<Rec> all, Rec run, List<Rec> left, List<Rec> other, Recording otherGame, Dictionary<Rec, Rec> pairOf)
        {
            int i = IndexIn(all, run);
            return run.F[0] == "Run" && i > 0 && i + 1 < all.Count && all[i - 1].F[0] == "Idle" && all[i + 1].F[0] == "Idle" && left.Contains(all[i + 1]) && !left.Contains(run)
                && !pairOf.ContainsKey(run) && LostInAStall(all, run, other, otherGame);
        }
    }
}

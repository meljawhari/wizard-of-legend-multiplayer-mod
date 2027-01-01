using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // A picture is written down when it is over, so the last one of a body has no record if the recording ends first. A rogue struck twice on both screens, its picture from 0.40 and 0.1 s later anew
    // from 0.25; the guest's second one still ran at the end, and its first was taken for the host's second: "began at 0.40 on the guest, at 0.25 on the host" (chest-sync 2026-12-30_20-12-36, 132.8 s).
    // That it runs is seen in the samples of the body (kinds "ene" and "wiz"), which name the picture. It takes its place among the pairs, and nothing is said of it.
    internal sealed partial class Comparer
    {
        private const int PictureInSample = 5;

        // The picture of that name which began as the last one written down was over, and was still there at the last look at the body. Null: there is none, or nobody knows, or the other screen has
        // none of that time that lasted as long: one that stands still for good is no such picture.
        private static Shown? StillRuns(Recording game, List<Shown> all, string clip, List<Shown> others, int withinMs)
        {
            if (all.Count == 0) return null;
            var over = all[^1].R;
            string? samples = over.Key[0] switch { 'e' => "ene", 'w' => "wiz", _ => null };
            if (samples == null) return null;
            var since = game.InOrder(samples, over.Key[1..]).Where(s => s.T > over.T).ToList();
            if (since.Count == 0 || since.Exists(s => s.F.Length <= PictureInSample || WithoutSide(s.F[PictureInSample]) != clip)) return null;
            if (!others.Exists(o => Math.Abs(o.Began - over.T) <= withinMs && since[^1].T - over.T <= o.R.T - o.Began + withinMs)) return null;
            return new Shown(new Rec { T = over.T, Index = over.Index, Kind = over.Kind, Key = over.Key, F = new[] { since[0].F[PictureInSample], "0", "0", "0", "0", "0", "0" } });
        }

        private static List<Shown> And(List<Shown> all, Shown? one) => one == null ? all : all.Append(one).ToList();
    }
}

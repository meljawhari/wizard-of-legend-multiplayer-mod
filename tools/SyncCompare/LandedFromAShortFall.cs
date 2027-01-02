using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // Thunder Drop puts one picture to 0.20 as the wizard falls, to 0.375 as it lands and, once it is past 0.6, back to that (Player.UseThunderDrop.Update, iltool). A fall of the usual length
    // brings the picture to 0.45 or so, and the landing sets it back: a new piece in the recording. Did a long frame take a part of the fall, the picture had not come as far yet, and the landing
    // sets it on or hardly back: one piece. So one screen has 0.20 and 0.38, the other 0.20 alone, and the landing was held against the fall (spells-versus-lightning-guest at 120 frames
    // 2027-01-02_13-20-37, 218.5 s: a frame of 116 ms on the host until the fall began, the landing 450 and 448 ms after the cast, the burst 413 and 406). SetBackALittle has what is set back by
    // less than one sees and a slow frame at that very moment; here it is 35 ms, and the frame came before the fall.
    // The pieces after the first are left out only if the landing, the burst and the end came as long after the cast on both screens and the long frame explains what is missing of the fall.
    internal sealed partial class Comparer
    {
        private const string FallsAndLands = "UseThunderDrop";
        private const double FallsFrom = 0.2, LandsFrom = 0.375, StandsFrom = 0.6, WrittenLike = 0.0051; // written with two digits

        /// <summary>The pieces of `here` that the other screen had within its fall.</summary>
        private List<Shown> LandedFromAShortFall(string key, List<Shown> here, Recording game, List<Shown> there, Recording other, long within)
        {
            var swallowed = new List<Shown>();
            if (key[0] != 'w') return swallowed;
            for (int i = 0; i < here.Count; i++)
            {
                if (DropFrom(key, here, i, game) is not { } drop || !drop.Exists(p => At(p, LandsFrom))) continue;
                for (int k = 0; k < there.Count; k++)
                {
                    if (DropFrom(key, there, k, other) is not { } whole || whole.Exists(p => At(p, LandsFrom)) || !SameLanding(key, drop, game, whole, other, within)) continue;
                    swallowed.AddRange(drop.Skip(1).Where(p => !whole.Exists(w => At(w, p.From))));
                    break;
                }
            }
            return swallowed;
        }

        private static bool At(Shown one, double from) => Math.Abs(one.From - from) <= WrittenLike;

        // The pieces of one fall and its landing, from the one at 0.20 on.
        private static List<Shown>? DropFrom(string key, List<Shown> all, int i, Recording game)
        {
            if (!At(all[i], FallsFrom) || all[i].WholeMs <= 0 || StateIn(game, key, all[i]) is not { } cast || cast.F[0] != FallsAndLands) return null;
            var its = new List<Shown> { all[i] };
            for (i++; i < all.Count && all[i].Again && all[i].Follows && (At(all[i], LandsFrom) || At(all[i], StandsFrom)) && StateIn(game, key, all[i]) == cast; i++) its.Add(all[i]);
            return its;
        }

        private static bool SameLanding(string key, List<Shown> drop, Recording game, List<Shown> whole, Recording other, long within)
        {
            Shown last = drop[^1], otherLast = whole[^1];
            Rec cast = StateIn(game, key, last)!, otherCast = StateIn(other, key, otherLast)!;
            double length = last.WholeMs, rounded = 0.01 * length;
            if (otherLast.WholeMs != length || Math.Abs(otherCast.T - cast.T) > within || whole[0].R.Num(2) < StandsFrom) return false;
            if ((last.R.Num(5) > 0.5) != (otherLast.R.Num(5) > 0.5) || (Math.Abs(last.R.Num(2) - otherLast.R.Num(2)) - 0.01) * length > SameLongMs) return false;
            double Since(Shown one) => one.R.T - (one.R.Num(2) - LandsFrom) * length;
            if (Math.Abs(Since(last) - cast.T - (Since(otherLast) - otherCast.T)) > SameLongMs) return false;
            if (BurstOf(key, game, cast, last) is not { } burst || BurstOf(key, other, otherCast, otherLast) is not { } otherBurst
                || Math.Abs(burst.T - cast.T - (otherBurst.T - otherCast.T)) > SameLongMs) return false;
            // What is missing of the fall went into a long frame of that game, in which the fall began or right before it.
            double missing = drop.Sum(p => p.GameMs) - whole.Sum(p => p.GameMs);
            return missing > 0 && new[] { "slowMs", "hitchMs" }.Any(k => other.Feel(k).Exists(f =>
                f.T - f.Num(1) >= otherCast.T && f.T - f.Num(1) <= whole[0].Began && other.AtMostAFrame(Math.Min(f.T, whole[0].Began), whole[0].Began) && missing <= f.Num(1) + rounded));
        }

        private static Rec? BurstOf(string key, Recording game, Rec cast, Shown last) =>
            game.Of("atk").Find(a => a.T >= cast.T && a.T <= last.R.T && a.F.Length > 1 && a.F[0] == key && a.F[1] == FallsAndLands);
    }
}

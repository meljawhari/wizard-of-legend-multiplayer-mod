using System;
using System.Collections.Generic;

namespace SyncCompare
{
    // The air boss waits for his first twister with a stroke that the game begins anew each time it is past a third, and the throw sets the same one on to its half (AirBossTwisterSlideState.ExecuteSkill,
    // iltool). Where the beginning anew came a frame before the throw, the recorder has two pictures; where the throw came first it has one, as setting on is no new beginning. That one lay nearer to
    // the host's second part than to its first and was held against it (fault-wan-200 at 120 frames 2027-01-02_07-46-55, 70.5 s: 0.00 to 0.34 in 234 ms and 0.50 to 0.61 in 89 on the host, 0.00 to
    // 0.60 in 314 on the guest; the other guest had both parts, as the host). So the two parts are put together before anything is paired, and then start, length and speed of the whole are judged.
    // No name of an attack is asked for: the one picture itself says that it was set on, and from where, as it came farther than its time allows.
    internal sealed partial class Comparer
    {
        /// <summary>Puts two parts of one picture of an enemy together in `all`, if the other screen had it in one piece.</summary>
        private void PutPartsTogether(string key, List<Shown> all, Recording game, List<Shown> others, Recording otherGame, long within)
        {
            if (key[0] != 'e') return;
            for (int i = 1; i < all.Count; i++)
            {
                Shown first = all[i - 1], second = all[i];
                // Before anything is paired: the archer of last-shots-3 2027-01-02_13-07-46 (67.9 s) began its attack anew at once, and the piece from 0.40 on lay nearer to the host's next draw (119 ms)
                // than the guest's own next one did (133), so the two were held against each other: 0.40 against 0.00.
                if (first.R.F[0] == second.R.F[0] && SetToItsArrowsAfterALongFrame(key, first, second, others, game, out double uncounted))
                {
                    all[i - 1] = Together(first, second, uncounted);
                    all.RemoveAt(i--);
                    By(second.R, true, "SetToItsArrowsAfterALongFrame");
                    continue;
                }
                if (!SetOnAfterAGlimpse(first, second) || StateIn(game, key, first) is not { } state || StateIn(game, key, second) != state) continue;
                if (!others.Exists(whole => Math.Abs(whole.Began - first.Began) <= within && StateIn(otherGame, key, whole)?.F[0] == state.F[0] && WasSetOnAlike(whole, first, second))) continue;
                all[i - 1] = Together(first, second);
                all.RemoveAt(i--);
                By(second.R, true, "PutPartsTogether");
            }
        }

        private const int TwoFramesOfAPictureMs = 35;

        // The second part begins farther on than the first one came. So it was drawn from its start in between, and no longer than for two frames: that is in the time of the second part.
        private static bool SetOnAfterAGlimpse(Shown first, Shown second)
        {
            if (!second.Again || first.From != 0 || second.R.F[0] != first.R.F[0] || first.WholeMs <= 0 || second.WholeMs != first.WholeMs) return false;
            double glimpse = second.GameMs - second.Rounds * second.WholeMs;
            return (second.From - first.R.Num(2)) * first.WholeMs > TwoFramesOfAPictureMs && glimpse >= -RoundedMs(first) && glimpse <= TwoFramesOfAPictureMs;
        }

        // It came farther than in its time by what it was set on. Reckoned back from where the second part begins, that was where the first part ends.
        private static bool WasSetOnAlike(Shown whole, Shown first, Shown second)
        {
            if (whole.Clip != first.Clip || whole.From != 0 || whole.WholeMs != first.WholeMs) return false;
            double setOnMs = whole.Rounds * whole.WholeMs - whole.GameMs, fromMs = second.From * first.WholeMs - setOnMs;
            return setOnMs > TwoFramesOfAPictureMs && Math.Abs(fromMs - first.R.Num(2) * first.WholeMs) <= TwoFramesOfAPictureMs
                && Math.Abs(whole.R.Num(2) - second.R.Num(2)) * first.WholeMs <= SameLongMs;
        }

        private static double RoundedMs(Shown one) => 0.01 * one.WholeMs; // how far it was is written with two digits

        // uncountedMs: what the recorder counted for neither of them.
        private static Shown Together(Shown first, Shown second, double uncountedMs = 0)
        {
            static string Text(double value) => value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            var f = (string[])second.R.F.Clone();
            double ms = first.GameMs + second.GameMs + uncountedMs;
            f[1] = first.R.F[1];
            f[3] = Text(ms);
            f[4] = Text(second.R.T - first.Began);
            f[5] = Text(ms > 0 ? (first.R.Num(5) * first.GameMs + second.R.Num(5) * second.GameMs) / ms : second.R.Num(5));
            return new Shown(new Rec { T = second.R.T, Index = second.R.Index, Kind = second.R.Kind, Key = second.R.Key, F = f })
            {
                Began = first.Began, Again = first.Again, State = first.State, AfterState = first.AfterState, Follows = first.Follows, IsFirst = first.IsFirst, Next = second.Next, In = second.In
            };
        }
    }
}

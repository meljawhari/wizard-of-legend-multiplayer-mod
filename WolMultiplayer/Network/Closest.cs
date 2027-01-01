using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>Which of several things the host's word means, when all that tells them apart is their place. Uses no Unity type.</summary>
    internal static class Closest
    {
        /// <summary>Two that stand no farther apart than this are at the same place: there it does not matter which one is meant.</summary>
        internal const float SameSpot = 0.1f;

        /// <summary>A wizard's copy that stands farther from the host's than this is put on the host's place (CopyPath.FarOff), so no thing of its flies farther off.</summary>
        internal const float Alone = CopyPath.FarOff;

        /// <summary>
        /// How far the one meant may be from the host's place. A friend's wizard can stand a few units off, and what it casts flies so much beside: more than
        /// the usual limit. With only one of this owner there is nothing to take it for, so then it may be that far. With several the usual limit stays.
        /// </summary>
        /// <summary>One thing by its number: both have it, and it is the same. Where another number does not rule a thing out, see ArcanaMeets.SeedNumber.</summary>
        internal static bool Same(int here, int meant) => here != 0 && here == meant;

        internal static float Limit(int candidates, float usual) => candidates == 1 ? Math.Max(usual, Alone) : usual;

        /// <summary>The index of the nearest one, or -1: none that fits is nearer than reach.</summary>
        internal static int IndexOf<T>(IList<T> all, Predicate<T> fits, Func<T, double> away, double reach)
        {
            int best = -1;
            for (int i = 0; i < all.Count; i++)
            {
                if (!fits(all[i])) continue;
                double far = away(all[i]);
                if (far >= reach) continue;
                reach = far;
                best = i;
            }
            return best;
        }

        /// <summary>The same, and of several at one place the last in the list.</summary>
        internal static int LastOf<T>(IList<T> all, Predicate<T> fits, Func<T, double> away, double reach)
        {
            int best = -1;
            for (int i = 0; i < all.Count; i++)
            {
                if (!fits(all[i])) continue;
                double far = away(all[i]);
                if (far >= reach || best >= 0 && far > away(all[best])) continue;
                best = i;
            }
            return best;
        }

        /// <summary>
        /// How far the one here is from the one meant: things with a number are told apart by it alone, wherever they stand.
        /// Where one of the two has none (0), by the place.
        /// </summary>
        internal static double Between(int here, int meant, double places) =>
            here == 0 || meant == 0 ? places : here == meant ? 0.0 : double.PositiveInfinity;

        /// <summary>
        /// Things that stand: how far from the host's place the one meant can be. It is the nearest of all here, also when that one is
        /// over or has met nobody. Without this another one near it was taken in its place.
        /// </summary>
        internal static float Reach(float most, IEnumerable<float> distances)
        {
            foreach (float far in distances) most = Math.Min(most, far + SameSpot);
            return most;
        }
    }
}

#if DEBUG
using System.Collections.Generic;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// The strikes of spike-turned: the way that the player's own screen says, and the one in which the copy begins, a quarter further. So each strike is turned, one to a side and the
    /// next away from one: only a strike to a side makes the burst of rock. Uses no Unity type.
    /// </summary>
    internal static class SpikeTurnedPlan
    {
        internal const int Enough = 3, StrikesEach = 16;

        private static readonly int[,] Ways = { { 1, 0 }, { 0, -1 }, { -1, 0 }, { 0, 1 } };

        internal static float X(int strike) => Ways[strike % 4, 0];
        internal static float Y(int strike) => Ways[strike % 4, 1];

        internal static void Quarter(ref float x, ref float y)
        {
            float before = x;
            x = y;
            y = -before;
        }

        /// <summary>How many strikes the copy has to turn to a side, and how many away from one.</summary>
        internal static void Turned(int strikes, out int toSide, out int fromSide)
        {
            toSide = fromSide = 0;
            for (int i = 0; i < strikes; i++)
            {
                float x = X(i), y = Y(i);
                bool side = x != 0f;
                Quarter(ref x, ref y);
                if (side && x == 0f) toSide++;
                else if (!side && x != 0f) fromSide++;
            }
        }
    }
}
#endif

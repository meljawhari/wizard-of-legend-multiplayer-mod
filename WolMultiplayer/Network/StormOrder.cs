using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// The clouds of the great meteor storm: twelve ways, on each second one a cloud close by, and on each one more far off, unless a wall is there. After
    /// them a meteor strikes at the place of each cloud. The game shuffles the list of places and deals the dice by count, so one cloud more or less at a wall
    /// gave every later cloud and all strikes other dice. Here each cloud has a number of its own, and both go by that. Uses no Unity type.
    /// </summary>
    internal static class StormOrder
    {
        internal const int Ways = 12;

        /// <summary>The number of a cloud: 0 to 11 close by, 12 to 23 far off.</summary>
        internal static int NumberOf(int way, bool far) => far ? Ways + way : way;

        /// <summary>The way of a cloud far off, -1 for one close by.</summary>
        internal static int FarWayOf(int cloud) => cloud >= Ways ? cloud - Ways : -1;

        /// <summary>The clouds in the order in which they are struck: the same on every screen, also if one is missing.</summary>
        internal static List<int> Of(int seed, IEnumerable<int> clouds)
        {
            var order = new List<int>(clouds);
            order.Sort((a, b) => Before(seed, a, b) ? -1 : a == b ? 0 : 1);
            return order;
        }

        /// <summary>Where a cloud that was missing belongs among those that are still to be struck.</summary>
        internal static int PlaceFor(int seed, int cloud, IList<int> left)
        {
            int at = 0;
            while (at < left.Count && Before(seed, left[at], cloud)) at++;
            return at;
        }

        /// <summary>Whether two are struck at once.</summary>
        internal static bool Twice(int seed, int strike) => (AttackRolls.RankOf(seed, 100 + strike) & 1) == 0;

        private static bool Before(int seed, int a, int b)
        {
            int first = AttackRolls.RankOf(seed, a), second = AttackRolls.RankOf(seed, b);
            return first != second ? first < second : a < b;
        }
    }
}

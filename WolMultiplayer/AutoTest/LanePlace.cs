#if DEBUG
using System;
using System.Collections.Generic;

namespace WolMultiplayer.AutoTest
{
    // chest-sync: where a barrel can stand and slide without meeting anything. Without the game, for a unit test.
    internal static class LanePlace
    {
        internal struct Lane
        {
            public int X, Y;           // the lower left corner of the tile, 1 unit wide
            public int WayX, WayY;
        }

        private static readonly int[] Ways = { -1, 0, 1, 0, 0, -1, 0, 1 };

        /// <summary>The nearest one from which so many tiles are free one after the other, first with a free tile on either side all along.
        /// No tile of it is closer than keepAway to any of the others, and it starts at most reach units from the place.</summary>
        internal static bool Find(Func<int, int, bool> free, float fromX, float fromY, float reach, int length,
            IList<KeyValuePair<float, float>> others, float keepAway, out Lane lane)
        {
            var known = new Dictionary<long, bool>();
            bool Free(int x, int y)
            {
                long key = ((long)x << 32) ^ (uint)y;
                if (!known.TryGetValue(key, out bool isFree)) known[key] = isFree = free(x, y);
                return isFree;
            }
            int left = (int)Math.Floor(fromX - reach), low = (int)Math.Floor(fromY - reach), across = (int)Math.Ceiling(2f * reach) + 1;
            for (int side = 1; side >= 0; side--)
            {
                float nearest = float.MaxValue;
                lane = default(Lane);
                for (int x = left; x <= left + across; x++)
                    for (int y = low; y <= low + across; y++)
                    {
                        float far = Far(x, y, fromX, fromY);
                        if (far > reach || far >= nearest || !Free(x, y)) continue;
                        for (int w = 0; w < Ways.Length; w += 2)
                        {
                            if (!Fits(Free, x, y, Ways[w], Ways[w + 1], length, side, others, keepAway)) continue;
                            nearest = far;
                            lane = new Lane { X = x, Y = y, WayX = Ways[w], WayY = Ways[w + 1] };
                            break;
                        }
                    }
                if (nearest < float.MaxValue) return true;
            }
            lane = default(Lane);
            return false;
        }

        private static bool Fits(Func<int, int, bool> free, int x, int y, int wayX, int wayY, int length, int side,
            IList<KeyValuePair<float, float>> others, float keepAway)
        {
            for (int step = 0; step < length; step++)
            {
                int atX = x + step * wayX, atY = y + step * wayY;
                for (int beside = -side; beside <= side; beside++)
                    if (!free(atX + beside * wayY, atY + beside * wayX)) return false;
                foreach (var other in others)
                    if (Far(atX, atY, other.Key, other.Value) < keepAway) return false;
            }
            return true;
        }

        private static float Far(int x, int y, float toX, float toY)
        {
            float dx = x + 0.5f - toX, dy = y + 0.5f - toY;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
#endif

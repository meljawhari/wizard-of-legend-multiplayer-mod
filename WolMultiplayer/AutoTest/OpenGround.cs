#if DEBUG
using System;
using System.Collections.Generic;

namespace WolMultiplayer.AutoTest
{
    // For scenarios that need room around the wizards. Uses no Unity type: unit tests.
    internal static class OpenGround
    {
        /// <summary>The nearest place with enough room that can be walked to from (0, 0), or else the one with the most room.</summary>
        /// <param name="reach">Steps from (0, 0) in each direction.</param>
        /// <param name="free">Nothing is in the way of the step from the first place to the second.</param>
        /// <param name="room">Around a place; below 0 = not to be used, but may be crossed.</param>
        internal static void Find(int reach, float enough, Func<int, int, int, int, bool> free, Func<int, int, float> room, out int x, out int y, out float most)
        {
            x = y = 0;
            most = room(0, 0);
            int side = 2 * reach + 1;
            var known = new HashSet<int> { reach * side + reach };
            var next = new Queue<int>(known);
            while (next.Count > 0 && most < enough)
            {
                int at = next.Dequeue(), ax = at % side - reach, ay = at / side - reach;
                float its = room(ax, ay);
                if (its > most) { most = its; x = ax; y = ay; }
                foreach (int way in new[] { 0, 1, 2, 3 })
                {
                    int bx = ax + (way == 0 ? 1 : way == 1 ? -1 : 0), by = ay + (way == 2 ? 1 : way == 3 ? -1 : 0);
                    if (Math.Abs(bx) > reach || Math.Abs(by) > reach || known.Contains((by + reach) * side + bx + reach) || !free(ax, ay, bx, by)) continue;
                    known.Add((by + reach) * side + bx + reach);
                    next.Enqueue((by + reach) * side + bx + reach);
                }
            }
        }
    }
}
#endif

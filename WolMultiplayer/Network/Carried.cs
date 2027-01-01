using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Of things that are all moved by as much, those that must be moved themselves. What hangs on another of them goes along with it, and moved as well it would be twice as far off:
    /// the blow of a Shatter Stone, 0.5 units beside its stone (wall-places-versus 2026-12-29_17-19-32).
    /// </summary>
    internal static class Carried
    {
        internal static bool ByOneOf<T>(HashSet<T> moved, T thing, Func<T, T?> parentOf) where T : class
        {
            for (var up = parentOf(thing); up != null; up = parentOf(up))
                if (moved.Contains(up)) return true;
            return false;
        }

        /// <summary>What a cast made may hang on a thing that the cast holds: then that thing is the one to move. Null if it hangs on none.
        /// The blow of a Shatter Stone tells of itself as it is made, and the stone does not. Moved alone, the blow was taken along once more by the stone, which rises
        /// to the place that was put right (wall-places 2026-12-29_19-04-53, each of the casts in which the word changed anything: 4.00 for 3.00).</summary>
        internal static T? CarrierOf<T>(HashSet<T> held, T thing, Func<T, T?> parentOf) where T : class
        {
            for (var up = parentOf(thing); up != null; up = parentOf(up))
                if (held.Contains(up)) return up;
            return null;
        }
    }
}

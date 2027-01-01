using System;
using UnityEngine;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: where the host's enemy was at a moment of its leap. Start and goal are the same on both screens, and in between
    /// the game moves it evenly. The newest place that was told is up to a message old, in a long leap a whole unit.
    /// </summary>
    internal static class LeapPlace
    {
        // The host's leap can go otherwise, where something is in its way. Then the told place is off the line, or stays behind.
        internal const float Beside = 1f;
        internal const float BehindSec = 0.25f;

        // A wind lancer leaps twice in one attack: straight up, and then down at 35 units a second and more. The host's was killed as it still hung above its
        // start, and a copy one or two pictures ahead struck 3.4 units beside it (playthrough-earth 2026-12-28_17-42-27, 673.2 s). What tells of the
        // end names the host's place, so that one is known. Less than a picture of that speed.
        internal const float NotBegun = 0.3f;

        /// <summary>Where the host's leap ended, it had not set off on the way that the copy is on.</summary>
        internal static bool HadNotSetOff(Vector2 start, Vector2 told)
        {
            float x = told.x - start.x, y = told.y - start.y;
            return x * x + y * y <= NotBegun * NotBegun;
        }

        /// <summary>How much of its leap the host's had done when a blow or a death ended it, 0 to 1.</summary>
        /// <param name="own">How much the copy has done.</param>
        /// <param name="longer">How much longer the host's state ran than the copy's, in seconds; null = not known.</param>
        internal static float ShareAtEnd(float own, float? longer, float flightSec) =>
            Limit(flightSec > 0f ? own + (longer ?? 0f) / flightSec : own);

        /// <param name="share">How much of the leap is done, by the clock.</param>
        /// <param name="bodyLateSec">The body follows the clock by that much.</param>
        /// <param name="told">The newest place of the host's enemy, if there is one.</param>
        /// <param name="cut">A blow or a death ends it, and the told place is from the news of that.</param>
        internal static Vector2 At(Vector2 start, Vector2 goal, float share, float bodyLateSec, float flightSec, Vector2? told, bool cut = false)
        {
            if (cut && told is Vector2 end && HadNotSetOff(start, end)) return start;
            if (flightSec > 0f) share = Limit(share - bodyLateSec / flightSec);
            var worked = Along(start, goal, share);
            if (!(told is Vector2 there)) return worked;
            float leastShare = flightSec > 0f ? Limit(share - BehindSec / flightSec) : 0f;
            // It can have gone on since then, up to the goal.
            var way = goal - start;
            float square = way.x * way.x + way.y * way.y;
            float toldShare = square > 0f ? ((there.x - start.x) * way.x + (there.y - start.y) * way.y) / square : 0f;
            var off = there - Along(start, goal, Math.Max(leastShare, Limit(toldShare)));
            return off.x * off.x + off.y * off.y <= Beside * Beside ? worked : there;
        }

        private static Vector2 Along(Vector2 start, Vector2 goal, float share) =>
            new Vector2(start.x + (goal.x - start.x) * share, start.y + (goal.y - start.y) * share);

        private static float Limit(float share) => Math.Max(0f, Math.Min(1f, share));
    }
}

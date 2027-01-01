using System;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// A phantom archer that has picked a target further away than this dashes nearer first, else it shoots at once. A guest sees
    /// an enemy that moves a little behind, so close to that border the two screens decide differently. Then the guest's
    /// archer waits for the host's word. No Unity types: the unit tests link this file.
    /// </summary>
    internal static class ArcherRange
    {
        internal const float NearestSquared = 80f; // PhantomArcher.Update
        internal const float Sight = 12f;          // PhantomArcher.FindTarget
        internal const float Doubt = 1.2f;         // twice what an enemy that walks (6 units a second) is behind here in 0.1 s

        /// <summary>The game's own comparison.</summary>
        internal static bool IsFar(float x, float y) => x * x + y * y > NearestSquared;

        /// <summary>The host's archer may see it differently: on the other side of the border, or out of sight.</summary>
        internal static bool IsInDoubt(float distance) =>
            Math.Abs(distance - (float)Math.Sqrt(NearestSquared)) < Doubt || Math.Abs(distance - Sight) < Doubt;

        /// <summary>Whether a guest's archer picks now or goes on waiting for the host's word. Once it waits, it does so to the end: an enemy
        /// that walked out of the zone meanwhile let it dash, and the host's had shot (shots-apart 2026-12-28_08-32-35).
        /// A dash or a shot cannot be taken back, and the host names each pick, or says that there was none. So it waits as long as an orb, whatever the line: one picture of
        /// 155 ms on the host made the word some 0.02 s later than 0.25 s and the round trip, and three archers dashed whose host's shot (shots-apart-versus 2026-12-31_00-59-22, 275.1 s).</summary>
        /// <param name="longer">HostsWord.Longer: while the host's game stands still it names no pick.</param>
        /// <param name="asksSince">Below 0: it does not wait yet.</param>
        internal static bool GoesOn(ref float asksSince, bool inDoubt, float now, Func<float, float>? longer = null)
        {
            if (asksSince < 0f)
            {
                if (!inDoubt) return true;
                asksSince = now;
            }
            float waited = now - asksSince;
            return waited >= SharedRun.LastWordSec + (longer != null ? longer(waited) : 0f);
        }

        /// <summary>By how much to stretch the way to the target, so that the game's comparison comes out as the host's did.</summary>
        internal static float Stretch(float x, float y, bool hostsIsFar)
        {
            float length = (float)Math.Sqrt(x * x + y * y);
            if (length < 0.01f || IsFar(x, y) == hostsIsFar) return 1f;
            return (float)Math.Sqrt(NearestSquared) * (hostsIsFar ? 1.02f : 0.98f) / length;
        }
    }
}

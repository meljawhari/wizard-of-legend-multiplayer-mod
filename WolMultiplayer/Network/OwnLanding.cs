namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: after a fall the game flies a wizard back in 0.2 s, as far as across the arena. The own one can be there before the
    /// host's, whose place is then still one on the way: it says nothing about where the own wizard should be. Nor does it while
    /// the own one flies: it was thrown back over the pit in each frame of its way (last-shots 2026-12-27_16-54-07, 147.05 s).
    /// Uses no Unity type.
    /// </summary>
    internal sealed class OwnLanding
    {
        internal const float LongestSec = 0.25f; // on top of the round trip: the flight and a slow frame

        private float _until = -1f;

        /// <summary>In the pit, or on its way back.</summary>
        internal static bool IsOnItsWay(string state) => state == "Fall" || state == "TeleToLoc";

        internal void Landed(float now, int rttMs) => _until = now + LongestSec + System.Math.Max(0, rttMs) / 1000f;

        internal void Clear() => _until = -1f;

        /// <param name="flies">The own wizard is on its way back.</param>
        /// <param name="isBack">The host's wizard stands, walks or casts.</param>
        internal bool HostsPlaceIsOld(bool flies, bool isBack, float now)
        {
            if (flies) return true;
            if (_until >= 0f && (isBack || now > _until)) Clear();
            return _until >= 0f;
        }
    }
}

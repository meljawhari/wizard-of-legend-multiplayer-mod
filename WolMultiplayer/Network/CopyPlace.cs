namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: whether the copy of a wizard is where it cannot be by itself. No Unity types: the unit tests link this file.
    /// </summary>
    internal static class CopyPlace
    {
        internal const float FreshSec = 0.1f;  // after that an older place is no measure
        internal const float Same = 0.01f;     // two places of the host's: it did not move
        private const float StandsWithin = 0.1f;
        private const float Room = 1f, Fastest = 12f; // units, units a second: more than any wizard walks

        /// <param name="off">From where it was a frame ago, without what was taken back since, units.</param>
        /// <param name="stands">Neither the host's nor the copy moves.</param>
        /// <param name="since">How long ago that was, seconds.</param>
        internal static bool Strays(float off, bool stands, float since) =>
            since >= 0f && since < FreshSec && off > (stands ? StandsWithin : Room + Fastest * since);
    }
}

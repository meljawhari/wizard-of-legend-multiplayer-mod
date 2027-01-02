#if DEBUG
namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// For how long something has been there without a gap, for a look that waits "three seconds after the arena is there". A time that is noted once
    /// and kept is not enough where a test leaves a place and comes back to the same one: it began in the old arena, which still stood for
    /// a frame as the guest left, and the look came at once in the new one (departure 2027-01-02_04-44-04). Uses no Unity type.
    /// </summary>
    internal sealed class HereFor
    {
        private float _since = -1f;

        /// <summary>Asked in every frame, also while it is not there. In seconds; below 0: it is not there.</summary>
        internal float Sec(bool here, float now)
        {
            if (!here) _since = -1f;
            else if (_since < 0f) _since = now;
            return here ? now - _since : -1f;
        }
    }
}
#endif

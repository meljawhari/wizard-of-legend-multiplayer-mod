#if DEBUG
namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// Before a step tries again: whether all parts of the attack before it are over. A wave runs on for three seconds after its enemy has done with it, and its spikes were
    /// taken for those of the next try: five of six tries were over in the moment in which they began (attack-meets-1 2026-12-29_17-54-13). Uses no Unity type.
    /// </summary>
    internal sealed class LastPart
    {
        /// <summary>Longer than from one part of an attack to its next, and than a guest is behind.</summary>
        internal const float QuietSec = 0.6f;

        private int _parts = -1;
        private float _since;

        /// <summary>Each frame.</summary>
        internal bool IsOver(int parts, float now)
        {
            if (parts != _parts)
            {
                _parts = parts;
                _since = now;
            }
            return now - _since >= QuietSec;
        }
    }
}
#endif

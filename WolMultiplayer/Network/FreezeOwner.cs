namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: whose slow motion runs. A signature freezes the game and eases out for 0.85 s; when the host refused that press, the
    /// slow motion ends at its word, but never another one that has begun meanwhile (a parry, a boss that dies, a hit).
    /// </summary>
    internal sealed class FreezeOwner
    {
        internal const float LongestSec = 1.2f; // real time: 0.35 s held and 0.5 s easing out, and some frames
        private int _slot = -1, _skill;
        private ushort _press;
        private float _at;

        internal void Began(int slot, int skill, ushort press, float now)
        {
            _slot = slot;
            _skill = skill;
            _press = press;
            _at = now;
        }

        /// <summary>Another slow motion began.</summary>
        internal void Other() => _slot = -1;

        /// <summary>The host refused this press. True, once: the slow motion that runs is that cast's and ends.</summary>
        internal bool Refused(int slot, int skill, ushort press, float now)
        {
            if (slot != _slot || skill != _skill || press != _press || now - _at > LongestSec) return false;
            _slot = -1;
            return true;
        }
    }
}

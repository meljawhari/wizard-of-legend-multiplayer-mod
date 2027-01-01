namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: the speed that a gravity field has left the host's wizard with, for the same wizard here. The host's field often
    /// ends first, while this screen's still pulls: then the word waits for the end here, but not for long. Uses no Unity type.
    /// </summary>
    internal struct PullWord
    {
        internal const float KeepSec = 1f;

        private bool _waits;
        private float _x, _y, _saidAt;

        /// <summary>The host's word. True: it counts at once, for nothing pulls here.</summary>
        internal bool Say(float x, float y, bool pulledHere, float now)
        {
            _waits = pulledHere;
            _x = x;
            _y = y;
            _saidAt = now;
            return !pulledHere;
        }

        /// <summary>The field here has ended. The speed after it: the host's if it has been said, else none.</summary>
        internal void End(float now, out float x, out float y)
        {
            bool counts = _waits && now - _saidAt <= KeepSec;
            _waits = false;
            x = counts ? _x : 0f;
            y = counts ? _y : 0f;
        }
    }
}

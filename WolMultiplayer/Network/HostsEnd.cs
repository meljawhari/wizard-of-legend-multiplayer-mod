namespace WolMultiplayer.Network
{
    /// <summary>Guest: something of a wizard is over by its own clock here and waits for the host's word that it is. Uses no Unity type.</summary>
    internal sealed class HostsEnd
    {
        // The host may give it two seconds more in the last frame, and word of that takes a moment. After this the screen goes by itself again,
        // and RunRestore.KeepToTheList puts right what is still different then.
        internal const float WaitSec = 3f;

        private readonly float[] _overSince;

        internal HostsEnd(int slots)
        {
            _overSince = new float[slots];
            Clear();
        }

        internal void Clear()
        {
            for (int slot = 0; slot < _overSince.Length; slot++) _overSince[slot] = -1f;
        }

        /// <summary>It runs (again), or has more left: the next end is a new one.</summary>
        internal void GoesOn(int slot) => _overSince[slot] = -1f;

        /// <summary>Asked in each frame in which it is over here. False: the word never came.</summary>
        internal bool Waits(int slot, float now)
        {
            if (_overSince[slot] < 0f) _overSince[slot] = now;
            return now - _overSince[slot] < WaitSec;
        }
    }
}

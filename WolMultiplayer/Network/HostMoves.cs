namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: when the host put the own wizard somewhere else at once (into a boss room, onto the last arena, beside a pit).
    /// The host counts that in PlayerState. Without the count such a jump looks like a dash that began at another moment, and
    /// was followed 0.25 s later.
    /// </summary>
    internal sealed class HostMoves
    {
        internal const int Counts = 4; // two bits

        // The own screen moves the wizard too, a moment before the host's news or after it. Until then the host's
        // position is the old one, and the wizard went back there for some frames.
        internal const float WaitSec = 0.5f;

        private int _heard = -1;
        private float _heardAt = float.MinValue, _waitsUntil = float.MinValue;

        /// <summary>The count of a state from the host. True: it has moved the wizard since the last one.</summary>
        internal bool Hear(int count, float now)
        {
            bool moved = _heard >= 0 && count != _heard;
            _heard = count;
            if (!moved) return false;
            _heardAt = now;
            _waitsUntil = float.MinValue;
            return true;
        }

        /// <summary>The game has moved the wizard on this screen.</summary>
        internal void MovedHere(float now)
        {
            if (now - _heardAt > WaitSec) _waitsUntil = now + WaitSec;
        }

        /// <summary>The host's position is still that from before the move.</summary>
        internal bool Waits(float now) => now < _waitsUntil;
    }
}

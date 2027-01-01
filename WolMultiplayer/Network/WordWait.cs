namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: how long a copy of a boss waits for the host's word before it aims anew in the middle of an attack. Mostly the word is there before the copy is ready. On a bad line
    /// it is lost now and then, and comes with the second sending.
    /// </summary>
    internal struct WordWait
    {
        private bool _waits;
        private float _since;

        /// <param name="due">The copy would aim now.</param>
        /// <param name="told">The word is here, or none is to come.</param>
        /// <returns>Not yet.</returns>
        internal bool GoesOn(bool due, bool told, float now)
        {
            if (!due || told)
            {
                _waits = false;
                return false;
            }
            if (!_waits)
            {
                _waits = true;
                _since = now;
            }
            if (now - _since < LateAttack.LongestShortSec) return true;
            _waits = false;
            return false;
        }
    }
}

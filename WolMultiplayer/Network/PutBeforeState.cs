namespace WolMultiplayer.Network
{
    /// <summary>
    /// Host: the game puts an enemy elsewhere now, and the state that begins with it (its lunge) comes a frame later. A message between the two told of the new
    /// place in the old state. A guest took that for a way that it had walked: the lunge began 6.8 units from there, without the smoke (last-shots
    /// 2026-12-29_01-26-37, 1179.5 s). So until that state begins, guests hear of the place where it was.
    /// </summary>
    internal struct PutBeforeState
    {
        /// <summary>Longer than any wait for the next frame. The state may never come, as when the clone is taken away.</summary>
        internal const float LongestSec = 0.25f;

        private bool _put;
        private byte _state;
        private float _x, _y, _until;

        /// <param name="state">The number of the state that it was in.</param>
        internal void Put(float fromX, float fromY, byte state, float now)
        {
            // Put twice before the state came: the first place is the one that guests know.
            if (_put && _state == state && now < _until) return;
            _put = true;
            _state = state;
            _x = fromX;
            _y = fromY;
            _until = now + LongestSec;
        }

        /// <summary>Whether guests still hear of the old place, and which that is.</summary>
        internal bool IsAhead(byte state, float now, out float x, out float y)
        {
            _put = _put && _state == state && now < _until;
            x = _x;
            y = _y;
            return _put;
        }
    }
}

namespace WolMultiplayer.Network
{
    /// <summary>
    /// The dances of friends' ghosts, as their own screens say. A tap makes a dance of one or two frames, and its beginning and its end can be read in one frame here: the ghost looks at it only in
    /// between, so it stood while its own player saw it hum (moments-random 2026-12-31_19-10-36, 244.2 s). So a dance that has begun is there for two looks at least: the first lets the
    /// ghost begin, the second makes the notes. A ghost that does not look soon has missed it.
    /// </summary>
    internal sealed class ToldDances
    {
        internal const int LooksAtLeast = 2;
        internal const float WaitsSec = 0.5f;

        private readonly bool[] _dances;
        private readonly int[] _owes;      // looks that the dance is still to be there for
        private readonly float[] _until;

        internal ToldDances(int slots)
        {
            _dances = new bool[slots];
            _owes = new int[slots];
            _until = new float[slots];
        }

        /// <summary>The word comes every second as long as the dance lasts; only the first is a beginning.</summary>
        internal void Say(int slot, bool dances, float now)
        {
            if (dances && !_dances[slot]) _owes[slot] = LooksAtLeast;
            _dances[slot] = dances;
            _until[slot] = now + WaitsSec;
        }

        /// <summary>The ghost asks whether it dances.</summary>
        internal bool Asks(int slot, float now)
        {
            if (slot < 0 || slot >= _dances.Length) return false;
            bool owed = _owes[slot] > 0 && now <= _until[slot];
            if (_owes[slot] > 0) _owes[slot]--;
            return _dances[slot] || owed;
        }

        internal void Forget(int slot)
        {
            _dances[slot] = false;
            _owes[slot] = 0;
            _until[slot] = 0f;
        }

        internal void Clear()
        {
            for (int slot = 0; slot < _dances.Length; slot++) Forget(slot);
        }
    }
}

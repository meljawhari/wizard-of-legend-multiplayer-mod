namespace WolMultiplayer.Network
{
    /// <summary>
    /// Host: whose random build is still to come, by slot. Every player rolls its own, so who loses the connection before that comes back without one: the host had
    /// taken the relics off already. It stays owed as long as the place is kept, and who comes back to that place rolls then. Uses no Unity type.
    /// </summary>
    internal sealed class OwedBuilds
    {
        private readonly bool[] _awaits, _owed;

        internal OwedBuilds(int slots)
        {
            _awaits = new bool[slots];
            _owed = new bool[slots];
        }

        internal bool Awaits(int slot) => _awaits[slot];

        /// <summary>The builds are given out. here: its player is connected.</summary>
        internal void GivenOut(int slot, bool here)
        {
            _awaits[slot] = here;
            _owed[slot] = !here;
        }

        /// <summary>relicCame: its roll was here already, and only its wizard was not; then it gets that one.</summary>
        internal void Left(int slot, bool relicCame)
        {
            if (!_awaits[slot] || relicCame) return;
            _awaits[slot] = false;
            _owed[slot] = true;
        }

        /// <summary>It is back in the run. inForce: that run still is one with random builds. True: it is to roll now.</summary>
        internal bool Back(int slot, bool inForce)
        {
            bool rolls = _owed[slot] && inForce;
            _owed[slot] = false;
            if (rolls) _awaits[slot] = true;
            return rolls;
        }

        internal void Done(int slot) => _awaits[slot] = false;

        /// <summary>The place is free for anybody.</summary>
        internal void Forget(int slot) => _awaits[slot] = _owed[slot] = false;
    }
}

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: the portal in which a wizard comes back from its flight out of a pit, or into a room that pulls it. It opens when both have happened, in either order: the flight is over here, and
    /// the host's wizard has come down by itself. One that a blow strikes out of its flight on the host opens none there (fault-jitter-50 2026-12-31_09-27-44, 29.4 s, on both guests;
    /// relics-4 2026-12-31_09-15-22, 136.1 s: the copy came down in the very picture in which the news of the blow was here). Uses no Unity type.
    /// </summary>
    internal struct CameDown
    {
        internal const float SoonSec = 1f; // the host was first. Landings out of pits are 1.3 s apart at the least (0.3 s of fall and 1 s of waiting), so this is never the word of the one before
        internal const float LateSec = 1f; // this screen was first

        // A room can pull a wizard that has just come back from a pit, or pull it twice, and such a flight lasts 0.2 s. So both sides say which flight they mean: 0 is one out of a pit, else 1 and
        // the number of the room's pull, which the host gives.
        private float _toldAt, _until, _x, _y;
        private int _toldFlight, _owedFlight;
        private bool _told, _owed;

        /// <summary>The host's wizard came down by itself. True: that flight is over here already, open the portal at x, y.</summary>
        internal bool Told(int flight, float now, out float x, out float y)
        {
            x = _x;
            y = _y;
            if (_owed && now <= _until && flight == _owedFlight)
            {
                _owed = false;
                return true;
            }
            _told = true;
            _toldFlight = flight;
            _toldAt = now;
            return false;
        }

        /// <summary>The flight is over here, at x, y. True: the host's wizard has come down already, open the portal there now.</summary>
        internal bool Lands(int flight, float x, float y, float now)
        {
            bool told = _told && now - _toldAt <= SoonSec && flight == _toldFlight;
            if (told) _told = false;
            _owed = !told;
            _owedFlight = flight;
            _until = now + LateSec;
            _x = x;
            _y = y;
            return told;
        }

        /// <summary>Another flight begins here: the word that the last one still waited for never comes.</summary>
        internal void Flies() => _owed = false;
    }
}

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Host: what a blow says of a stun with a clock of its own (BossStars): how long that clock runs, and whether stars turn (StunShows.Said). Asked with every message; the answer stays
    /// the same until the next blow or until the clock is set anew, or the rest of it would be news each time. Stars that go out with the clock do not change it either.
    /// Uses no Unity type.
    /// </summary>
    internal struct StunClock
    {
        internal const float LeastSec = 0.05f; // on the wire 0 would say "no stars"

        private bool _said;
        private byte _state;
        private int _clock;
        private float _answer;

        /// <param name="state">The number of the state: each blow begins a new one.</param>
        /// <param name="clock">The game's number of the clock. A pinata keeps its clock when it is only burnt.</param>
        /// <param name="lasts">From the blow until the clock is up.</param>
        internal float Said(byte state, int clock, float lasts, bool stars)
        {
            if (_said && _state == state && _clock == clock) return _answer;
            _said = true;
            _state = state;
            _clock = clock;
            return _answer = StunShows.Said(lasts < LeastSec ? LeastSec : lasts, stars);
        }
    }
}

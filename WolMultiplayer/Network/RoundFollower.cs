namespace WolMultiplayer.Network
{
    // Guest: when the versus rounds of the own game may end and begin again. The host decides both; the
    // news of it can arrive before or after the own screen is ready. Uses no Unity type. Times are in seconds.
    internal sealed class RoundFollower
    {
        internal const float ShowSec = 0.5f;  // the last blow is shown first, but not waited for longer than this
        internal const float BellSec = 1f;    // a round that has not begun here has to begin before it can end

        private VersusNews? _result, _missed;
        private float _resultAt;
        private bool _reset;    // the host has reset its arena, this game has not yet
        private bool _waiting;  // this game is ready for the reset
        private bool _behind;   // the result is of the round after that reset

        internal VersusNews? Result => _result;
        internal bool Waiting => _waiting;

        internal void Clear()
        {
            _result = _missed = null;
            _reset = _waiting = _behind = false;
        }

        internal void HearResult(VersusNews result, float now)
        {
            if (_result != null) _missed = _result;
            _result = result;
            _resultAt = now;
            _behind = _reset;
        }

        internal void HearReset()
        {
            if (_behind) Miss(); // a whole round behind: only the last reset counts
            _behind = false;
            _reset = true;
        }

        // The round has not begun here, and the host has already ended it.
        internal bool BellDue(bool live, float now) => _result != null && !live && now - _resultAt >= BellSec;

        // shown: the wizards here stand and lie as the result says.
        internal bool EndDue(bool shown, float now) => _result != null && (shown || now - _resultAt >= ShowSec);

        // The own game shows the result now.
        internal VersusNews? TakeResult()
        {
            var result = _result;
            _result = null;
            return result;
        }

        private void Miss()
        {
            if (_result != null) _missed = _result;
            _result = null;
        }

        // The last result that was never shown here: its wins count all the same.
        internal VersusNews? TakeMissed()
        {
            var missed = _missed;
            _missed = null;
            return missed;
        }

        // The own game has shown the result and would reset its arena now.
        internal bool MayReset()
        {
            if (_reset)
            {
                _reset = _behind = false;
                return true;
            }
            _waiting = true;
            return false;
        }

        // Asked every frame. live: a round runs here. over: its result is being shown. The host's countdown runs from its reset on, so
        // a result that is late here is not shown to its end: the guest would begin to fight that much later than the others.
        internal bool ResetDue(bool live, bool over, float now)
        {
            if (!_reset) return false;
            bool needed = _waiting || over || live; // else this game is between two rounds already
            if (_behind) _resultAt = now; // it is shown next
            else Miss();
            _reset = _waiting = _behind = false;
            return needed;
        }
    }
}

namespace WolMultiplayer.Network
{
    // The countdown before a versus round goes by one clock, the host's, so that the bell rings for everybody at once. A guest that
    // begins it late, because the news of the reset was late, catches up. Uses no Unity type. Times are in seconds.
    // The host goes by it too. The game's own wait counts only a part of a long picture, and one comes right after loading: the host's bell rang up to 1.2 s after the guests', half a second
    // in most first rounds (versus-match+fps120 2026-12-31_22-23-26, 0.65 s).
    internal sealed class RoundCountdown
    {
        // After its beginning, as in PvpController.StartBattle: "ready", the number of the round, "fight", the bell.
        private static readonly float[] Moments = { 0f, 1f, 3f, 3.25f };
        internal const int Bell = 3;
        internal static float LengthSec => Moments[Bell];

        // Older than any break that a connection survives (5 s) and the countdown together: it was another round's.
        internal const float StaleSec = 10f;

        // The two clocks are never exact, so a beginning can seem to lie a little ahead. One further ahead comes of a clock that is not known
        // yet or of a wrong word, and to wait for it would keep the round from beginning here.
        internal const float AheadSec = 0.5f;

        private float _own, _hosts, _last = -1f;
        private bool _heard, _afterBell; // heard only then
        private bool _toCount;           // host: "ready" has come, and its time counts from the next picture on

        // How long the host's has been running, or null when nothing was heard of it.
        internal float? Hosts => _heard && _hosts <= StaleSec ? _hosts : (float?)null;

        // The host's next countdown is one that nothing was heard of yet.
        internal void Clear() => _heard = false;

        internal void HostBegan(float agoSec)
        {
            _heard = agoSec >= -AheadSec;
            _hosts = agoSec;
            _afterBell = agoSec > Moments[Bell];
        }

        // Asked in every picture while it runs: by the clock and not by what the pictures add up to. "Ready" comes in the middle of the long picture after loading, and all of that picture was
        // counted: a guest that heard of the host's beginning in that same picture rang 1.4 s early (round-bell 2027-01-01_01-02-04).
        internal void StandsAt(float agoSec)
        {
            if (_heard) _hosts = agoSec;
        }

        internal void Begin() => _own = 0f;

        // Host: "ready" is there now. The picture in which it comes is the long one, so nothing counts before the next.
        internal void ReadyShown() => _toCount = true;

        // Host, asked in every picture: true in the one from which the countdown counts, once.
        internal bool CountsFromNow()
        {
            bool now = _toCount;
            _toCount = false;
            return now;
        }

        // Every frame. While the game is paused, it is so for all.
        internal void Advance(float now, bool paused)
        {
            float passed = _last < 0f || paused ? 0f : now - _last;
            _last = now;
            _own += passed;
            _hosts += passed;
        }

        // Without the host's word "ready" stays for WithoutWordSec more: the word comes when the host begins to count, and that is late if its picture after loading was a long one.
        internal const float WithoutWordSec = 2f;

        internal bool Due(int step) => step < 0 || step >= Moments.Length || (Hosts ?? _own - WithoutWordSec) >= Moments[step];

        // How long after the host's bell this moment is, or null when that was not known in time.
        internal float? AfterBell => _afterBell ? null : Hosts - Moments[Bell];
    }
}

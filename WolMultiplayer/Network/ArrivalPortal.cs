namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: the portal of a wizard that the host moves at once into a boss room. It is shown when both have happened, in either
    /// order: this screen's own strip was crossed, and the host's wizard arrived.
    /// </summary>
    internal struct ArrivalPortal
    {
        internal const float SoonSec = 2f; // the host was first: its news came at most so long before
        internal const float LateSec = 5f; // this screen was first: the host's news is still on its way
        // The host moves all whom it calls in one frame. Who has not come by then crossed the strip itself on the host, and is moved
        // for another reason later (attack-meets 2026-12-28_04-33-27, 397.3 s: a portal 4.6 s after the strip, on the guest alone).
        internal const float TogetherSec = 0.5f;

        private float _movedAt, _until, _x, _y;
        private bool _moved, _called;

        /// <summary>The host's wizard arrived. True: show the portal there now.</summary>
        internal bool Moved(float x, float y, float now)
        {
            bool owed = _called && now <= _until;
            _called = false;
            _moved = !owed;
            _movedAt = now;
            _x = x;
            _y = y;
            return owed;
        }

        /// <summary>This screen's strip was crossed. True: the host's wizard has arrived already, show the portal there now.</summary>
        internal bool Called(float now, out float x, out float y)
        {
            x = _x;
            y = _y;
            bool there = _moved && now - _movedAt <= SoonSec;
            _moved = false;
            _until = now + LateSec;
            _called = !there;
            return there;
        }

        /// <summary>Another wizard's portal was shown.</summary>
        internal void AnotherCame(float now) => _until = System.Math.Min(_until, now + TogetherSec);
    }
}

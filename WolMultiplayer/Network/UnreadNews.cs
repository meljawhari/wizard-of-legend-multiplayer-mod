namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: whether this game has stood still since it last read its news. The enemies of a frame run before that frame's news is read. After a frame of 100 ms a clock
    /// has gone on by as much, and an archer shot 13 ms before the number of the blow was read that had killed the host's 110 ms ago (attack-meets-3 2026-12-30_16-07-26, 170.065 s).
    /// So the first frame after it begins nothing new. Only that one: a game that is always so slow would else never go on.
    /// </summary>
    internal sealed class UnreadNews
    {
        internal const float StoodSec = 0.05f; // three frames of 60 a second
        private float _readAt = -1f;
        private bool _stood;

        /// <summary>The news is read now.</summary>
        internal void Read(float now)
        {
            _stood = StoodUntil(now);
            _readAt = now;
        }

        /// <summary>The session or the floor is over: what comes next counts from its own first news.</summary>
        internal void Forget()
        {
            _readAt = -1f;
            _stood = false;
        }

        internal bool Waits(float now) => !_stood && StoodUntil(now);

        private bool StoodUntil(float now) => _readAt >= 0f && now - _readAt > StoodSec;
    }
}

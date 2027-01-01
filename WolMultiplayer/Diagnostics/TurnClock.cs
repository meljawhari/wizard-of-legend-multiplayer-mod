// Diagnostics/TurnClock.cs: the time that the rows of one look at the game are given.
namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// The recorder looks at everything once a frame and writes what is new. What it sees is of one moment, but it takes a while, and with a garbage collection in the middle 90 ms.
    /// A picture's length was measured before one and its row stamped after it, so that the picture seemed to have begun 90 ms later than it had (attack-meets-3
    /// 2026-12-30_20-26-49, 58.5 s). For as long as a look goes on, the clock says when it began.
    /// </summary>
    internal sealed class TurnClock
    {
        private long? _began;

        internal void Begin(long now) => _began = now;
        internal void End() => _began = null;
        internal long Read(long now) => _began ?? now;
    }
}

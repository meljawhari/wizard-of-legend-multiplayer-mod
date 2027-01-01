#if DEBUG
namespace WolMultiplayer.AutoTest
{
    /// <summary>A key that a test holds down. No game type in here: unit tests (KeyPressTests).</summary>
    internal sealed class KeyPress
    {
        private readonly int _setIn;
        private int _seenIn = -1;

        internal KeyPress(int frame) { _setIn = frame; }

        /// <summary>
        /// As Unity: true in one frame only. That is the one in which it was pressed or, if the mod had asked before in that one, the next. A press at the end of a frame was never
        /// seen: the wheel of expressions did not open once in 14 tries (moments-random-menus 2026-12-29_20-43-32).
        /// </summary>
        internal bool WentDownIn(int frame)
        {
            if (_seenIn < 0 && frame - _setIn <= 1) _seenIn = frame;
            return _seenIn == frame;
        }
    }
}
#endif

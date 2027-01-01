namespace WolMultiplayer.Network
{
    // When to show the line that says for whom this player waits. The game has one line for all notices: whatever else is told
    // meanwhile has its time there, then ours comes back. No Unity types: the unit tests link this file.
    internal sealed class WaitLine
    {
        internal const float AfterSec = 1f;  // most waits are shorter and need no words
        internal const float OthersSec = 4f;

        private bool _waits;
        private float _at;

        /// <summary>Asked in every frame of the wait. True: show it now.</summary>
        /// <param name="shown">It is on the screen.</param>
        internal bool Due(float now, bool shown)
        {
            if (!_waits)
            {
                _waits = true;
                _at = now + AfterSec;
            }
            if (shown) _at = now + OthersSec;
            return !shown && now >= _at;
        }

        internal void Over() => _waits = false;
    }
}

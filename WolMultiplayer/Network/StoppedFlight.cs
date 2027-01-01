namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: a friend was hit in the middle of a leap. The game ends no leap for that: it goes on below the stun. On the host a body in the way can hold the wizard there all the same. The copy
    /// stands at the host's place for as long as it is stunned, whatever its own leap wants, and with the end of the stun that leap took it on, through the knight that held the host's: 4.5 units in
    /// one picture (moments-4 2027-01-01_04-56-32, 231.0 s). So a leap whose wizard stands still on the host is over here too. No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class StoppedFlight
    {
        /// <summary>By the time of the game. In slow motion the host's moves that much slower, and in a pause not at all: neither means that something holds it.</summary>
        internal const float StillSec = 0.03f;

        private float _since = -1f;

        internal void Clear() => _since = -1f;

        /// <summary>With each news of the host's wizard.</summary>
        /// <param name="wasHit">It is stunned or frozen here, or was just now and has not begun anything since.</param>
        /// <param name="hostStands">The host's is where it was by the news before.</param>
        /// <param name="gameTime">Seconds.</param>
        /// <returns>The leap is over.</returns>
        internal bool Hear(bool wasHit, bool hostStands, float gameTime)
        {
            if (!wasHit || !hostStands)
            {
                _since = -1f;
                return false;
            }
            if (_since < 0f || gameTime < _since) _since = gameTime;
            return gameTime - _since >= StillSec;
        }
    }
}

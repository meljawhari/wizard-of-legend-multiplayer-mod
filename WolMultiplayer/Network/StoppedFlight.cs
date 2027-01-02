namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: a friend was hit in the middle of a leap. The game ends no leap for that: it goes on below the stun. On the host a body in the way can hold the wizard there all the same. The copy
    /// stands at the host's place for as long as it is stunned, whatever its own leap wants, and with the end of the stun that leap took it on, through the knight that held the host's: 4.5 units in
    /// one picture (moments-4 2027-01-01_04-56-32, 231.0 s). So a leap whose wizard stands still on the host is over here too.
    /// But a leap that goes nowhere holds its own wizard. Water Slam rises for 0.875 s on the spot, and the game goes on putting a wizard that was hit in it there, so its dash 0.3 s later does not get
    /// away. The copy's leap was ended, as the host's stood, and the copy dashed 3.5 units ahead (moments-versus 2027-01-02_12-46-22, 77.1 s). No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class StoppedFlight
    {
        /// <summary>By the time of the game. In slow motion the host's moves that much slower, and in a pause not at all: neither means that something holds it.</summary>
        internal const float StillSec = 0.03f;

        /// <summary>Units. One that has less to go from the host's place is not held by anything: it would end there. A leap of 0.875 s over so little moves by less than
        /// CopyPlace.Same between two news, so the host's seems to stand in it, too.</summary>
        internal const float LeastToGo = 0.5f;

        private float _since = -1f;

        internal void Clear() => _since = -1f;

        /// <summary>With each news of the host's wizard.</summary>
        /// <param name="wasHit">It is stunned or frozen here, or was just now and has not begun anything since.</param>
        /// <param name="toGo">From the host's place to where the leap here ends, units.</param>
        /// <param name="hostStands">The host's is where it was by the news before.</param>
        /// <param name="gameTime">Seconds.</param>
        /// <returns>The leap is over.</returns>
        internal bool Hear(bool wasHit, float toGo, bool hostStands, float gameTime)
        {
            if (!wasHit || !hostStands || toGo < LeastToGo)
            {
                _since = -1f;
                return false;
            }
            if (_since < 0f || gameTime < _since) _since = gameTime;
            return gameTime - _since >= StillSec;
        }
    }
}

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: the ball of the own Water Dash that something cut short on the host. Its time runs from the press, and it flies from where the dash ends: at the same age the host's is so far
    /// ahead of the place where its dash ended as it has flown since then. The dash is faster than the ball, so the guest's ball is always further on that way, and never has to go
    /// where it has not been: a wall that stopped the own dash stops this too. Uses no Unity type.
    /// </summary>
    internal struct BallAhead
    {
        public CastId Cast;
        public float HostsAge;      // s, of the cast, as it was cut there
        public float FromX, FromY;  // the ball in the hand of the host's wizard then
        public float Reach;         // how far beyond it the guest's had come as the word was here

        /// <summary>So far from there the ball is to be when the guest's cast is this old.</summary>
        internal float Ahead(float ageSec, float speed) => System.Math.Max(0f, System.Math.Min((ageSec - HostsAge) * speed, Reach));
    }
}

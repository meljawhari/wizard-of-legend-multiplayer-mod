namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: a wizard's flight back out of a pit (or into a room that pulls it), which runs on every screen by itself and opens a portal where it comes down.
    /// </summary>
    internal static class FlightHome
    {
        /// <summary>
        /// Whether it is over at once, with its portal where it was going to: the host's had come down there already, and then the host put that wizard somewhere else.
        /// While the host's still falls or flies, its own flight is yet to end.
        /// </summary>
        internal static bool EndsAtOnce(bool fliesHere, bool hostMovedIt, bool hostFalls, bool hostFlies, bool hostDead) =>
            fliesHere && hostMovedIt && !hostFalls && !hostFlies && !hostDead;
    }
}

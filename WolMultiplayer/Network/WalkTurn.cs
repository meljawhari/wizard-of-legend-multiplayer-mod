namespace WolMultiplayer.Network
{
    /// <summary>Guest: whether the picture of a walking enemy has to begin anew to the side to which the host's turned. No Unity types: the unit tests link this file.</summary>
    internal static class WalkTurn
    {
        // A state that has just been applied has its own picture put up, and the animator has not come to it yet (EnemyStateSync.RunState).
        private const int FramesOfABeginning = 1;

        internal static bool IsDue(int host, int shown, bool over, int framesInState) => host != shown && !over && framesInState > FramesOfABeginning;
    }
}

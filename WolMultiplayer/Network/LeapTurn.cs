namespace WolMultiplayer.Network
{
    /// <summary>
    /// Something that is thrown goes from its start to its goal in a straight line, by the share of the time that has passed. When the goal
    /// changes on the way it is to go on from where it is, and arrive at the same time. Uses no Unity type.
    /// </summary>
    internal static class LeapTurn
    {
        internal const float SamePlace = 0.1f;
        internal const float Latest = 0.95f; // after that it is as good as there, and jumps

        /// <summary>The start that a throw to the new goal would have had, to be in the same place now.</summary>
        internal static void Start(float fromX, float fromY, float oldX, float oldY, float newX, float newY, float done, out float x, out float y)
        {
            if (done < 0f) done = 0f;
            if (done > Latest) done = Latest;
            // from + (old - from) * done == start + (new - start) * done
            x = fromX + (oldX - newX) * done / (1f - done);
            y = fromY + (oldY - newY) * done / (1f - done);
        }
    }
}

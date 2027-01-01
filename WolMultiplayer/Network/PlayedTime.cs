namespace WolMultiplayer.Network
{
    /// <summary>
    /// Seconds in which the game ran. After a frame of half a second every waiting time by the clock was over at once, and the own wizard
    /// jumped in the first frame after it, without a chance that the difference went by itself (smooth 2026-12-28_00-51-44, 77.9 s).
    /// </summary>
    internal sealed class PlayedTime
    {
        internal const float LongestFrameSec = 0.05f; // 20 frames a second still count in full

        internal float Now { get; private set; }

        // The game's own time goes on by 0.33 s at the most in one frame (Unity's maximum of this game). Whatever a longer standstill took is not made up for: what a wait
        // waited for is long past on the host by then.
        internal const float MostBackSec = 0.28f;

        private const int Kept = 8;
        private readonly float[] _endedAt = new float[Kept], _took = new float[Kept]; // the last long frames
        private int _next;

        /// <param name="now">The clock in this frame.</param>
        internal void Frame(float sec, float now)
        {
            Now += System.Math.Min(sec, LongestFrameSec);
            if (sec <= LongestFrameSec) return;
            _endedAt[_next] = now;
            _took[_next] = sec;
            _next = (_next + 1) % Kept;
        }

        /// <summary>
        /// How long something has waited, by the clock, less what long frames took of it. A wait of 0.3 s for the shot of a copied enemy was over in the first frame after a standstill
        /// of 0.25 s, in which nothing here could come. (Read in the code, seen in no recording.)
        /// </summary>
        /// <param name="since">By the clock; it can lie ahead, or within the long frame.</param>
        internal float Waited(float since, float now)
        {
            float waited = now - since;
            for (int i = 0; i < Kept; i++)
            {
                float within = System.Math.Min(_took[i], _endedAt[i] - since);
                if (_took[i] > 0f && within > LongestFrameSec) waited -= System.Math.Min(within - LongestFrameSec, MostBackSec);
            }
            return waited;
        }
    }
}

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Work of the mod that comes in many small steps: so much of it in one picture, the rest in the next ones. One step is always done, or a slow computer would never
    /// be through. Uses no Unity type.
    /// </summary>
    internal sealed class WorkShare
    {
        private readonly double _mostMs;
        private double _since;

        internal WorkShare(double mostMs) { _mostMs = mostMs; }

        /// <summary>The steps begun in this picture.</summary>
        internal int Steps { get; private set; }

        internal void NewPicture(double nowMs)
        {
            _since = nowMs;
            Steps = 0;
        }

        /// <summary>Asked before each step. False: the rest waits for the next picture.</summary>
        internal bool MayBegin(double nowMs)
        {
            if (Steps > 0 && nowMs - _since >= _mostMs) return false;
            Steps++;
            return true;
        }
    }
}

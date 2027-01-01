namespace WolMultiplayer.Network
{
    /// <summary>
    /// The longest time between two of something since it was last asked for. Any thread. For the line: see Diagnostics/LineHops.cs.
    /// No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class GapMeter
    {
        private readonly object _lock = new object();
        private long _last = -1;
        private long _worst;

        internal void Seen(long nowMs)
        {
            lock (_lock)
            {
                if (_last >= 0 && nowMs - _last > _worst) _worst = nowMs - _last;
                _last = nowMs;
            }
        }

        internal int Take()
        {
            lock (_lock)
            {
                int worst = (int)_worst;
                _worst = 0;
                return worst;
            }
        }
    }
}

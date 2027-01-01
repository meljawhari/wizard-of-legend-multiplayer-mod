namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: which messages of an unreliable stream are newer than all before. One that was overtaken on its way
    /// says how things were earlier and would put them back. Uses no Unity type.
    /// </summary>
    internal sealed class StreamOrder
    {
        // Further behind than this (about ten seconds) no message is overtaken: the number before was garbled.
        private const int LongestDelay = 600;

        private bool _any;
        private ushort _newest;

        /// <summary>Number of the newest message so far.</summary>
        internal ushort Newest => _newest;

        /// <summary>The newest one came right after the one before it: none between them was lost.</summary>
        internal bool IsNext { get; private set; }

        /// <summary>data begins with its number (u16, low byte first). False = overtaken or repeated.</summary>
        internal bool IsNewer(byte[] data)
        {
            if (data.Length < 2) return true; // too short for any message: the reader refuses it
            ushort number = (ushort)(data[0] | data[1] << 8);
            int ahead = (short)(number - _newest);
            if (_any && ahead <= 0 && ahead > -LongestDelay) return false;
            IsNext = _any && ahead == 1;
            _any = true;
            _newest = number;
            return true;
        }

        internal void Clear() => _any = IsNext = false;
    }
}

namespace WolMultiplayer.Network
{
    // Guest: when the host's shield of the own wizard is taken over. The own wizard acts at once, so a shield
    // that it has just got or lost here is ahead of the host's news; after a quarter of a second of inputs the
    // host has said what it has, and that counts.
    // No Unity types: the unit tests link this file.
    internal sealed class OwnShield
    {
        private int _left = int.MinValue; // what the last call left the wizard with
        private bool _holds;
        private ushort _changed;

        /// <param name="here">the shield of the own wizard now</param>
        /// <param name="host">the shield in the host's news</param>
        /// <param name="newest">the newest input of this player</param>
        /// <param name="applied">the newest input the news includes</param>
        /// <returns>the shield the wizard is to have</returns>
        internal int Next(int here, int host, ushort newest, ushort applied)
        {
            if (_left != int.MinValue && here != _left)
            {
                _holds = true;
                _changed = newest;
            }
            int since = unchecked((short)(applied - _changed));
            _holds &= here != host && since < SpentMeter.ActedOnAfter && since > -SpentMeter.FarApart;
            return _left = _holds ? here : host;
        }

        internal void Clear()
        {
            _left = int.MinValue;
            _holds = false;
        }
    }
}

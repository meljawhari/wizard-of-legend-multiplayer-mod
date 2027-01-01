namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: until which input the own wizard was in a flight that is not compared with the host's. The host's word is a round trip old: the one that comes
    /// just after the landing is still about the flight. No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class FlightInputs
    {
        private const int FarApart = 600; // ten seconds: another count

        private bool _any;
        private ushort _last;

        internal void Clear() => _any = false;

        /// <summary>With each input that is sent during the flight: all of a short one, or of one while the host's game stands still, can lie between two news (OrdersTests).</summary>
        internal void Flies(ushort newest)
        {
            _any = true;
            _last = newest;
        }

        /// <summary>With each news.</summary>
        /// <param name="newest">The newest input here.</param>
        /// <param name="applied">The one that the news belongs to.</param>
        internal bool Covers(bool flies, ushort newest, ushort applied)
        {
            if (flies)
            {
                Flies(newest);
                return true;
            }
            int left = unchecked((short)(_last - applied));
            _any &= left >= 0 && left < FarApart;
            return _any;
        }
    }
}

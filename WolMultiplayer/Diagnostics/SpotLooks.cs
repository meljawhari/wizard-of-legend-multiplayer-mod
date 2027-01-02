namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// For the recorder: of several effects of one name at one spot in one moment only the first is written, and which one that is differs from screen to screen: three arrows that
    /// touched a wall in one frame did so in another order on the guest (refused-sweep-air 2027-01-01_15-17-17, 121.7 s). So another one that looks different is written with its
    /// look (kind "also"). No more than Most are looked at for each effect that was written; if there were more, one record without a look says so.
    /// </summary>
    internal struct SpotLooks
    {
        internal const int Most = 16;

        private readonly string _size, _turn, _colour, _layer;
        private byte _lookedAt;

        internal SpotLooks(string size, string turn, string colour, string layer)
        {
            _size = size;
            _turn = turn;
            _colour = colour;
            _layer = layer;
            _lookedAt = 0;
        }

        /// <summary>Whether one more may be looked at.</summary>
        internal bool Room => _lookedAt < Most;

        /// <summary>True once, for the first one that there is no room for.</summary>
        internal bool FirstTooMany()
        {
            if (_lookedAt != Most) return false;
            _lookedAt++;
            return true;
        }

        /// <summary>Takes one of the places. True: it looks different from the one that was written.</summary>
        internal bool Another(string size, string turn, string colour, string layer)
        {
            _lookedAt++;
            return size != _size || turn != _turn || colour != _colour || layer != _layer;
        }
    }
}

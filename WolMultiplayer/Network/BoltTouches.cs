namespace WolMultiplayer.Network
{
    /// <summary>
    /// Whom the bolts of enemies have struck: a bolt draws a line of lightning from each wizard that it meets to the next. On a guest only the
    /// wizards whom the host has named are struck, once its first word about that bolt is here. Uses no Unity type.
    /// </summary>
    internal sealed class BoltTouches
    {
        // By the seed of the bolt, one bit for each slot. now: the game's time.
        private readonly RecentWords<byte> _named = new RecentWords<byte>(), _struck = new RecentWords<byte>();

        /// <summary>Guest: the host's bolt has struck that wizard.</summary>
        internal void Told(int bolt, int slot, float now) => Add(_named, bolt, slot, now);

        /// <summary>Whether this bolt strikes that wizard here now. If so it counts as struck.</summary>
        internal bool Strikes(int bolt, int slot, float now)
        {
            if (_named.TryGet(bolt, now, out byte named) && (named & 1 << slot) == 0) return false;
            if (HasStruck(bolt, slot, now)) return false;
            Add(_struck, bolt, slot, now);
            return true;
        }

        internal bool HasStruck(int bolt, int slot, float now) => _struck.TryGet(bolt, now, out byte struck) && (struck & 1 << slot) != 0;

        internal void Clear()
        {
            _named.Clear();
            _struck.Clear();
        }

        private static void Add(RecentWords<byte> to, int bolt, int slot, float now)
        {
            to.TryGet(bolt, now, out byte slots);
            to.Say(bolt, (byte)(slots | 1 << slot), now);
        }
    }
}

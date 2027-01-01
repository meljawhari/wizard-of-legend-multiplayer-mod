namespace WolMultiplayer.Network
{
    /// <summary>
    /// The missiles of a homing ultimate's cloud, counted alike on every screen. A second ultimate while the cloud is still there only makes it last longer: a cast near
    /// the end of a cloud began a new one, from 0, on one screen and went on with the old one, from 20, on the other. So a count names the cast that began the
    /// cloud, and the last one that made it last longer with how many there were by then: from a cast that both had on, both count the same. No Unity types.
    /// </summary>
    internal struct CloudCount
    {
        private ushort _first, _last;
        private byte _atLast;

        internal static CloudCount BeganBy(ushort cast) => new CloudCount { _first = cast, _last = cast };

        /// <summary>The cast that began it. Its missiles have this name too.</summary>
        internal ushort First => _first;

        /// <summary>The last cast that made it last longer, and how many there were by then. Both go with First over the wire.</summary>
        internal ushort Last => _last;
        internal byte AtLast => _atLast;

        /// <summary>This cast makes it last longer.</summary>
        internal void GoesOnBy(ushort cast, byte made)
        {
            _last = cast;
            _atLast = made;
        }

        /// <summary>The host's cloud had so many: how many that is in the own count. Null: that is another cloud, over here or not here yet.</summary>
        internal int? InOwn(ushort first, ushort last, byte atLast, byte made)
        {
            int since = made - atLast;
            if (first == _first) return made;
            if (last == _last) return since + _atLast;
            if (last == _first) return since;
            return first == _last ? made + _atLast : (int?)null;
        }
    }
}

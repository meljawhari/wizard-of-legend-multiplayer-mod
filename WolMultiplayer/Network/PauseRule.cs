namespace WolMultiplayer.Network
{
    /// <summary>
    /// When the world stands for all, by the host's word. With others there: once everybody has the pause menu open, not in versus, and after somebody
    /// has left only when a menu opens or closes anew. With nobody connected: whenever the host has its menu open, as in the game alone, and in versus too.
    /// Such a pause is the host's own: who comes back in the middle of it finds a world that stands, and it runs as soon as the host closes the menu.
    /// Uses no Unity type.
    /// </summary>
    internal struct PauseRule
    {
        private bool _alone;
        private bool _waitsForNews; // somebody left a paused world to others: it runs until a menu opens or closes again

        /// <summary>The host was alone when it paused, or became so.</summary>
        internal bool HostsOwn { get; private set; }

        /// <summary>Host, every frame. everyone: all who are connected have the menu open, and so has the host.</summary>
        internal bool Stands(bool hostsMenu, int others, bool everyone, bool versus)
        {
            _alone = others == 0;
            HostsOwn = hostsMenu && (_alone || HostsOwn);
            return HostsOwn || !_alone && everyone && !versus && !_waitsForNews;
        }

        /// <summary>Before the next Stands. The host may have opened its menu since the last one.</summary>
        internal void Joined(bool hostsMenu)
        {
            if (_alone) HostsOwn = hostsMenu;
        }

        internal void Left(bool stood) => _waitsForNews |= stood;
        internal void MenuChanged() => _waitsForNews = false;
    }
}

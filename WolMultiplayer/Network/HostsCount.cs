namespace WolMultiplayer.Network
{
    /// <summary>
    /// How many shots the host's cast had in the end, once it has said so: a guest takes the last ones back or makes the missing.
    /// No Unity types: the unit tests link this file.
    /// </summary>
    internal struct HostsCount
    {
        private int _total; // and one more; 0 = not known yet

        internal bool IsKnown => _total > 0;
        internal int Total => _total - 1;

        internal void HostHad(int total) => _total = total + 1;

        internal int TooMany(int here) => IsKnown && here > Total ? here - Total : 0;
        internal int Missing(int here) => IsKnown && here < Total ? Total - here : 0;
    }
}

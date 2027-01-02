namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: a wizard that dies over a pit falls into it before it lies there. What ended its cast on the host was the death, and the game asks for just that as it takes back what the cast
    /// leaves at its end: the ball of a Water Dash, arrows that still hang. The host tells of the fall first, so a guest took it for a plain fall, and a copy that was a moment ahead let its ball fly
    /// on for 6.9 units (last-cast 2027-01-01_05-52-53, 33.6 s, and every run of it in co-op before). The first news of a fall decides: a wizard without health had died before it. Later ones do
    /// not, as a fall can kill at its end. Uses no Unity type.
    /// </summary>
    internal struct DiedFirst
    {
        private bool _falls, _died;

        /// <summary>With every news of this wizard. True: it falls, and had died before.</summary>
        internal bool Hear(bool falls, int hp)
        {
            if (falls && !_falls) _died = hp <= 0;
            _falls = falls;
            return falls && _died;
        }
    }
}

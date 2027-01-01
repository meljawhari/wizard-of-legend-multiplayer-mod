namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: which part of a silence of the host says something about the line. The host sends its state 60 times a second as soon as there are
    /// wizards. Before that (the first seconds in the wizards' room) only its answers to pings come, twice a second: all 24 silences of up to
    /// 508 ms in boss-sync 2026-12-28_02-10-46 were such, and looked like a bad line.
    /// No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class LineSilence
    {
        private long _since;
        private bool _wizards;

        /// <summary>Every frame.</summary>
        /// <param name="silenceMs">The longest since the last frame.</param>
        /// <param name="wizards">There is one on this screen.</param>
        internal int Counts(int silenceMs, bool wizards, long now)
        {
            if (wizards && !_wizards) _since = now;
            _wizards = wizards;
            return wizards ? (int)System.Math.Min(silenceMs, now - _since) : 0;
        }
    }
}

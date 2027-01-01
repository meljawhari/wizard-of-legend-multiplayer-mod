namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: the own wizard stands, and the host knows it: it has done an input that was made after the wizard had come to a stand. Nothing that its player did is on its
    /// way then, so if this wizard gets over a pit now, something here pushed it, and the host says whether it falls.
    /// </summary>
    internal sealed class KnownToStand
    {
        private bool _stands;
        private ushort _since; // the first input after it had come to a stand

        internal bool Is { get; private set; }

        /// <param name="input">the last input of this player</param>
        /// <param name="applied">the last one that the host has done</param>
        internal void Look(bool stands, ushort input, ushort applied)
        {
            if (!stands)
            {
                _stands = Is = false;
                return;
            }
            if (!_stands)
            {
                _stands = true;
                _since = Numbers.After(input);
            }
            // Once known it stays known: the numbers come round after nine minutes.
            else if (!Is) Is = unchecked((short)(applied - _since)) >= 0;
        }
    }
}

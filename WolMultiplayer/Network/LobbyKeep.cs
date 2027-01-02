namespace WolMultiplayer.Network
{
    // How long a guest stays in a friend's Steam lobby once no session runs. Only members can connect, so it stays while it dials again after a lost
    // line. After any other end it goes: whoever had chosen the title screen stood in the lobby of the old game for five minutes more.
    // Not in the same moment: the goodbye goes from player to player, the news of who is in the lobby by way of Steam. If that came first, the
    // host would take the goodbye for a lost line and keep the place.
    // Uses no game type: unit tests.
    internal sealed class LobbyKeep
    {
        internal const int GoodbyeMs = 1000;

        private long _since = -1; // since when nothing holds us in it, negative = something does

        /// <summary>Every frame. True: leave it now.</summary>
        internal bool IsOver(bool inSession, bool comesBack, long now)
        {
            if (inSession || comesBack)
            {
                _since = -1;
                return false;
            }
            if (_since < 0) _since = now;
            return now - _since >= GoodbyeMs;
        }
    }
}

namespace WolMultiplayer.Network
{
    // Guest: whether a wizard has to be made to fall because the host's did. The own wizard acts at once
    // and mostly falls first. A tenth of a unit at the edge of a pit can keep it standing, and it then went on
    // casting over the pit while the host's wizard fell and cast nothing.
    // The copy of a friend's wizard stands where the host's does and mostly falls by itself too, but not while it is
    // still in a dash or a spell of its own. It is behind the host, never ahead, so it falls with the news.
    // Each fall here answers one fall of the host's. It used to answer every one within a second: a wizard that fell again right
    // after it was back stayed up here (fall-cast 2026-12-27_17-29-49, 18.6 s).
    // No Unity types: the unit tests link this file.
    internal sealed class OwnFall
    {
        internal const float Grace = 0.05f;  // the own wizard may fall a moment later by itself, after a slow frame
        internal const float Ahead = 1f;     // a fall of the own wizard that was over this long before the news is another one

        private readonly float _grace;
        private float _since = -1f, _fell = float.MinValue;
        private bool _done;
        private bool _falls;
        private bool _open;    // a fall here to which no news of the host's has come yet
        private bool _expects; // the next fall here is the one that this class asked for
        private float _asked;
        internal const float AgainSec = 0.1f;

        internal OwnFall(float grace = Grace) { _grace = grace; }

        /// <summary>The next fall here is the one that the host's news asked for.</summary>
        internal bool IsAsked => _expects;

        /// <summary>
        /// A wizard whose fall begins now goes to the host's place first. The news puts it there, but the fall is only noted for the next picture: until then its dash goes on, for as long as that
        /// picture takes. Its fall and the sound of it began 3.5 units off in one of 130 ms (relics-duel-6+fps120 2026-12-31_17-59-49, 27.5 s), and 2.9 without any (cut-place 2026-12-30_17-52-15).
        /// The own wizard also falls before the host's does: that fall is its own, and the host's place is an older one.
        /// </summary>
        internal static bool BeginsAtTheHosts(bool own, bool asked, bool hostFalls, bool placeKnown) => hostFalls && placeKnown && (!own || asked);

        /// <summary>The host's wizard was killed in its fall, and that began anew. So does the one here if it is still in it, or on its way out already. One that has not fallen yet falls with the
        /// news of the fall.</summary>
        internal static bool BeginsAnew(string state) => state == "Fall" || state == "TeleToLoc";

        /// <summary>It has come down in the pit without any health: it does not fly out, its death is on its way. If it has health again, somebody has saved it.</summary>
        internal static bool WaitsInThePit(bool isDown, int health) => isDown && health <= 0;

        /// <summary>The fall here was none on the host, and the wizard stands again.</summary>
        internal void Undone() => _open = false;

        /// <param name="hostFalls">the news says that the host's wizard is falling</param>
        /// <param name="falls">the wizard falls here</param>
        /// <param name="returns">it is on its way back from a fall</param>
        /// <param name="stands">it stands on firm ground without doing anything, so it will not fall by itself and nothing is worth waiting for</param>
        /// <returns>true once for a fall of the host's wizard that the one here did not have</returns>
        internal bool Due(bool hostFalls, bool falls, bool returns, float now, bool stands = false)
        {
            if (falls && !_falls)
            {
                _open = !_expects;
                _expects = false;
            }
            _falls = falls;
            if (falls || returns) _fell = now;
            if (!hostFalls)
            {
                _since = -1f;
                _done = _expects = false;
                return false;
            }
            if (_since < 0f) _since = now;
            if (_done) return false;
            if (_open && now - _fell < Ahead)
            {
                _open = false;
                _done = true;
                return false;
            }
            // Still in the fall before: then right after it.
            if (falls || returns || !stands && now - _since < _grace) return false;
            _asked = now;
            return _done = _expects = true;
        }

        /// <summary>
        /// The fall that was asked for never began. The game keeps one state for its next frame, and a press of that very frame puts its own cast in the place of the
        /// fall: the wizard cast its signature over the pit while the host's lay in it (moments-random-fight 2026-12-29_14-46-28, 261.7 s). Ask after Due.
        /// </summary>
        internal bool WasLost(bool hostFalls, bool falls, bool returns, float now)
        {
            if (!hostFalls || falls || returns || !_expects || now - _asked < AgainSec) return false;
            _asked = now;
            return true;
        }
    }
}

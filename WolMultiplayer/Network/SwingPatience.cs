namespace WolMultiplayer.Network
{
    /// <summary>
    /// How long the copy of another player's wizard waits with a swing of its basic arcana until that player's own screen has said which way it goes.
    /// A screen that stood still for a tenth of a second is a swing behind its copies: they then struck where the player had aimed a swing ago.
    /// While nothing at all is heard from that player, his screen may have let go of the button long ago: the swing waits for the next news, which names it or ends it
    /// (NetManager.EndExtraCasts). With a time limit the copy went on striking for as long as the player's game stood still, and hurt others with blows that he never made.
    /// </summary>
    internal struct SwingPatience
    {
        internal const float WaitSec = 0.2f; // of the game's time; the longest standstills seen were 95 to 143 ms

        // As long as the player's screen is known to be in the swing before: its frames can be so long that it never comes to this one, because the button goes up first
        // (playthrough-fire 2026-12-29_21-30-33, 209.4 s: 0.3 s after the third swing was due here, the player's screen ended its second).
        internal const float BehindSec = 0.5f;

        internal const float SilentSec = 6f; // longer than NetManager.LivenessTimeoutMs, after which the player is gone

        private float _until; // 0 = it does not wait
        private float _since;
        private bool _inVain; // the last swing was never named: nobody waits again before one is

        internal bool IsNew => _until == 0f;

        /// <summary>The swing would strike now, and its way is not known. False: strike.</summary>
        /// <param name="silent">Nothing has been heard from its player for a moment (PressQueue.IsSilent).</param>
        /// <param name="behind">The last swing that the player's screen has named is the one before this.</param>
        internal bool Waits(float now, bool silent, bool behind = false)
        {
            if (_until == 0f) _since = now;
            if (silent && now - _since < SilentSec)
            {
                _until = now + WaitSec; // the first news after it can be from before the swing that is due
                _inVain = false;
                return true;
            }
            if (_inVain) return false;
            if (_until == 0f) _until = now + WaitSec;
            if (now < _until + (behind ? BehindSec - WaitSec : 0f)) return true;
            _until = 0f;
            _inVain = true;
            return false;
        }

        /// <summary>Another swing began before this one struck.</summary>
        internal void Begins() => _until = 0f;

        /// <summary>The way of a swing has come.</summary>
        internal void Told()
        {
            _until = 0f;
            _inVain = false;
        }
    }
}

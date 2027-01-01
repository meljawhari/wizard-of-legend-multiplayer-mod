namespace WolMultiplayer.Network
{
    // Until when an arcana still had to cool down as its last press cast it. A signature asks for the meter only, so it can be cast while the
    // cooldown of the cast before still runs; when the host refuses it, that rest must stay.
    internal sealed class ColdBefore
    {
        private const float SameSec = 0.1f; // the clocks of the game go by frames
        private int _press = -1, _told = -1;
        private float _until, _toldUntil;

        /// <summary>This press casts now. One that casts again and again counts from its first cast.</summary>
        public void Begins(ushort press, float rest, float now)
        {
            if (press == _press) return;
            _press = press;
            _until = press == _told ? _toldUntil : now + rest;
        }

        /// <summary>The host refused the cast of this press, and there the arcana rests for so long yet. Its word can come before
        /// the cast is taken back here or after it, and on a friend's screen even before the copy casts.</summary>
        public void Told(ushort press, float rest, float now)
        {
            _told = press;
            _toldUntil = now + rest;
            if (press == _press) _until = _toldUntil;
        }

        /// <summary>What would be left without the last cast (s), 0 = nothing.</summary>
        public float Rest(float now) => _until > now ? _until - now : 0f;

        /// <summary>Whether the clock must be set to say that.</summary>
        public static bool Differs(float shown, float rest) => rest <= 0f ? shown > 0f : shown < rest - SameSec || shown > rest + SameSec;

        public void Clear()
        {
            _press = _told = -1;
            _until = _toldUntil = 0f;
        }
    }
}

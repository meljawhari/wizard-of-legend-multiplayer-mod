namespace WolMultiplayer.Network
{
    /// <summary>
    /// How far the host's wizard has come since it began its cast, for a copy whose cast begins later (BodyOverlaps). An arcana threw the host's against a knight, and it slid 0.24
    /// aside there. The copy cast 97 ms later, in a long picture, and heard of that before it struck: reckoned from the host's place of that moment its way went further past
    /// the middle of the knight, and it slid a whole unit (moved-aside 2026-12-29_21-07-13, 137.3 s). Uses no Unity type.
    /// </summary>
    internal class CastPlace
    {
        // A cast that goes on longer can turn, and then its beginning says nothing about its way.
        internal const float LateSec = 0.3f;

        private float _x, _y, _hostX, _hostY, _at = float.MinValue;

        internal void Hear(float x, float y, bool casts, float now)
        {
            _hostX = x;
            _hostY = y;
            if (casts) return;
            _x = x;
            _y = y;
            _at = now;
        }

        internal void Clear()
        {
            _x = _y = _hostX = _hostY = 0f;
            _at = float.MinValue;
        }

        /// <summary>From where the cast began to the host's place now; nothing if that is too long ago or not known.</summary>
        internal void Since(float now, out float x, out float y)
        {
            bool isFresh = now - _at < LateSec;
            x = isFresh ? _hostX - _x : 0f;
            y = isFresh ? _hostY - _y : 0f;
        }
    }
}

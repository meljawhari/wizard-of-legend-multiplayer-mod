namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: the host's news gives a wizard more health than it can have here. Its new outfit or relic is still on the way, by another message. The game cuts the health down to
    /// the maximum of before, so a friend was full at 500 for one picture, and then had 550. After a long picture that stood for 0.14 s (moments-random 2026-12-31_03-45-31, 51.1 s). So the health
    /// stays as it was until the new maximum is here. A shield, which the game cuts down in the same way, does the same. Uses no Unity type.
    /// </summary>
    internal struct MoreHealthSoon
    {
        internal const float LongestSec = 0.5f; // then something else is wrong, and as much as it can have is nearer to the truth

        private bool _waits;
        private float _since;

        internal bool Waits(int told, int most, float now)
        {
            if (told <= most) return _waits = false;
            if (!_waits) _since = now;
            _waits = true;
            return now - _since < LongestSec;
        }
    }
}

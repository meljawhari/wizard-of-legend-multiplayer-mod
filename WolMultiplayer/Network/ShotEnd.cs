using System;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Where a shot ended on the host. This screen's copy of the same shot ends there too: at the place, or where it came
    /// nearest to it. One that stays further away goes on. Uses no Unity type.
    /// </summary>
    internal sealed class ShotEnd
    {
        private const float Touch = 0.4f, Near = 1.5f;
        /// <summary>For a shot that starts from standstill: what it does at a certain speed can lie in the last bit of its way.</summary>
        internal const float AtThePlace = 0.1f;
        private readonly float _x, _y, _touch;
        private float _lastX, _lastY, _distance = float.MaxValue;

        internal ShotEnd(float x, float y, float touch = Touch)
        {
            _x = x;
            _y = y;
            _touch = touch;
        }

        /// <summary>The shot is at this place now. True: it ends here.</summary>
        internal bool Reached(float x, float y)
        {
            float before = _distance, nearest = before == float.MaxValue ? Length(x - _x, y - _y) : Nearest(x, y);
            _distance = Length(x - _x, y - _y);
            _lastX = x;
            _lastY = y;
            return nearest <= _touch || nearest <= Near && _distance > nearest;
        }

        /// <summary>The shot is still held here, as an arrow on the bow: it ends only once it is let go, and its way begins here.</summary>
        internal void Rests(float x, float y)
        {
            _distance = Length(x - _x, y - _y);
            _lastX = x;
            _lastY = y;
        }

        /// <summary>A shot at this place that flies that way has the end behind it.</summary>
        internal bool IsBehind(float x, float y, float wayX, float wayY) => (_x - x) * wayX + (_y - y) * wayY < 0f;

        // On the way from the last place to this one.
        private float Nearest(float x, float y)
        {
            float dx = x - _lastX, dy = y - _lastY, way = dx * dx + dy * dy;
            float part = way > 0f ? Math.Max(0f, Math.Min(1f, ((_x - _lastX) * dx + (_y - _lastY) * dy) / way)) : 0f;
            return Length(_lastX + part * dx - _x, _lastY + part * dy - _y);
        }

        private static float Length(float x, float y) => (float)Math.Sqrt(x * x + y * y);
    }
}

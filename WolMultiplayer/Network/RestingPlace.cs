using System;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Where a thing that blows push about comes to rest: the host tells it, and a guest's copy goes there when it lies still.
    /// Uses no Unity type.
    /// </summary>
    internal sealed class RestingPlace
    {
        internal const float RestSec = 0.1f;   // so long has it not moved
        internal const float SamePlace = 0.1f;
        internal const float GraceSec = 1f;    // guest: moved here only, so the host's word may be on its way
        internal const float CarrySec = 0.15f; // guest: how long it glides
        private const float Still = 0.01f;     // in one look

        private float _x, _y, _since;    // where it was at the last look, and since when
        private float _hostX, _hostY;    // host: told last. Guest: the host's word
        private bool _heard;             // guest: the word is newer than the last time it lay there
        private float _speed;            // guest: it glides, 0 = no

        internal RestingPlace(float x, float y, float now)
        {
            _x = _hostX = x;
            _y = _hostY = y;
            _since = now;
        }

        internal float X => _hostX;
        internal float Y => _hostY;

        /// <summary>Host: it lies still, and not where it did when that was told last.</summary>
        internal bool ToTell(float x, float y, float now)
        {
            if (!Rests(x, y, now) || Distance(x, y, _hostX, _hostY) <= SamePlace) return false;
            _hostX = x;
            _hostY = y;
            return true;
        }

        /// <summary>Guest: the host's lies there now.</summary>
        internal void Told(float x, float y)
        {
            _hostX = x;
            _hostY = y;
            _heard = true;
            _speed = 0f;
        }

        /// <summary>Guest: whether it is to be put elsewhere in this frame, and where.</summary>
        internal bool Goes(ref float x, ref float y, float now, float frameSec)
        {
            float off = Distance(x, y, _hostX, _hostY);
            if (_speed == 0f)
            {
                if (!Rests(x, y, now)) return false;
                if (off <= SamePlace)
                {
                    _heard = false;
                    return false;
                }
                if (!_heard && now - _since < GraceSec) return false;
                _speed = off / CarrySec;
            }
            float step = _speed * frameSec;
            bool there = step >= off;
            x = there ? _hostX : x + (_hostX - x) * step / off;
            y = there ? _hostY : y + (_hostY - y) * step / off;
            if (there)
            {
                _speed = 0f;
                _heard = false; // if something pushes it off again, not at once anew
            }
            _x = x;
            _y = y;
            _since = now;
            return true;
        }

        private bool Rests(float x, float y, float now)
        {
            if (Distance(x, y, _x, _y) > Still)
            {
                _x = x;
                _y = y;
                _since = now;
            }
            return now - _since >= RestSec;
        }

        private static float Distance(float ax, float ay, float bx, float by) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
    }
}

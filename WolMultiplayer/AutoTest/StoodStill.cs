#if DEBUG
using System;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// The control of a push: in the time before it, nothing else moved the wizard. A guest's own wizard is moved by the host's word, and that can be there two frames before
    /// the guest's own copy of what pushes: 0.38 units were counted as "moved without a wall" (attack-meets-2 2026-12-29_14-08-13, 129.33 s; one frame ahead went unseen in eight
    /// runs before). So there the control ends when the host's own place of the wizard moves. What moves it on the host before that, the host's control sees; what
    /// moves it on the guest alone still counts. Uses no Unity type: unit tests.
    /// </summary>
    internal sealed class StoodStill
    {
        internal const float Still = 0.05f; // units
        private const float PutAway = 1f, SettledSec = 0.3f;

        private float _x, _y, _since, _hostX, _hostY;
        private int _puts;
        private bool _ended;

        /// <summary>How far it was from where it stood, and for how long that was looked at.</summary>
        internal float By { get; private set; }
        internal float For { get; private set; }

        /// <summary>Every frame before the push. False: the push has begun by the host's word.</summary>
        /// <param name="led">A guest's own wizard: the host's place of it counts.</param>
        /// <param name="puts">How often it was put somewhere else at once (WizardMoves.PutsOf): that is no push.</param>
        internal bool Look(bool anew, float now, float x, float y, bool led, float hostX, float hostY, int puts)
        {
            if (anew) _ended = false;
            else if (_ended) return false;
            else if (led && puts == _puts && now >= _since && Far(hostX - _hostX, hostY - _hostY) > Still)
            {
                _ended = true;
                return false;
            }
            if (anew || puts != _puts || Far(x - _x, y - _y) > PutAway) _since = now + SettledSec;
            _puts = puts;
            if (now < _since)
            {
                _x = x;
                _y = y;
                _hostX = hostX;
                _hostY = hostY;
                By = 0f;
            }
            By = Math.Max(By, Far(x - _x, y - _y));
            For = now - _since;
            return true;
        }

        private static float Far(float x, float y) => (float)Math.Sqrt(x * x + y * y);
    }
}
#endif

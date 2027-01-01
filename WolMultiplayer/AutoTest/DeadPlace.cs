#if DEBUG
using System;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// A dead wizard lies where it died (Invariants). It is put somewhere else at once by the game (into a boss room) or by a test, which puts the whole party beside the next enemies,
    /// the dead with it; both are counted on every screen (WizardMoves.PutsOf), and from then on it lies there. By the count, not by the distance: a jump that nobody counted is a
    /// fault however far it goes. playthrough-earth 2026-12-29_20-50-34 had eleven breaches on each screen, all of them such places of the test. Uses no Unity type: unit tests.
    /// </summary>
    internal sealed class DeadPlace
    {
        internal const float SettleSec = 1.5f;  // a blow may still push the body, and a guest's follows the host's word
        internal const float MoveLimit = 2f;    // units

        private float _since, _x, _y;
        private int _puts;
        private bool _dead, _lies;

        /// <summary>Every frame. How far it has moved from where it lay; 0 while that is no fault.</summary>
        internal float Look(bool dead, float x, float y, int puts, float now)
        {
            if (!dead) Forget();
            else if (!_dead || puts != _puts)
            {
                _dead = true;
                _lies = false;
                _since = now;
                _puts = puts;
            }
            if (!_dead || now - _since < SettleSec) return 0f;
            if (!_lies)
            {
                _lies = true;
                _x = x;
                _y = y;
            }
            float moved = (float)Math.Sqrt((x - _x) * (x - _x) + (y - _y) * (y - _y));
            return moved > MoveLimit ? moved : 0f;
        }

        internal void Forget() => _dead = _lies = false;
    }
}
#endif

using System;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// For the recorder: where a body that dashes turned. It writes the place of an enemy every 0.12 s, and the last boss goes 5 units in that time. Of his dash and the next one
    /// the corner was missing, so the host's way seemed to cut it, and a guest that showed him right there was 1.6 units beside it
    /// (boss-sync-last3 2026-12-30_06-42-33, 18.6 s). Uses no Unity type.
    /// </summary>
    internal struct Corners
    {
        private const float Dashes = 0.2f, Moves = 0.05f; // units in a frame; in some frames the physics makes no step
        private const float TurnCos = 0.866f;             // 30 degrees

        private bool _known;
        private float _x, _y, _stepX, _stepY;

        /// <summary>Every frame. Whether it turned out of a dash, and where: that was its place until now.</summary>
        internal bool Turned(float x, float y, out float cornerX, out float cornerY)
        {
            cornerX = _x;
            cornerY = _y;
            float stepX = x - _x, stepY = y - _y;
            float step = (float)Math.Sqrt(stepX * stepX + stepY * stepY), before = (float)Math.Sqrt(_stepX * _stepX + _stepY * _stepY);
            if (_known && step < Moves) return false;
            bool turned = _known && before >= Dashes && stepX * _stepX + stepY * _stepY < TurnCos * step * before;
            // The last step of a dash can be a short one: it still counts as a dash then.
            if (turned || step >= Dashes || before < Dashes)
            {
                _stepX = _known ? stepX : 0f;
                _stepY = _known ? stepY : 0f;
            }
            _known = true;
            _x = x;
            _y = y;
            return turned;
        }
    }
}

#if DEBUG
namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// How often a wizard on a guest goes against its way, picture by picture. In the notch between two pillars the physics of the game pushes the host's own wizard to and fro by 0.02 to
    /// 0.06 units, without the mod, and its copy on a guest goes after that: 3 steps back in 0.4 s, none wider than half a pixel (moved-aside 2027-01-02_06-18-45, 113.5 s). So a step back of a
    /// wizard that follows the host's does not count right after one of the host's. The size says nothing: those of the fault that this looks for (0.01 to 0.03 units each, for as long as the
    /// pillars stand, while the host's wizard stands still) are as small. Uses no Unity type.
    /// </summary>
    internal sealed class StepsBack
    {
        internal const float Least = 0.01f;    // units in a picture
        internal const float AfterSec = 0.1f;  // the line, a picture on each screen, and the few steps in which a copy goes after it

        private float _x, _y, _stepX, _stepY;
        private float _hostX, _hostY, _hostStepX, _hostStepY, _hostBackAt = float.MinValue;
        private bool _known;

        /// <summary>Of its own accord.</summary>
        internal int Count { get; private set; }
        /// <summary>After the host's. Left out of Count.</summary>
        internal int WithHost { get; private set; }

        /// <param name="follows">A copy, which goes after the host's wizard. A guest's own does not: each of its steps back counts.</param>
        /// <param name="counts">Not yet: only its way is looked at.</param>
        internal void Look(float now, float x, float y, float hostX, float hostY, bool follows, bool counts)
        {
            if (!_known)
            {
                _known = true;
                _x = x;
                _y = y;
                _hostX = hostX;
                _hostY = hostY;
                return;
            }
            float hostStepX = hostX - _hostX, hostStepY = hostY - _hostY;
            if (IsStep(hostStepX, hostStepY)) // no news came, or it stood: its way is the one before
            {
                if (hostStepX * _hostStepX + hostStepY * _hostStepY < 0f) _hostBackAt = now;
                _hostX = hostX;
                _hostY = hostY;
                _hostStepX = hostStepX;
                _hostStepY = hostStepY;
            }
            float stepX = x - _x, stepY = y - _y;
            if (counts && IsStep(stepX, stepY) && stepX * _stepX + stepY * _stepY < 0f)
            {
                if (follows && now - _hostBackAt <= AfterSec) WithHost++;
                else Count++;
            }
            _x = x;
            _y = y;
            _stepX = stepX;
            _stepY = stepY;
        }

        private static bool IsStep(float x, float y) => x * x + y * y > Least * Least;
    }
}
#endif

using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// The targets of all phantom knights here. A knight knows its own only as it sets out. One that did so just as its target was thrown had seen it at one place and struck
    /// 3.5 units from the host's (shots-apart 2026-12-31_18-50-15); the others of its cast had watched the same target all the time.
    /// </summary>
    internal sealed class FleeingTargets
    {
        private readonly Dictionary<int, FleeingTarget> _all = new Dictionary<int, FleeingTarget>();

        internal void Sees(int whom, float now, float x, float y)
        {
            if (!_all.TryGetValue(whom, out var its)) _all[whom] = its = new FleeingTarget();
            its.Sees(now, x, y);
        }

        /// <param name="fromX">Where the knight stands.</param>
        internal bool Flees(int whom, float fromX, float fromY) => _all.TryGetValue(whom, out var its) && its.Flees(fromX, fromY);

        internal void Clear() => _all.Clear();
    }

    /// <summary>
    /// How fast the target of a guest's phantom knight goes away from it, by where it stood in the last steps. The speed of a copy's body says nothing: the
    /// stream places it.
    /// </summary>
    internal sealed class FleeingTarget
    {
        /// <summary>
        /// Units a second. In 36 recordings of 31 December 577 of 583 strikes at a wizard were at one that went away more slowly, and none of these came more than
        /// 1.5 units from the host's. Nobody walks so fast: it was thrown, or dashes.
        /// </summary>
        internal const float Fast = 8f;

        private const float LeastSec = 0.03f, MostSec = 0.12f; // over so long: a throw shows two frames after it began
        private const int Kept = 16;

        private readonly float[] _at = new float[Kept], _x = new float[Kept], _y = new float[Kept];
        private int _count;

        internal void Sees(float now, float x, float y)
        {
            if (_count > 0 && _at[(_count - 1) % Kept] == now) return; // another knight in the same step
            int i = _count++ % Kept;
            _at[i] = now;
            _x[i] = x;
            _y[i] = y;
        }

        /// <param name="fromX">Where the knight stands.</param>
        internal bool Flees(float fromX, float fromY)
        {
            if (_count == 0) return false;
            int last = (_count - 1) % Kept;
            for (int back = 1; back < Math.Min(_count, Kept); back++)
            {
                int then = (_count - 1 - back) % Kept;
                float since = _at[last] - _at[then];
                if (since < LeastSec) continue;
                if (since > MostSec) return false;
                float wayX = _x[last] - fromX, wayY = _y[last] - fromY, far = (float)Math.Sqrt(wayX * wayX + wayY * wayY);
                if (far <= 0f) return false;
                return ((_x[last] - _x[then]) * wayX + (_y[last] - _y[then]) * wayY) / far >= Fast * since;
            }
            return false;
        }
    }
}

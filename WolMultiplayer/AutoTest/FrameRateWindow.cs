#if DEBUG
using System;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// The frames of ten seconds, for the invariant of the frame rate. In swing-turn-versus 2026-12-30_00-48-33 both games stood still for 7 s in the same moment, and their main threads
    /// waited: the computer was full. That says nothing about the mod, so such a frame is left out and only noted. It counts as ever if the thread worked in it, if a stage of the mod took
    /// most of it (one that waits for a lock works as little), or if a run has more of them than MostSec. Uses no Unity type.
    /// </summary>
    internal sealed class FrameRateWindow
    {
        internal const float WindowSec = 10f, StillSec = 1f, MostSec = 20f;
        private const double Worked = 0.1; // of the frame

        private const float Limit = 15f; // frames per second

        /// <summary>Fewer frames per second than this are too few. cap: what the test asked for (-TargetFps), 0 for none. A test that asks
        /// for less than 30 gets half of it: slow-guest asks for 15 itself, and its 15 were a breach (2026-12-30).</summary>
        internal static float LimitFor(int cap) => cap > 0 ? Math.Min(Limit, cap / 2f) : Limit;

        private int _frames;
        private float _sec, _still;
        private double _cpuBefore;

        /// <summary>What was left out of this run so far, in seconds.</summary>
        internal float LeftOut { get; private set; }

        internal void Restart()
        {
            _frames = 0;
            _sec = _still = 0f;
        }

        /// <summary>A frame that took so long. cpuMs: how long the main thread ran since the last call. modMs: the longest stage of the mod itself in it.
        /// True: the window is full, and says its frames per second.</summary>
        internal bool Frame(float sec, double cpuMs, double modMs, out float perSec, out float still)
        {
            // The stages before this one ran before the last call, but their time is part of this frame.
            double ran = Math.Max(cpuMs, _cpuBefore);
            _cpuBefore = cpuMs;
            if (sec >= StillSec && ran < Worked * 1000 * sec && modMs < Worked * 1000 * sec && LeftOut + sec <= MostSec)
            {
                LeftOut += sec;
                _still += sec;
            }
            else
            {
                _frames++;
                _sec += sec;
            }
            still = _still;
            perSec = _sec > 0f ? _frames / _sec : 0f;
            return _sec >= WindowSec;
        }
    }
}
#endif

using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Time that a shot was given before its Start, which sets its clocks anew: that much is to be given again. A Start comes in the frame in which the shot was made or in the next,
    /// so an older note is of a shot that had its Start already. Uses no Unity type.
    /// </summary>
    internal sealed class EarlyTime
    {
        private const int Frames = 1;
        /// <summary>To add instead of a time: the flight is over. No time given before or after changes that.</summary>
        internal const float Over = float.NegativeInfinity;
        internal static bool IsOver(float sec) => float.IsNegativeInfinity(sec);

        private readonly Dictionary<int, float> _sec = new Dictionary<int, float>();
        private int _last; // the frame of the newest note

        internal void Add(int shot, float sec, int frame)
        {
            if (frame - _last > Frames) _sec.Clear();
            _last = frame;
            _sec.TryGetValue(shot, out float had);
            _sec[shot] = had + sec;
        }

        /// <summary>Its Start is over. What it had been given before; 0: nothing.</summary>
        internal float Take(int shot, int frame)
        {
            if (!_sec.TryGetValue(shot, out float sec)) return 0f;
            _sec.Remove(shot);
            return frame - _last > Frames ? 0f : sec;
        }

        internal void Clear()
        {
            _sec.Clear();
            _last = 0;
        }
    }
}

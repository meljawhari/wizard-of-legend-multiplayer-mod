using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// The clocks of one thing that stands still for a moment, and is to go on as if it had not stood. What was left of each as it came to a stand is left of it as it goes on.
    /// A Fire Mine bends and gets faster for 0.75 s and smokes from then on. One that stood 0.12 s for the host's word had its clock run on, so it smoked where it stood, 1.9 units before the
    /// place of the host's (moments-random-versus 2027-01-01_17-06-38, 30.5 s).
    /// </summary>
    internal sealed class StandingClocks
    {
        internal const float AtLeast = 0.1f; // while it stands, no clock has less left: it would run out in a long picture, before anybody looks at it again

        private struct One
        {
            internal float Left, End;
        }

        private readonly Dictionary<int, One> _all = new Dictionary<int, One>();

        /// <summary>It stands. To be asked in each picture, also for a clock that begins meanwhile.</summary>
        /// <param name="end">When it ends now.</param>
        /// <returns>When it is to end.</returns>
        internal float Stand(int clock, float end, float now)
        {
            if (!_all.TryGetValue(clock, out var one) || one.End != end) // new, or somebody else has set it
            {
                if (end <= now) return end; // it is over
                one.Left = end - now;
            }
            one.End = now + Math.Max(one.Left, AtLeast);
            _all[clock] = one;
            return one.End;
        }

        /// <summary>It goes on. When that clock ends then; one that did not stand ends as before.</summary>
        internal float GoOn(int clock, float end, float now) => _all.TryGetValue(clock, out var one) && one.End == end ? now + one.Left : end;
    }
}

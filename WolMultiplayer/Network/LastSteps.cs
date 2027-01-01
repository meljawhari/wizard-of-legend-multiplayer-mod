using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// The game ends, turns and stops its shots once per picture, and moves them a hundred times a second. This says when a shot that is only waiting for the next
    /// picture has flown far enough: as far as it could at sixty pictures a second. Uses no Unity type.
    /// </summary>
    internal sealed class LastSteps
    {
        internal enum Waits { ForNothing, ForItsEnd, ForItsNextStage }

        internal const float PictureSec = 1f / 60f;
        private const int Most = 256;
        private const int OldFrames = 600;

        private struct Seen
        {
            public Waits For;
            public int Frame;   // in which it began to wait
            public float Flown; // since then
        }

        private readonly Dictionary<int, Seen> _seen = new Dictionary<int, Seen>();

        /// <summary>Asked in every step of the physics. True: it stays where it is in this one.</summary>
        /// <param name="frame">The number of the picture. The game acts on the wait at the end of the one in which it began. What still flies after that is meant to.</param>
        internal bool Holds(int shot, Waits waits, int frame, float stepSec)
        {
            if (waits == Waits.ForNothing)
            {
                if (_seen.Count > 0) _seen.Remove(shot);
                return false;
            }
            if (!_seen.TryGetValue(shot, out var seen) || seen.For != waits)
            {
                if (_seen.Count >= Most) Forget(frame);
                seen = new Seen { For = waits, Frame = frame };
            }
            if (seen.Frame != frame) return false;
            bool holds = seen.Flown >= PictureSec;
            seen.Flown += stepSec;
            _seen[shot] = seen;
            return holds;
        }

        internal void Clear() => _seen.Clear();

        private void Forget(int frame)
        {
            foreach (int shot in new List<int>(_seen.Keys))
                if (frame - _seen[shot].Frame > OldFrames) _seen.Remove(shot);
        }
    }
}

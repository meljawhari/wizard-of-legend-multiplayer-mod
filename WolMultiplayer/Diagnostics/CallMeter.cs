#if DEBUG
namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// How long calls of one sort took since it was last asked, and the longest of them with the stage that made it. A call inside another counts once. One thread.
    /// The caller gives the time in ticks. No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class CallMeter
    {
        private int _depth;
        private long _from, _all, _longest;
        private string _by = "";

        internal void Begin(long now)
        {
            if (_depth++ == 0) _from = now;
        }

        internal void End(long now, string stage)
        {
            if (_depth == 0 || --_depth > 0) return;
            long took = now - _from;
            _all += took;
            if (took <= _longest) return;
            _longest = took;
            _by = stage;
        }

        internal CallTimes Take()
        {
            var times = new CallTimes { All = _all, Longest = _longest, By = _by };
            _all = _longest = 0;
            _by = "";
            return times;
        }
    }

    internal struct CallTimes
    {
        internal long All, Longest;
        internal string By;
    }
}
#endif

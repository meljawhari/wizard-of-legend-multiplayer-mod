using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // Guest: what a bonus was, and how long it had yet, before each of a wizard's last casts, which set it anew (SpeedPerRest). A cast that the host's wizard never made is taken out,
    // and the bonus is what it would be without that cast. Uses no Unity type.
    internal sealed class BonusBefore
    {
        private const int Most = 8;         // casts within a round trip
        private const float LongestSec = 5f; // no word about a cast comes later

        private struct Before
        {
            internal CastId Cast;
            internal float Value, Until, At;
        }

        private readonly List<Before> _casts = new List<Before>();

        /// <summary>This cast is about to set the bonus anew. left: how long the present one would have run on, 0 = there is none.</summary>
        internal void Begins(CastId cast, float value, float left, float now)
        {
            _casts.RemoveAll(one => now - one.At > LongestSec);
            if (_casts.Count == Most) _casts.RemoveAt(0);
            _casts.Add(new Before { Cast = cast, Value = left > 0f ? value : 0f, Until = now + left, At = now });
        }

        /// <summary>The host's wizard never made these casts.</summary>
        /// <param name="value">What the bonus has to be now, 0 = none.</param>
        /// <param name="left">For how long yet.</param>
        /// <returns>False: nothing changes, for none of them is known, or a later cast has set the bonus anew.</returns>
        internal bool NeverWas(Predicate<CastId> which, float now, out float value, out float left)
        {
            value = left = 0f;
            bool changes = false;
            for (int i = _casts.Count - 1; i >= 0; i--)
            {
                var one = _casts[i];
                if (!which(one.Cast)) continue;
                _casts.RemoveAt(i);
                if (i < _casts.Count)
                {
                    var next = _casts[i];
                    next.Value = one.Value;
                    next.Until = one.Until;
                    _casts[i] = next;
                    continue;
                }
                changes = true;
                left = Math.Max(0f, one.Until - now);
                value = left > 0f ? one.Value : 0f;
            }
            return changes;
        }

        internal void Clear() => _casts.Clear();
    }
}

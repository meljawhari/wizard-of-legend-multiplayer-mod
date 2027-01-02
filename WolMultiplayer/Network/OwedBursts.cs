using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// An arc of fire bursts at each thing that it strikes and flies on. The host's word breaks the thing on a guest's screen while the guest's own arc is still on its way there: it was 2.0 to 2.2
    /// units off, where the host's had been 1.0 to 1.2 as it burst (ground-aims 2026-12-31_22-55-03, 19.2 s: three icicles, no burst). So the burst is owed until an arc is there.
    /// The same for the cry of an Aqua Dragon at a thing that it breaks (DragonFlights).
    /// </summary>
    internal sealed class OwedBursts
    {
        internal const float There = 1.3f;     // as near as the host's arcs were
        internal const float Passes = 2f;      // or as near as this, once it goes away again
        internal const float ComesFrom = 4.5f; // further off none is on its way to this thing: 2 units, and a tenth of a second of its flight
        internal const float WaitsSec = 0.25f;

        private struct One
        {
            internal float X, Y, Until, Last;
        }

        private readonly List<One> _owed = new List<One>();

        internal bool Any => _owed.Count > 0;

        internal void Owe(float x, float y, float away, float now)
        {
            if (away <= ComesFrom) _owed.Add(new One { X = x, Y = y, Until = now + WaitsSec, Last = away });
        }

        /// <summary>Each picture. away: how far the nearest arc is from that place, or more than ComesFrom for none.</summary>
        internal void Look(float now, Func<float, float, float> away, Action<float, float> burst)
        {
            for (int i = _owed.Count - 1; i >= 0; i--)
            {
                var one = _owed[i];
                float here = away(one.X, one.Y);
                bool bursts = here <= There || here <= Passes && here > one.Last;
                if (bursts || now >= one.Until) _owed.RemoveAt(i);
                else
                {
                    one.Last = here;
                    _owed[i] = one;
                }
                if (bursts) burst(one.X, one.Y);
            }
        }

        internal void Clear() => _owed.Clear();
    }
}

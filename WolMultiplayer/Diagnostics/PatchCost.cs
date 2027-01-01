#if DEBUG
using System;
using System.Diagnostics;

namespace WolMultiplayer.Diagnostics
{
    // Test builds: how long the mod's patches for refused casts take inside the game's methods (CastMakers before and after a
    // method, RefusedAttacks as an attack is named). Harmony's own wrapping is not in it. FrameCauses writes it into
    // modMsPerSec as a row of its own. Game thread only; the patches it times do not call each other.
    internal struct PatchCost : IDisposable
    {
        private static long _ticks;
        private long _from;

        internal static PatchCost Measure() => new PatchCost { _from = Stopwatch.GetTimestamp() };

        public void Dispose() => _ticks += Stopwatch.GetTimestamp() - _from;

        /// <summary>The ticks since the last call.</summary>
        internal static long Take()
        {
            long ticks = _ticks;
            _ticks = 0;
            return ticks;
        }
    }
}
#endif

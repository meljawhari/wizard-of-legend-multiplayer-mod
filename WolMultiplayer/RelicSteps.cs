using System;
using System.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    /// <summary>
    /// How long one relic of a friend takes to put on or take off. RunRestore spreads them over pictures, but cannot cut a single one, so the log names each over LeastMs.
    /// "Garbage collections" 1 or more: the time is the collector's, which comes in whatever happens to run.
    /// </summary>
    internal static class RelicSteps
    {
        private const double LeastMs = 30;
        private static readonly Stopwatch _watch = new Stopwatch();
        private static int _collections;
#if DEBUG
        internal static double LongestMs; // since a test set it to 0
#endif

        internal static void Begin()
        {
            _collections = GC.CollectionCount(0);
            _watch.Reset();
            _watch.Start();
        }

        internal static void End(string what, string relic, int slot)
        {
            double ms = _watch.Elapsed.TotalMilliseconds;
#if DEBUG
            LongestMs = Math.Max(LongestMs, ms);
#endif
            if (ms < LeastMs) return;
            Plugin.Log.LogInfo($"[Run] {what} {ThrottledLog.Printable(relic, 64)} for P{slot} took {ms:F0} ms, garbage collections meanwhile {GC.CollectionCount(0) - _collections}");
        }
    }
}

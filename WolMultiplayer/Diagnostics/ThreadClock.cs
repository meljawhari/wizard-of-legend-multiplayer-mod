#if DEBUG
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// How long this thread itself has worked. A stopwatch also counts the time for which Windows gave the processor to another program, and GetThreadTimes knows only steps of
    /// 16 ms. The processor's own count per thread is exact. How many of its steps a millisecond has is measured once: the most in a few short stretches, as a thread
    /// that is put aside gets fewer, and never more.
    /// </summary>
    internal static class ThreadClock
    {
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] private static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);

        private static double _perMs;

        private static ulong Cycles() => QueryThreadCycleTime(GetCurrentThread(), out ulong cycles) ? cycles : 0;

        /// <summary>To be called once before anything is measured. It takes 10 ms.</summary>
        internal static void Measure()
        {
            if (_perMs > 0) return;
            for (int i = 0; i < 10; i++)
            {
                var watch = Stopwatch.StartNew();
                ulong from = Cycles();
                while (watch.Elapsed.TotalMilliseconds < 1) { }
                _perMs = Math.Max(_perMs, (Cycles() - from) / watch.Elapsed.TotalMilliseconds);
            }
        }

        internal static double NowMs => _perMs > 0 ? Cycles() / _perMs : 0;
    }
}
#endif

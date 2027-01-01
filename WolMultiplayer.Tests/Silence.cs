// The clock that says when a test hangs. The tests of tools/SyncCompare, tools/Catalog and tools/NetChaos use this file too: nothing in it knows what a test is.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WolMultiplayer.Tests
{
    /// <summary>Time without a sign of life, as far as it speaks against the one who gives none. While every thread of this process waits, that is the time of the clock: what they wait for does not come.
    /// While one wants to compute, it is what the process has computed: a loop without an end comes to its limit, only later on a full computer, and whoever gets no processor does not.
    /// At the lowest priority, beside a merge check on the same cores, a test computed less than a second in a minute and was called hanging (OrdersTests.ASwapAndAPress, 2026-12-31 00:52): who only
    /// looks from time to time is woken at once and counted on.</summary>
    internal sealed class Silence
    {
        internal const int SettleMs = 500; // looking at the threads takes some milliseconds: so often, and never for a short wait
        private const int LookMs = 20;     // at most this much counts between two looks: a computer that does not let the one who looks run does not let the others either

        private readonly Func<long> _clock;
        private readonly Func<double> _computed;
        private readonly Func<bool> _wantsToCompute;
        private long _last;
        private double _computedThen, _counted, _open;

        internal Silence() : this(FromNow(), ComputedMs, WantsToCompute) { }

        /// <param name="clock">milliseconds</param>
        /// <param name="computed">milliseconds of all threads together</param>
        internal Silence(Func<long> clock, Func<double> computed, Func<bool> wantsToCompute)
        {
            _clock = clock;
            _computed = computed;
            _wantsToCompute = wantsToCompute;
            _last = clock();
            _computedThen = computed();
        }

        /// <summary>What did not count because the processor was given to others.</summary>
        internal double WithoutProcessorMs { get; private set; }

        internal double Ms
        {
            get
            {
                long now = _clock();
                _open += Math.Min(now - _last, LookMs);
                _last = now;
                if (_open >= SettleMs)
                {
                    double computed = _computed(), counts = _wantsToCompute() ? Math.Min(_open, computed - _computedThen) : _open;
                    _counted += counts;
                    WithoutProcessorMs += _open - counts;
                    _computedThen = computed;
                    _open = 0;
                }
                return _counted + _open;
            }
        }

        private static Func<long> FromNow()
        {
            var clock = Stopwatch.StartNew();
            return () => clock.ElapsedMilliseconds;
        }

        private static double ComputedMs()
        {
            using var me = Process.GetCurrentProcess();
            return me.TotalProcessorTime.TotalMilliseconds;
        }

        // Any thread but the one that asks. One that waits for its memory to come back from the disk cannot go on either.
        private static bool WantsToCompute()
        {
            if (!OperatingSystem.IsWindows()) return false;
            int asks = GetCurrentThreadId();
            using var me = Process.GetCurrentProcess();
            foreach (ProcessThread thread in me.Threads)
                using (thread)
                    try
                    {
                        if (thread.Id == asks) continue;
                        if (Wants(thread.ThreadState, thread.ThreadState == ThreadState.Wait ? thread.WaitReason : ThreadWaitReason.Unknown)) return true;
                    }
                    catch (InvalidOperationException) { } // it has ended, or does not wait any more
            return false;
        }

        internal static bool Wants(ThreadState state, ThreadWaitReason why) =>
            state == ThreadState.Ready || state == ThreadState.Running || state == ThreadState.Standby || state == ThreadState.Transition
            || state == ThreadState.Wait && (why == ThreadWaitReason.PageIn || why == ThreadWaitReason.VirtualMemory);

        [DllImport("kernel32.dll")] private static extern int GetCurrentThreadId();
    }
}

// Waiting in tests. What a test waits for is always the event itself; a limit only says when to stop hoping.
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace WolMultiplayer.Tests
{
    // A clock for such limits. It counts at most lookMs between two looks: while a busy computer does not let the test
    // run, the other threads that it waits for do not run either, and that time says nothing about the mod.
    internal sealed class Patience
    {
        private readonly int _lookMs;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private long _last, _counted;

        internal Patience(int lookMs = 20) { _lookMs = lookMs; }

        internal long Ms
        {
            get
            {
                long now = _clock.ElapsedMilliseconds;
                _counted += Math.Min(now - _last, _lookMs);
                _last = now;
                return _counted;
            }
        }
    }

    internal static class Wait
    {
        internal static bool Until(Func<bool> done, int ms)
        {
            var clock = new Silence();
            while (!done())
            {
                if (clock.Ms > ms) return false;
                Thread.Sleep(2);
            }
            return true;
        }

        internal static bool Take<TItem>(BlockingCollection<TItem> queue, out TItem item, int ms)
        {
            var clock = new Silence();
            while (!queue.TryTake(out item!, 10))
                if (clock.Ms > ms) return false;
            return true;
        }

        internal static bool End(Thread thread, int ms) => End(thread, ms, () => 0);

        // signs: a number that changes whenever the thread shows that it goes on. The limit begins again then.
        internal static bool End(Thread thread, int ms, Func<int> signs) => End(thread, ms, signs, out _);

        /// <param name="withoutProcessorMs">The longest silence in which others had the processor: what did not count of it.</param>
        internal static bool End(Thread thread, int ms, Func<int> signs, out double withoutProcessorMs)
        {
            withoutProcessorMs = 0;
            var clock = new Silence();
            int seen = signs();
            while (!thread.Join(20))
            {
                if (signs() != seen) { seen = signs(); clock = new Silence(); }
                bool over = clock.Ms > ms;
                withoutProcessorMs = Math.Max(withoutProcessorMs, clock.WithoutProcessorMs);
                if (over) return false;
            }
            return true;
        }

        /// <summary>For a test that waits for another program. A full computer can leave one standing for more than a minute, so it is a sign of life that
        /// the program is still there, for five minutes. done waits a moment itself, 200 ms at most.
        /// news: a number that changes whenever the program shows that it goes on. The five minutes begin again then.</summary>
        internal static bool ForProgram(Func<bool> done, Func<int>? news = null)
        {
            var clock = new Patience(250);
            int seen = news?.Invoke() ?? 0;
            while (!done())
            {
                int now = news?.Invoke() ?? 0;
                if (now != seen) { seen = now; clock = new Patience(250); }
                if (clock.Ms > 5 * 60000) return false;
                T.GoesOn();
            }
            return true;
        }

        // For a call that must not hold its caller. One that does holds it every time, a busy computer only now and then:
        // so the limit has to be kept in one of three tries.
        internal static void IsQuick(long limitMs, string what, Func<long> tookMs)
        {
            long best = long.MaxValue;
            for (int i = 0; i < 3 && best >= limitMs; i++) best = Math.Min(best, tookMs());
            T.Check(best < limitMs, $"{what}: {best} ms in the best of three tries");
        }

        // What the calling thread has computed so far, without the time that others had the processor.
        internal static double ComputedMs()
        {
            if (!OperatingSystem.IsWindows()) return Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
            if (!GetThreadTimes(GetCurrentThread(), out _, out _, out long kernel, out long user)) throw new InvalidOperationException("GetThreadTimes");
            return (kernel + user) / 10000.0;
        }

        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] private static extern bool GetThreadTimes(IntPtr thread, out long created, out long ended, out long kernel, out long user);
    }
}

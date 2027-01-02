#if DEBUG
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using WolMultiplayer.Network;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// Test builds: what the game's thread does while one stage of the mod lasts long. The clock and the thread's own time only say that it did not run. Windows says why: it was
    /// ready and no processor was free, or it waited for something. "broken props" stood for 269 ms, "message handlers" for 246 (moments-random-fight 2026-12-29_19-04-59,
    /// playthrough-air 2026-12-29_21-23-36), and nothing told a full computer from a lock. A thread of its own looks, and only at a stage that has lasted a while.
    /// </summary>
    internal sealed class StageWatch
    {
        private const int EveryMs = 15;
        private const double LongMs = 30;

        private readonly StageStands _seen = new StageStands();
        private readonly WhoRan _ran = new WhoRan();
        private readonly int _gameThread = GetCurrentThreadId(); // made on it
        private volatile bool _over;

        internal StageWatch() => new Thread(Watch) { IsBackground = true, Name = "stage watch" }.Start();

        internal void Stop() => _over = true;

        /// <summary>Since the last time, by stage.</summary>
        internal StageStands.Sums Take() { lock (_seen) return _seen.Take(); }
        internal WhoRan.Sums TakeRan() { lock (_seen) return _ran.Take(); }

        private void Watch()
        {
            NetThread.RaisePriority(); // on a full computer it would look too late itself
            var look = new ThreadLook();
            while (!_over)
            {
                Thread.Sleep(EveryMs);
                long since = Pump.StageSince;
                double lasts = since == 0 ? 0 : (Stopwatch.GetTimestamp() - since) * 1000.0 / Stopwatch.Frequency;
                if (lasts < LongMs) continue;
                string stage = Pump.Current;
                if (!look.At(_gameThread, out int state, out int reason) || Pump.StageSince != since) continue;
                lock (_seen)
                {
                    _seen.See(stage, since, ComputerLoad.NowMs, state, reason);
                    if (_ran.Due(since, ComputerLoad.NowMs)) _ran.See(since, ComputerLoad.NowMs, look.Programs(), look.Own(_gameThread));
                }
            }
            look.Free();
        }

        [DllImport("kernel32.dll")] private static extern int GetCurrentThreadId();
    }
}
#endif

#if DEBUG
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>What was seen of a thread in the stages. Uses no Unity type.</summary>
    internal sealed class StageStands
    {
        internal struct Sums
        {
            public string ReadyIn, WaitedIn; // the stage with the most of it, "" = none
            public double ReadyMs, WaitedMs;
            public int Reason; // of the last wait seen there
        }

        private const int Ready = 1, Standby = 3, Waiting = 5, DeferredReady = 7; // Windows: KTHREAD_STATE
        private const double MostAtOnceMs = 40; // the looks themselves can come late, and nobody saw what was between

        private readonly Dictionary<string, double> _ready = new Dictionary<string, double>(), _waited = new Dictionary<string, double>();
        private readonly Dictionary<string, int> _reasons = new Dictionary<string, int>();
        private long _since;
        private double _lookedAt;

        /// <summary>since: tells one run of a stage from the next. The first look at a run counts nothing: what was before it is not known.</summary>
        internal void See(string stage, long since, double nowMs, int state, int reason)
        {
            double was = _since == since ? Math.Min(nowMs - _lookedAt, MostAtOnceMs) : 0;
            _since = since;
            _lookedAt = nowMs;
            if (state == Ready || state == Standby || state == DeferredReady) Add(_ready, stage, was);
            else if (state == Waiting)
            {
                Add(_waited, stage, was);
                _reasons[stage] = reason;
            }
        }

        private static void Add(Dictionary<string, double> to, string stage, double ms) => to[stage] = (to.TryGetValue(stage, out double had) ? had : 0) + ms;

        internal Sums Take()
        {
            var sums = new Sums { ReadyIn = "", WaitedIn = "" };
            foreach (var one in _ready) if (one.Value > sums.ReadyMs) { sums.ReadyMs = one.Value; sums.ReadyIn = one.Key; }
            foreach (var one in _waited) if (one.Value > sums.WaitedMs) { sums.WaitedMs = one.Value; sums.WaitedIn = one.Key; }
            if (sums.WaitedIn != "") sums.Reason = _reasons[sums.WaitedIn];
            _ready.Clear();
            _waited.Clear();
            _reasons.Clear();
            return sums;
        }
    }

    /// <summary>What Windows says of one thread of this program. 64 bit only, as the game is.</summary>
    internal sealed class ThreadLook
    {
        private const int Processes = 5, TooSmall = unchecked((int)0xC0000004);
        private const int ThreadsAt = 0x100, ThreadSize = 0x50, CountAt = 4, ProcessIdAt = 0x50, ThreadIdAt = 48, StateAt = 68, ReasonAt = 72;

        private IntPtr _list = IntPtr.Zero;
        private int _size = 1 << 20;
        private readonly int _process = GetCurrentProcessId();

        internal bool At(int thread, out int state, out int reason)
        {
            state = reason = -1;
            if (IntPtr.Size != 8) return false;
            if (_list == IntPtr.Zero) _list = Marshal.AllocHGlobal(_size);
            int answer = NtQuerySystemInformation(Processes, _list, _size, out int needed);
            if (answer == TooSmall)
            {
                Free();
                _size = needed + (1 << 18);
                return false; // the next look has room
            }
            if (answer != 0) return false;
            for (long at = _list.ToInt64(); ;)
            {
                if (Marshal.ReadInt64(new IntPtr(at + ProcessIdAt)) == _process)
                {
                    int count = Marshal.ReadInt32(new IntPtr(at + CountAt));
                    for (int i = 0; i < count; i++)
                    {
                        long one = at + ThreadsAt + (long)i * ThreadSize;
                        if (Marshal.ReadInt64(new IntPtr(one + ThreadIdAt)) != thread) continue;
                        state = Marshal.ReadInt32(new IntPtr(one + StateAt));
                        reason = Marshal.ReadInt32(new IntPtr(one + ReasonAt));
                        return true;
                    }
                    return false;
                }
                int next = Marshal.ReadInt32(new IntPtr(at));
                if (next == 0) return false;
                at += next;
            }
        }

        internal void Free()
        {
            if (_list != IntPtr.Zero) Marshal.FreeHGlobal(_list);
            _list = IntPtr.Zero;
        }

        [DllImport("ntdll.dll")] private static extern int NtQuerySystemInformation(int what, IntPtr into, int size, out int needed);
        [DllImport("kernel32.dll")] private static extern int GetCurrentProcessId();
    }
}
#endif

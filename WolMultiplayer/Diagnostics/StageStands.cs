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

    /// <summary>
    /// Who worked while a stage stood: the game waited 2.3 s in the death of a wizard, and its program fetched 570 MB that its own main thread did not ask for (by-hand
    /// 2027-01-02_12-30-13). Whether another thread of it or another program did that, nothing said. Uses no Unity type.
    /// </summary>
    internal sealed class WhoRan
    {
        internal struct Program { public string Name; public double Ms; }
        internal struct Own { public double ThreadsMs; public uint HardFaults; public long InUse; }
        internal struct Sums
        {
            public double ForMs, MostMs, OwnThreadsMs; // ForMs 0: nothing was seen
            public string Most;
            public long HardFaults, MoreMb;
        }

        private const double LeastMs = 30;
        private const int Named = 3;

        private long _since;
        private double _from, _to;
        private Dictionary<int, Program> _first = new Dictionary<int, Program>(), _last = new Dictionary<int, Program>();
        private Own _ownFirst, _ownLast;

        /// <summary>Whether to look again. Each look makes some garbage, one name for every program: the longer a stage stands, the rarer. The last fifth of it may not be in.</summary>
        internal bool Due(long since, double nowMs) => since != _since || nowMs - _to >= Math.Max(LeastMs, (nowMs - _from) / 5);

        /// <summary>since: tells one run of a stage from the next. Only the last run is kept.</summary>
        internal void See(long since, double nowMs, Dictionary<int, Program> programs, Own own)
        {
            if (since != _since) { _since = since; _from = nowMs; _first = programs; _ownFirst = own; }
            _to = nowMs;
            _last = programs;
            _ownLast = own;
        }

        internal Sums Take()
        {
            var sums = new Sums { Most = "" };
            if (_since != 0 && _to - _from >= LeastMs)
            {
                var ran = new List<Program>();
                foreach (var one in _last)
                    ran.Add(new Program { Name = one.Value.Name, Ms = one.Value.Ms - (_first.TryGetValue(one.Key, out var was) && was.Name == one.Value.Name ? was.Ms : 0) });
                ran.Sort((a, b) => b.Ms.CompareTo(a.Ms));
                var names = new List<string>();
                for (int i = 0; i < ran.Count && i < Named; i++) names.Add($"{ran[i].Name} {ran[i].Ms:0}");
                sums.ForMs = _to - _from;
                sums.MostMs = ran.Count > 0 ? ran[0].Ms : 0;
                sums.Most = string.Join(", ", names.ToArray());
                sums.OwnThreadsMs = _ownLast.ThreadsMs - _ownFirst.ThreadsMs;
                sums.HardFaults = (long)_ownLast.HardFaults - _ownFirst.HardFaults;
                sums.MoreMb = (_ownLast.InUse - _ownFirst.InUse) >> 20;
            }
            _since = 0;
            return sums;
        }
    }

    /// <summary>What Windows says of one thread of this program. 64 bit only, as the game is.</summary>
    internal sealed class ThreadLook
    {
        private const int Processes = 5, TooSmall = unchecked((int)0xC0000004);
        private const int ThreadsAt = 0x100, ThreadSize = 0x50, CountAt = 4, ProcessIdAt = 0x50, ThreadIdAt = 48, StateAt = 68, ReasonAt = 72;
        private const int HardFaultsAt = 0x10, UserAt = 0x28, KernelAt = 0x30, NameAt = 0x38, InUseAt = 0x90;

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

        /// <summary>Of the last look: how long each program has run so far (ms), by its number; 0, which is nobody, is left out.</summary>
        internal Dictionary<int, WhoRan.Program> Programs()
        {
            var all = new Dictionary<int, WhoRan.Program>();
            if (_list == IntPtr.Zero) return all;
            for (long at = _list.ToInt64(); ;)
            {
                int id = (int)Marshal.ReadInt64(new IntPtr(at + ProcessIdAt)), letters = Marshal.ReadInt16(new IntPtr(at + NameAt)) / 2;
                long name = Marshal.ReadInt64(new IntPtr(at + NameAt + 8));
                if (id != 0 && id != _process)
                    all[id] = new WhoRan.Program { Name = name == 0 || letters <= 0 ? "?" : Marshal.PtrToStringUni(new IntPtr(name), letters), Ms = Ms(at + UserAt) + Ms(at + KernelAt) };
                int next = Marshal.ReadInt32(new IntPtr(at));
                if (next == 0) return all;
                at += next;
            }
        }

        /// <summary>Of the last look: this program without that thread.</summary>
        internal WhoRan.Own Own(int butThread)
        {
            var own = new WhoRan.Own();
            if (_list == IntPtr.Zero) return own;
            for (long at = _list.ToInt64(); ;)
            {
                if (Marshal.ReadInt64(new IntPtr(at + ProcessIdAt)) == _process)
                {
                    own.HardFaults = (uint)Marshal.ReadInt32(new IntPtr(at + HardFaultsAt));
                    own.InUse = Marshal.ReadInt64(new IntPtr(at + InUseAt));
                    int count = Marshal.ReadInt32(new IntPtr(at + CountAt));
                    for (int i = 0; i < count; i++)
                    {
                        long one = at + ThreadsAt + (long)i * ThreadSize;
                        if (Marshal.ReadInt64(new IntPtr(one + ThreadIdAt)) != butThread) own.ThreadsMs += Ms(one) + Ms(one + 8);
                    }
                    return own;
                }
                int next = Marshal.ReadInt32(new IntPtr(at));
                if (next == 0) return own;
                at += next;
            }
        }

        private static double Ms(long at) => Marshal.ReadInt64(new IntPtr(at)) / 10000.0;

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

#if DEBUG
using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace WolMultiplayer.Diagnostics
{
    // Test builds: beside every long frame ("hitchMs") the recording says what the computer and the mod did in it.
    //   hitchGc       garbage collections; then the memory in use after it (MB)
    //   hitchGcMs     only if one fell into a stage of the mod: how long that stage took with it, and which it was. The stage
    //                 is not to blame: a collection comes when enough garbage of all has come together
    //   hitchModMs    the mod's own stages; then the slowest one and its time. Its patches inside the game's methods are not in it.
    //   hitchModCpuMs how long the main thread ran in those stages (steps of 16 ms): on a full computer they take longer than they work
    //   hitchReadyMs  only if seen: how long the main thread was ready in a stage of the mod and got no processor; then which stage (StageWatch: a thread of its own looks
    //                 every 15 ms at a stage that lasts over 30). Nothing of the mod's makes that
    //   hitchWaitMs   the same for waiting: for a lock, a file, a sleep; then the stage and Windows' number of the reason
    //   hitchSendMs   how long the main thread was in sending (transport), if over 5 ms; then who made the longest send, a stage or "no stage" for a patch, and its time
    //   hitchLogMs    the same for writing lines of the log (SendAndLogTimes). Both lie in hitchModMs as far as a stage did it
    //   hitchSaveMs   the same for writing the game's save
    //   hitchBesideMs only if a stage lasted over 60 ms: how long the busiest other program ran meanwhile; then the three busiest (WhoRan)
    //   hitchThreadsMs  the same for the other threads of this game; then how many pages came from the disk and how much more memory it had in use at the end
    //   hitchCpuMs    how long the game's main thread ran (steps of 16 ms). Much less than the frame: it waited,
    //                 for the processor, the disk or the graphics card
    //   hitchBusyPct  how busy the whole computer was, up to 0.1 s before and after (ComputerLoad); then how much of its memory was in use (%)
    //   hitchFaults   pages of memory that had to be fetched
    //   hitchBetweenMs  how much of it lay between the end of the mod's work in one frame and the mod's first call in the next: there the engine draws, hands the
    //                 picture over and waits for its turn; scripts of the game that come after or before the mod's are in it too
    //   hitchOthersMs how long at most a thread that only sleeps and looks at the clock woke too late meanwhile (ComputerLoad). Little of it: the
    //                 computer still gave this game's threads their turn
    // And every ten seconds who makes the garbage and who takes the time:
    //   garbageKBps   all together, KB a second; then the mod's stages that made most; then all its stages (GarbageMeter).
    //                 What the mod draws (OnGUI) and its patches are in the first number only: the status line of the tests made 230 there, seen by nobody
    //   modMsPerSec   how long all the mod's stages took, ms a second; then those that took longest. Without its patches, but
    //                 for those of refused casts, a row of their own (PatchCost)
    [ModFeature]
    internal static class FrameCauses
    {
        private struct Sample
        {
            public double At, Cpu, ModMs, ModCpuMs, StageMs, BetweenMs;
            public int Collections;
            public uint Faults;
            public string Stage, CollectedIn;
            public double CollectedMs;
            public CallTimes Send, Log, Save;
            public StageStands.Sums Stands;
            public WhoRan.Sums Ran;
        }

        private const double GarbageSec = 10;

        // Each is taken at the start of the mod's work in a frame; the mod's own time is that of the frame before.
        private static Sample _last, _before, _now;
        private static ComputerLoad? _load;
        private static StageWatch? _watch;

        private static double _modDoneAt, _betweenMs;

        /// <summary>The mod's work of this frame is over.</summary>
        internal static void ModDone() => _modDoneAt = SyncRecorder.On ? ComputerLoad.NowMs : 0;

        /// <summary>A script runs. The first time after ModDone a new frame has begun.</summary>
        internal static void ScriptRuns()
        {
            if (_modDoneAt <= 0) return;
            _betweenMs = ComputerLoad.NowMs - _modDoneAt;
            _modDoneAt = 0;
        }

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(1, "frame causes", () => Take());

        private static void Take()
        {
            if (!SyncRecorder.On)
            {
                _last = _now = new Sample(); // the next recording begins without what came before it
                SendAndLogTimes.TakeSend();
                SendAndLogTimes.TakeLog();
                SendAndLogTimes.TakeSave();
                Pump.Garbage = Pump.Times = null;
                Pump.CpuMs = null;
                PatchCost.Take();
                HeldMemory.Stop();
                _load?.Stop();
                _load = null;
                _watch?.Stop();
                _watch = null;
                return;
            }
            _load ??= new ComputerLoad();
            _watch ??= new StageWatch();
            Pump.Garbage ??= new GarbageMeter();
            Pump.CpuMs ??= ThreadCpuMs;
            if (Pump.Garbage.Due(Time.realtimeSinceStartup, GarbageSec, out var garbage))
                SyncRecorder.Feel("garbageKBps", garbage.All, garbage.Most, garbage.Mod);
            Pump.Times ??= new GarbageMeter(System.Diagnostics.Stopwatch.Frequency / 1000.0);
            Pump.Times.Add("patches: refused casts", PatchCost.Take());
            if (Pump.Times.Due(Time.realtimeSinceStartup, GarbageSec, out var times))
                SyncRecorder.Feel("modMsPerSec", times.Mod, times.Most);
            HeldMemory.Look();
            _before = _last;
            _last = _now;
            GetThreadTimes(GetCurrentThread(), out _, out _, out long threadKernel, out long threadUser);
            var memory = new Counters { Size = (uint)Marshal.SizeOf(typeof(Counters)) };
            GetProcessMemoryInfo(GetCurrentProcess(), ref memory, memory.Size);
            _now = new Sample
            {
                At = ComputerLoad.NowMs,
                Cpu = Ms(threadKernel + threadUser),
                Collections = GC.CollectionCount(0),
                Faults = memory.PageFaults,
                ModMs = Pump.LastRunMs,
                ModCpuMs = Pump.LastRunCpuMs,
                Stage = Pump.SlowestStage,
                StageMs = Pump.SlowestStageMs,
                BetweenMs = _betweenMs,
                CollectedIn = Pump.CollectedIn,
                CollectedMs = Pump.CollectedMs,
                Send = SendAndLogTimes.TakeSend(),
                Log = SendAndLogTimes.TakeLog(),
                Save = SendAndLogTimes.TakeSave(),
                Stands = _watch!.Take(),
                Ran = _watch.TakeRan(),
            };
        }

        /// <summary>For the frame that hitchMs has just told of. It can have been long before the mod's turn in
        /// it or after: the longer one of the two times between three turns is meant.</summary>
        internal static void Report()
        {
            Sample from = _last, to = _now;
            if (_before.At > 0 && _last.At - _before.At > _now.At - _last.At) { from = _before; to = _last; }
            if (from.At <= 0) return;

            var status = new Memory { Size = (uint)Marshal.SizeOf(typeof(Memory)) };
            GlobalMemoryStatusEx(ref status);
            SyncRecorder.Feel("hitchGc", to.Collections - from.Collections, RecordWriter.Int((int)(GC.GetTotalMemory(false) >> 20)));
            if (!string.IsNullOrEmpty(to.CollectedIn)) SyncRecorder.Feel("hitchGcMs", (float)to.CollectedMs, to.CollectedIn);
            SyncRecorder.Feel("hitchModMs", (float)to.ModMs, to.Stage, (float)to.StageMs);
            SyncRecorder.Feel("hitchModCpuMs", (float)to.ModCpuMs);
            if (to.Stands.ReadyMs > 0) SyncRecorder.Feel("hitchReadyMs", (float)to.Stands.ReadyMs, to.Stands.ReadyIn);
            if (to.Stands.WaitedMs > 0) SyncRecorder.Feel("hitchWaitMs", (float)to.Stands.WaitedMs, to.Stands.WaitedIn, to.Stands.Reason);
            Tell("hitchSendMs", to.Send);
            Tell("hitchLogMs", to.Log);
            Tell("hitchSaveMs", to.Save);
            if (to.Ran.ForMs > 0)
            {
                SyncRecorder.Feel("hitchBesideMs", (float)to.Ran.MostMs, to.Ran.Most);
                SyncRecorder.Feel("hitchThreadsMs", (float)to.Ran.OwnThreadsMs, $"{to.Ran.HardFaults} pages from the disk, {to.Ran.MoreMb} MB more in use");
            }
            SyncRecorder.Feel("hitchCpuMs", (float)(to.Cpu - from.Cpu));
            SyncRecorder.Feel("hitchBusyPct", _load?.Busy(from.At, to.At) ?? 0f, RecordWriter.Int((int)status.Load));
            SyncRecorder.Feel("hitchFaults", unchecked(to.Faults - from.Faults));
            SyncRecorder.Feel("hitchBetweenMs", (float)to.BetweenMs);
            SyncRecorder.Feel("hitchOthersMs", _load?.HeldUp(from.At, to.At) ?? 0f);
        }

        private static void Tell(string what, CallTimes times)
        {
            const float LeastMs = 5f;
            float InMs(long ticks) => ticks * 1000f / System.Diagnostics.Stopwatch.Frequency;
            if (InMs(times.All) >= LeastMs) SyncRecorder.Feel(what, InMs(times.All), times.By, InMs(times.Longest));
        }

        private static double Ms(long ticks) => ticks / 10000.0;

        /// <summary>How long this thread has run so far, in steps of 16 ms. It does not count while the thread waits.</summary>
        internal static double ThreadCpuMs()
        {
            GetThreadTimes(GetCurrentThread(), out _, out _, out long kernel, out long user);
            return Ms(kernel + user);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Counters
        {
            public uint Size, PageFaults;
            public UIntPtr PeakWorkingSet, WorkingSet, PeakPaged, Paged, PeakNonPaged, NonPaged, Pagefile, PeakPagefile;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Memory
        {
            public uint Size, Load;
            public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtended;
        }

        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] private static extern bool GetThreadTimes(IntPtr thread, out long created, out long ended, out long kernel, out long user);
        [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref Memory memory);
        [DllImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo")]
        private static extern bool GetProcessMemoryInfo(IntPtr process, ref Counters counters, uint size);
    }
}
#endif

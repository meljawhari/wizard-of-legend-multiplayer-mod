using System;
using System.Collections.Generic;
#if DEBUG
using System.Diagnostics;
#endif
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The per-frame work of the mod, run from Plugin.LateUpdate as ordered stages. A stage that
    // throws is logged (throttled) and never stops the others. The order is load-bearing:
    // spawns before deaths before snapshots, world data before the scene relay.
    //
    // Built-in orders: 100 capture+send input, 110 FlushRemoteInput, 200 liveness+ping, 300 host
    // streams, 400 config sync, 500 loot events, 600 client applies, 650 registered message
    // handlers, 700 drop/notice handling + peer events, 800 host join replay, 850 biome order,
    // 950 spawn data, 970 arrive together, 990 scene relay load.
    internal static class Pump
    {
        private sealed class Stage
        {
            public int Order;
            public string Name = "";
            public Action Run = null!;
        }

        private sealed class FaultLog
        {
            public float LastAt;
            public int Suppressed;
        }

        private const float FaultLogIntervalSec = 2f;

        private static readonly List<Stage> _stages = new List<Stage>();
        private static readonly Dictionary<string, FaultLog> _faults = new Dictionary<string, FaultLog>();

        // From Plugin.Awake or a feature's Init only. Equal orders run in the order they were added.
        internal static void Add(int order, string name, Action stage)
        {
            int at = _stages.Count;
            while (at > 0 && _stages[at - 1].Order > order) at--;
            _stages.Insert(at, new Stage { Order = order, Name = name, Run = stage });
        }

#if DEBUG
        // How long the mod's stages took in the last complete run, and which of them took longest.
        internal static double LastRunMs { get; private set; }
        internal static Func<double>? CpuMs; // how long the main thread ran so far, while a recording runs
        internal static double LastRunCpuMs { get; private set; } // how long the main thread ran in it, while a recording runs
        internal static string SlowestStage { get; private set; } = "";
        internal static double SlowestStageMs { get; private set; }
        internal static string Current { get; private set; } = NoStage; // the one that runs
        private const string NoStage = "no stage";
        private static long _stageSince;
        /// <summary>When the stage that runs began (Stopwatch), 0 = none runs. For StageWatch's thread.</summary>
        internal static long StageSince => System.Threading.Thread.VolatileRead(ref _stageSince);
        // The stage in which garbage was collected in that run, and how long it took. "": in none.
        internal static string CollectedIn { get; private set; } = "";
        internal static double CollectedMs { get; private set; }
        internal static Diagnostics.GarbageMeter? Garbage, Times; // while a recording runs
#endif

#if DEBUG
        /// <summary>For a look at the game without the mod: only these stages go on (AloneSheet.StagesOfAScript). A name that is no stage is an error.</summary>
        internal static void KeepOnly(params string[] names)
        {
            foreach (string name in names)
                if (!_stages.Exists(stage => stage.Name == name)) throw new ArgumentException("there is no stage " + name);
            foreach (var stage in _stages) if (Array.IndexOf(names, stage.Name) < 0) stage.Run = () => { };
        }
#endif

        /// <summary>The stages run now: after the game's scripts, and after its pictures were moved on.</summary>
        internal static bool Running { get; private set; }

        internal static void Run()
        {
            Running = true; // a stage that throws ends nothing (RunStage)
#if DEBUG
            long start = Stopwatch.GetTimestamp(), before = start, longest = 0;
            string slowest = "", collectedIn = "";
            double collectedMs = 0, cpu = CpuMs?.Invoke() ?? -1;
            int collections = GC.CollectionCount(0);
            Garbage?.Turn(GC.GetTotalMemory(false));
            Times?.Turn(start);
            for (int i = 0; i < _stages.Count; i++)
            {
                Current = _stages[i].Name;
                System.Threading.Thread.VolatileWrite(ref _stageSince, before);
                RunStage(_stages[i].Name, _stages[i].Run);
                long now = Stopwatch.GetTimestamp();
                Garbage?.Ran(_stages[i].Name, GC.GetTotalMemory(false));
                Times?.Ran(_stages[i].Name, now);
                if (GC.CollectionCount(0) != collections)
                {
                    collections = GC.CollectionCount(0);
                    collectedIn = _stages[i].Name;
                    collectedMs = (now - before) * 1000.0 / Stopwatch.Frequency;
                }
                if (now - before > longest)
                {
                    longest = now - before;
                    slowest = _stages[i].Name;
                }
                before = now;
            }
            System.Threading.Thread.VolatileWrite(ref _stageSince, 0L);
            Current = NoStage;
            LastRunMs = (before - start) * 1000.0 / Stopwatch.Frequency;
            LastRunCpuMs = cpu >= 0 && CpuMs != null ? CpuMs() - cpu : LastRunMs; // it began in this run: by the clock
            SlowestStage = slowest;
            CollectedIn = collectedIn;
            CollectedMs = collectedMs;
            SlowestStageMs = longest * 1000.0 / Stopwatch.Frequency;
#else
            for (int i = 0; i < _stages.Count; i++) RunStage(_stages[i].Name, _stages[i].Run);
#endif
            Running = false;
        }

        private static void RunStage(string name, Action run)
        {
            try { run(); }
            catch (Exception e) { Fault(name, e); }
        }

        internal static void Fault(string name, Exception e)
        {
#if DEBUG
            System.Threading.Interlocked.Increment(ref NetManager.HandlerFaults);
#endif
            float now = Time.unscaledTime;
            if (_faults.TryGetValue(name, out var log))
            {
                if (now - log.LastAt < FaultLogIntervalSec) { log.Suppressed++; return; }
            }
            else _faults[name] = log = new FaultLog();

            string more = log.Suppressed > 0 ? $" ({log.Suppressed} more since the last report)" : "";
            log.LastAt = now;
            log.Suppressed = 0;
            Plugin.Log.LogError($"[Pump] Stage '{name}' failed{more}: {e}");
        }

        // Applies every queued message; a bad one is dropped without losing the rest.
        internal static void Drain(string name, Func<byte[]?> next, Action<byte[]> apply)
        {
            byte[]? data;
            while ((data = next()) != null)
            {
                try { apply(data); }
                catch (Exception e) { Fault(name, e); }
            }
        }
    }
}

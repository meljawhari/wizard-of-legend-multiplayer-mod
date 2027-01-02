#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Things that must never happen, watched for the whole length of a fault or soak test. Every
    // breach is logged as "[Invariant] ...", written to the recording, and fails the test at its end.
    [ModFeature]
    internal static class Invariants
    {
        private const float LoadingLimitSec = 60f;
        private const float DifferenceLimitSec = 5f;    // this screen against the host's
        private const int ReliableLimit = 256;          // packets waiting for the worst peer
        private const int QueueLimit = 512;             // messages waiting for the main thread
        private const int EdgeLimit = 8;                // button presses waiting for one player: the queue's maximum
        private const float BacklogLimitSec = 5f;
        private const float WarmUpSec = 300f;
        private const float MemoryWindowSec = 600f;
        private const long MemoryLimitBytes = 40L << 20; // growth from one window to the next
        private const long MemoryTotalBytes = 80L << 20; // growth since the first window: a slow leak
        private const float RepeatSec = 60f;            // the same breach is reported once a minute

        internal static bool Watching { get; private set; }

        // While a network fault runs the screens may differ and queues may fill. The limits on
        // loading, errors and frame rate always hold.
        internal static bool Settled;

        internal static int Breaches { get; private set; }
        internal static int Looks { get; private set; } // a watch that never looked finds nothing either
        internal static string First { get; private set; } = "";

        private static readonly Dictionary<string, float> _reportedAt = new Dictionary<string, float>();
        private static readonly Dictionary<string, float> _since = new Dictionary<string, float>();
        private static readonly Dictionary<string, float> _announced = new Dictionary<string, float>();
        private static readonly DeadPlace[] _dead = Enumerable.Range(0, NetManager.MaxSlots).Select(_ => new DeadPlace()).ToArray();
        private static readonly List<KeyValuePair<string, ICollection>> _queues = new List<KeyValuePair<string, ICollection>>();
        private static int _faultsBefore;
        private static long _memoryFirst;
        private static float _startedAt, _memoryFrom, _nextMemory;
        private static FrameRateWindow _fps = new FrameRateWindow();
        private static float _frameAt;
        private static double _cpuAt;
        private static long _memoryLow, _memoryLowBefore;
        // Entries of one list that name the same destroyed things at both looks (LaterLook). In all logs kept on 30 Dec (28 looks) the most that a list without a sweep held at a single look
        // was 42 (SceneThings._things, which lets go at its next search); what is still there later can only be fewer.
        private const int KeptLimit = 50;
        // A wizard, an enemy or a helper is no shot: a helper has some 200 objects and 1.5 MB with it, a wizard 3 MB. 31 of them were named at the first look of soak-versus-4p 2026-12-30_15-26-47
        // and 51 at the second, 93 to 97 MB, and that was just under the limit above. What a list without a sweep names of them otherwise is one for each wizard.
        private const int KeptBodiesLimit = 10;
        private static LaterLook _later = new LaterLook();

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(998, "invariants", () => Tick());

        internal static void Start()
        {
            FindQueues();
            _faultsBefore = NetManager.HandlerFaults;
            _startedAt = Time.unscaledTime;
            _fps = new FrameRateWindow();
            _memoryFrom = _startedAt + WarmUpSec;
            _memoryLow = long.MaxValue;
            _later = new LaterLook();
            _memoryLowBefore = long.MaxValue;
            _memoryFirst = long.MaxValue;
            RestartFps();
            if (!Watching) Application.logMessageReceived += OnUnityLog;
            Watching = true;
        }

        internal static void Stop()
        {
            if (Watching) Application.logMessageReceived -= OnUnityLog;
            Watching = false;
        }

        // Exceptions that nobody caught, also in the game's own code: a wrong state made by the mod
        // often breaks there. They are not in LogOutput.log, so the breach has to name the place.
        private static void OnUnityLog(string text, string stack, LogType type)
        {
            if (type != LogType.Exception) return;
            string where = stack.Trim().Split('\n')[0];
            Breach($"exception {text} {where}", stack.Replace("\n", " / "));
        }

        // The queues are private to NetManager. If one cannot be found any more this throws, and
        // the test fails: a watch that sees nothing must not look healthy.
        private static void FindQueues()
        {
            _queues.Clear();
            const BindingFlags hidden = BindingFlags.Static | BindingFlags.NonPublic;
            foreach (var field in typeof(NetManager).GetFields(hidden))
            {
                if (!field.FieldType.IsGenericType || !field.FieldType.Name.StartsWith("BoundedQueue")) continue;
                object queue = field.GetValue(null);
                var items = (ICollection)AccessTools.Field(queue.GetType(), "_items").GetValue(queue);
                _queues.Add(new KeyValuePair<string, ICollection>(field.Name, items));
            }
            if (_queues.Count == 0) throw new InvalidOperationException("NetManager has no message queues any more");
        }

        private static void Tick()
        {
            if (!Watching) return;
            Looks++;
            CheckLoading();
            CheckErrors();
            CheckThrows();
            CheckPatches();
            CheckBoxes();
            CheckFrameRate();
            CheckMemory();
            CheckKept();
            if (!Settled)
            {
                foreach (var one in _dead) one.Forget();
                return;
            }
            CheckDead();
            CheckQueues();
            CheckAgainstHost();
        }

        private static void Breach(string name, string detail)
        {
            float now = Time.unscaledTime;
            if (_reportedAt.TryGetValue(name, out float last) && now - last < RepeatSec) return;
            _reportedAt[name] = now;
            Breaches++;
            if (First == "") First = $"{name}: {detail}";
            Plugin.Log.LogError($"[Invariant] {name}: {detail} (scene {SceneManager.GetActiveScene().name}, {now - _startedAt:F0} s into the test)");
            SyncRecorder.Invariant(name, detail);
        }

        // Seconds for which the condition has been true without a break.
        private static float Lasting(string name, bool condition)
        {
            if (!condition) { _since.Remove(name); return 0f; }
            if (!_since.TryGetValue(name, out float since)) _since[name] = since = Time.unscaledTime;
            return Time.unscaledTime - since;
        }

        internal static bool ScreenShown =>
            LoadingScreen.Instance != null && MenuDriver.Get<Canvas>(LoadingScreen.Instance, "canvas").enabled;

        private static void CheckLoading()
        {
            // One whose load went wrong is still seen after the game counts it as over.
            float sec = Lasting("loading", LoadingScreen.loading || ScreenShown);
            if (sec > LoadingLimitSec) Breach("loading", $"the loading screen has been up for {sec:F0} s");
        }

        private static float _nextBoxes;

        // One that is put away with its box on strikes for good from its next use on.
        private static void CheckBoxes()
        {
            if (Time.unscaledTime < _nextBoxes) return;
            _nextBoxes = Time.unscaledTime + 0.5f;
            string wrong = StoredBoxes.Wrong();
            if (wrong != "") Breach("box of the pool", wrong);
        }

        private static int _unnumberedBefore;

        // Each screen looks for itself what is in its way, and nobody tells the others where it came down (872 s of playthrough-loop 2026-12-29_21-47-35).
        private static void CheckThrows()
        {
            int kinds = ThrowLanding.Unnumbered.Count;
            if (kinds == _unnumberedBefore) return;
            _unnumberedBefore = kinds;
            Breach("throw without a number", string.Join(" ", System.Linq.Enumerable.ToArray(ThrowLanding.Unnumbered)) + " stops at what is in its way and needs a line in AttackDice for ThrowLanding");
        }

        private static void CheckErrors()
        {
            int faults = NetManager.HandlerFaults;
            if (faults == _faultsBefore) return;
            Breach("error", $"{faults - _faultsBefore} error(s) in the mod's own code, see the log above");
            _faultsBefore = faults;
        }

        private static void RestartFps()
        {
            _fps.Restart();
            _frameAt = Time.unscaledTime;
            _cpuAt = FrameCauses.ThreadCpuMs();
            _stagesMs = _longestMs = 0;
            _longestStage = "";
        }

        private static double _stagesMs, _longestMs; // of the mod and the test (Pump), in this window
        private static string _longestStage = "";
        private const string AutoTestStage = "autotest"; // Pump's name for the test itself

        // One frame of the patches at the title screen, however busy the computer. It holds for hosts and guests.
        // 396 runs until 2026-12-28 had 172 ms in the middle, 382 in nine of ten and 1245 at most, as one part of the work was up to 130 methods.
        // Now it is at most 20 (tools/PatchCheck), about 160 ms at the 8 ms a method of the slowest of those runs, and 60 ms before it.
        private static bool _patchesJudged;

        private static void CheckPatches()
        {
            if (_patchesJudged || Plugin.PatchesLeft != 0) return;
            _patchesJudged = true;
            if (Plugin.PatchedWhere != "behind the loading screen" && Plugin.LongestPatchWorkMs > PatchStopCheck.LimitMs)
                Breach("patches", $"one frame of them worked {Plugin.LongestPatchWorkMs:F0} ms, more than {PatchStopCheck.LimitMs:F0}");
            else if (Plugin.PatchedWhere != "behind the loading screen" && Plugin.LongestPatchFrameMs > PatchStopCheck.LimitMs)
                Plugin.Log.LogInfo($"[AUTOTEST] note patches: one frame of them took {Plugin.LongestPatchFrameMs:F0} ms by the clock, of which it worked {Plugin.LongestPatchWorkMs:F0}");
            // All together are more than 1200. A few can be the test's own, which come at any time.
            int kept = PatchMemory.Kept();
            Plugin.Log.LogInfo($"[AUTOTEST] note patches: {kept} still hold what they were made from, {GC.GetTotalMemory(false) >> 20} MB in use");
            if (kept < 0 || kept > 100) Breach("patch memory", $"{kept} patched methods still hold what they were made from");
        }

        private static void CheckFrameRate()
        {
            // A guest that waits to connect gives 60 ms of every frame to the patches, on purpose: it looks at a window in which nothing
            // moves, and is in the game sooner. That is some 12 frames a second (versus-match-air 2026-12-28_07-50-33). CheckPatches judges it.
            if (LoadingScreen.loading || Plugin.PatchesLeft > 0 && (NetManager.WaitsToDial || NetManager.IsConnected || StartTogether.HostHurries)) { RestartFps(); return; }
            _stagesMs += Pump.LastRunMs; // of the frame before
            if (Pump.SlowestStageMs > _longestMs) { _longestMs = Pump.SlowestStageMs; _longestStage = Pump.SlowestStage; }
            float now = Time.unscaledTime, sec = now - _frameAt;
            double cpu = FrameCauses.ThreadCpuMs(), ran = cpu - _cpuAt;
            _frameAt = now;
            _cpuAt = cpu;
            double byMod = Pump.SlowestStage == AutoTestStage ? 0 : Pump.SlowestStageMs;
            if (!_fps.Frame(sec, ran, byMod, out float perSec, out float still)) return;
            if (still > 0f) Plugin.Log.LogInfo($"[AUTOTEST] note standstill: {still:F1} s left out of the frame rate, the main thread only waited in them ({_fps.LeftOut:F1} s in this run)");
            float limit = FrameRateWindow.LimitFor(SaveSandbox.HeldFps);
            if (perSec < limit) Breach("frame rate", $"{perSec:F1} frames per second, fewer than {limit:F1}, over {FrameRateWindow.WindowSec:F0} s; the stages of the mod and the test took {_stagesMs / FrameRateWindow.WindowSec / 10:F0} % of it, the longest was {_longestStage} with {_longestMs:F0} ms");
            RestartFps();
        }

        // The lowest value of each window counts, so that garbage waiting to be collected does not.
        private static void CheckMemory()
        {
            float now = Time.unscaledTime;
            if (now < _memoryFrom || now < _nextMemory) return;
            _nextMemory = now + 1f;
            _memoryLow = Math.Min(_memoryLow, GC.GetTotalMemory(false));
            if (now - _memoryFrom < MemoryWindowSec) return;
            Plugin.Log.LogInfo($"[AUTOTEST] note memory {_memoryLow >> 20} MB at least in the last {MemoryWindowSec / 60f:F0} minutes");
            // Which list never lets go, by itself: twice somebody had to dig for it in the recordings (ISSUES O237, O386).
            var gone = HeldMemory.Gone();
            Plugin.Log.LogInfo("[AUTOTEST] note gone but named: " + string.Join(", ", gone.OrderByDescending(one => one.Value).Take(12).Select(one => $"{one.Key} {one.Value}").ToArray())
                + "; lists that hold more than at the first look: " + HeldMemory.Lists());
            _later.Want();
            if (_memoryLowBefore != long.MaxValue && _memoryLow - _memoryLowBefore > MemoryLimitBytes)
                Breach("memory", $"grew from {_memoryLowBefore >> 20} to {_memoryLow >> 20} MB in {MemoryWindowSec / 60f:F0} minutes");
            if (_memoryFirst == long.MaxValue) _memoryFirst = _memoryLow;
            else if (_memoryLow - _memoryFirst > MemoryTotalBytes)
                Breach("memory leak", $"grew from {_memoryFirst >> 20} to {_memoryLow >> 20} MB since the first window");
            _memoryLowBefore = _memoryLow;
            _memoryLow = long.MaxValue;
            _memoryFrom = now;
        }

        private static void CheckKept()
        {
            var due = _later.Frame(Time.unscaledDeltaTime, LoadingScreen.loading, Time.timeScale == 0f);
            if (due == LaterLook.Due.Nothing) return;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            if (due == LaterLook.Due.First)
            {
                HeldMemory.RememberGone();
                Plugin.Log.LogInfo($"[AUTOTEST] note gone and remembered, in {watch.ElapsedMilliseconds} ms");
                return;
            }
            var bodies = new Dictionary<string, int>();
            var kept = HeldMemory.Kept(bodies).OrderByDescending(one => one.Value.Key).ToList();
            Plugin.Log.LogInfo($"[AUTOTEST] note gone and kept for {LaterLook.AgainSec:F0} s: " + (kept.Count == 0 ? "nothing" : string.Join("; ", kept.Take(12).Select(one => $"{one.Key} {one.Value.Key} ({one.Value.Value})").ToArray())) + $", in {watch.ElapsedMilliseconds} ms");
            foreach (var one in kept.Where(one => one.Value.Key >= KeptLimit))
                Breach("list that keeps", $"{one.Key}: {one.Value.Key} entries still name what was destroyed more than {LaterLook.AgainSec:F0} s ago ({one.Value.Value})");
            foreach (var one in bodies.Where(one => one.Value >= KeptBodiesLimit && !kept.Exists(all => all.Key == one.Key && all.Value.Key >= KeptLimit)))
                Breach("list that keeps", $"{one.Key}: {one.Value} entries still name a wizard, an enemy or a helper that was destroyed more than {LaterLook.AgainSec:F0} s ago");
        }

        private static void CheckDead()
        {
            var players = GameController.playerScripts;
            for (int slot = 0; slot < _dead.Length; slot++)
            {
                var p = players != null && slot < players.Length ? players[slot] : null;
                bool dead = p != null && p.IsDead && !LoadingScreen.loading && GameController.queuedLevelName == string.Empty;
                Vector2 at = dead ? (Vector2)p!.transform.position : Vector2.zero;
                float moved = _dead[slot].Look(dead, at.x, at.y, WizardMoves.PutsOf(slot), Time.unscaledTime);
                if (moved > 0f) Breach("dead wizard moves", $"slot {slot} is dead and moved {moved:F1} units");
            }
        }

        private static void CheckQueues()
        {
            Backlog("reliable send queue", NetManager.ReliableQueueDepth, ReliableLimit);
            foreach (var queue in _queues) Backlog(queue.Key, queue.Value.Count, QueueLimit);
            for (int slot = 0; slot < NetManager.MaxSlots; slot++) Backlog("button queue of slot " + slot, NetManager.WaitingPresses(slot), EdgeLimit);
        }

        private static void Backlog(string name, int depth, int limit)
        {
            float sec = Lasting(name, depth >= limit);
            if (sec > BacklogLimitSec) Breach(name, $"{depth} waiting, at least {limit} for {sec:F0} s");
        }

        /// <summary>A test makes this one difference on purpose (a key of SyncWatch). It may last so long and no longer.</summary>
        internal static void Announce(string difference, float limitSec) => _announced[difference] = limitSec;

        // Only a guest that takes part in a fault or soak test has differences here.
        private static void CheckAgainstHost()
        {
            var lasting = SyncWatch.Lasting(key => key == SyncWatch.SceneKey ? LoadingLimitSec
                : _announced.TryGetValue(key, out float announced) ? announced : DifferenceLimitSec);
            if (lasting != null) Breach("differs from host", lasting.Value.Value.Text);
        }
    }
}
#endif

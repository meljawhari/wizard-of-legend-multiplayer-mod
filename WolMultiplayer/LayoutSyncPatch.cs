using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // ── PlaceTileGrid: record on host, override roomConnOffset on client ──────

    [HarmonyPatch(typeof(LayoutGenerator), "PlaceTileGrid")]
    internal static class PlaceTileGridSyncPatch
    {
        // Host: record the final placement after PlaceTileGrid succeeds.
        [HarmonyPostfix]
        static void Postfix(bool __result, MapDirections givenDirection, RoomStub givenStub, bool isRoom)
        {
            if (!__result) return;
            if (!NetManager.IsHost) return;

            var offset = (IntVec2)AccessTools.Field(typeof(LayoutGenerator), "roomConnOffset").GetValue(null);
            LayoutReplay.RecordPlacement(givenStub.name, offset.x, offset.y, (int)givenDirection, isRoom);
        }

        // Both host and client: after PlaceTileGrid assigns roomConnOffset, call OverrideConnOffset.
        // On the host the method is a no-op (HasPendingOffset is false).
        // On the client it replaces the random value with the host's authoritative position.
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var overrideMethod = AccessTools.Method(typeof(LayoutReplay), "OverrideConnOffset");
            bool patched = false;

            foreach (var inst in instructions)
            {
                yield return inst;
                if (!patched && inst.opcode == OpCodes.Stsfld)
                {
                    var fi = inst.operand as FieldInfo;
                    if (fi != null && fi.Name == "roomConnOffset" && fi.DeclaringType == typeof(LayoutGenerator))
                    {
                        yield return new CodeInstruction(OpCodes.Call, overrideMethod);
                        patched = true;
                    }
                }
            }

            if (!patched)
                Plugin.Log.LogWarning("[LayoutSync] Transpiler: roomConnOffset stsfld not found — layout replay will not work");
        }
    }

    // ── StartGenerator: begin recording on host, replace with replay on client ─

    [HarmonyPatch(typeof(LayoutGenerator), "StartGenerator")]
    internal static class StartGeneratorSyncPatch
    {
        private static int _attempts; // host: at the floor that is being built
        private static float _began;

        // The game gives a layout up that takes too long or runs out of doors, and begins again: a longer loading screen.
        private static void HostBegins()
        {
            float now = Time.unscaledTime;
            if (_attempts++ > 0)
            {
                Plugin.Log.LogInfo($"[LayoutSync] The game begins this floor again (attempt {_attempts}, {now - _began:F1} s after the last).");
                ModFeatures.RaiseLayoutAgain();
            }
            _began = now;
        }

        internal static void NewScene() => _attempts = 0; // only another floor loads one

        [HarmonyPrefix]
        static bool Prefix(MonoBehaviour givenMono, TileGrid tileGrid)
        {
            // Also before anyone joined: a later joiner is served this floor.
            if (NetManager.IsHost)
            {
                HostBegins();
                // Clear host recordings at the start of each new generation.
                LayoutReplay.BeginRecording();
                SpawnSync.BeginRecording();
                SpawnSync.HostGenActive = true;
                SurvivalRoomRecordPatch.ResetSeen();
                SceneEnemySync.HostGenerationStarts();
                return true; // let original run
            }
            if (!NetManager.IsConnected) return true;

            // ── Client: suppress original and run replay ──────────────────────
            SpawnSync.ClientGenActive = true;
            SpawnSync.ClientLevelReady = false;
            Func<bool> current = GuestFloor.StartGenerating();
            AccessTools.Field(typeof(LayoutGenerator), "currentMonobehaviour").SetValue(null, givenMono);
            AccessTools.Field(typeof(LayoutGenerator), "currentTileGrid").SetValue(null, tileGrid);
            LayoutGenerator.isGenerating = true;

            // SetGenerationVars sets up roomContainer/hallContainer and clears lists.
            AccessTools.Method(typeof(LayoutGenerator), "SetGenerationVars").Invoke(null, null);

            // LoadRoomData is idempotent; start it so stubs are available.
            givenMono.StartCoroutine(LayoutGenerator.LoadRoomData(givenMono));
            givenMono.StartCoroutine(GuestFloor.Guard(ReplayCoroutine(), current));

            return false; // suppress original StartGenerator
        }

        // Placing work per frame. The host is decorating already, so every frame here makes the guest later.
        private const float ReplayFrameSec = 0.01f;

        static IEnumerator ReplayCoroutine()
        {
            var roomDataLoadedField = AccessTools.Field(typeof(LayoutGenerator), "roomDataLoaded");

            // Wait for room stub data and layout message from host.
            while (!(bool)roomDataLoadedField.GetValue(null) || !GuestFloor.HasLayout)
                yield return null;

            var records    = LayoutSerializer.Deserialize(GuestFloor.Layout);
            Plugin.Log.LogInfo($"[LayoutSync] Replaying {records.Count} placements from host");

            // Replicate GenerateLayout's setup that the suppressed original would do.
            if (Level.resetUsedRooms)
            {
                Level.resetUsedRooms = false;
                LayoutGenerator.ClearLists();
                var createdList = (List<RoomStub>)AccessTools.Field(typeof(LayoutGenerator), "createdRoomsList").GetValue(null);
                createdList.Clear();
                var mainMisc = (List<RoomStub>)AccessTools.Field(typeof(LayoutGenerator), "mainMiscList").GetValue(null);
                AccessTools.Field(typeof(LayoutGenerator), "availableMiscList").SetValue(null, new List<RoomStub>(mainMisc));
            }
            var mapStart = LayoutGenerator.mapStart;
            Level.startPosition = new Vector2(mapStart.y, -mapStart.x) + new Vector2(12f, -14f);

            // Cache reflected methods used in the loop.
            var placeRoomMethod = AccessTools.Method(typeof(LayoutGenerator), "PlaceRoom",
                new[] { typeof(IntVec2), typeof(MapDirections), typeof(RoomStub), typeof(bool) });
            var placeHallMethod = AccessTools.Method(typeof(LayoutGenerator), "PlaceHallway",
                new[] { typeof(IntVec2), typeof(MapDirections), typeof(RoomStub) });
            var getOppMethod    = AccessTools.Method(typeof(LayoutGenerator), "GetOppositeDirection");
            var fillMethod      = AccessTools.Method(typeof(LayoutGenerator), "FillMissedConnections");
            var removeMethod    = AccessTools.Method(typeof(LayoutGenerator), "RemoveExtraConnectionsFromSectionList");

            // A dummy startPosition — roomConnOffset is always overridden by our transpiler
            // so the value passed as startPosition does not affect tile placement.
            var fakeStart = new IntVec2(0, 0);

            int failCount = 0;
            float frameStart = Time.realtimeSinceStartup;
            foreach (var rec in records)
            {
                var stub = FindStub(rec.Name);
                if (stub == null)
                {
                    Plugin.Log.LogWarning($"[LayoutSync] Stub '{rec.Name}' not found — skipping");
                    failCount++;
                    continue;
                }

                // The recorded direction is what PlaceTileGrid received (incomingPlaceRoomDir).
                // PlaceRoom computes: incomingPlaceRoomDir = GetOppositeDirection(givenDirection).
                // So to reproduce the same incomingPlaceRoomDir we must pass its opposite back.
                var recordedDir = (MapDirections)rec.Direction;
                var callDir     = (MapDirections)getOppMethod.Invoke(null, new object[] { recordedDir });

                LayoutReplay.SetPendingOffset(new IntVec2(rec.RowOffset, rec.ColOffset));

                bool ok;
                if (rec.IsRoom)
                    ok = (bool)placeRoomMethod.Invoke(null, new object[] { fakeStart, callDir, stub, false });
                else
                    ok = (bool)placeHallMethod.Invoke(null, new object[] { fakeStart, callDir, stub });

                if (!ok)
                {
                    failCount++;
                    Plugin.Log.LogWarning($"[LayoutSync] Placement FAILED: {rec.Name} isRoom={rec.IsRoom} " +
                        $"offset=({rec.RowOffset},{rec.ColOffset}) dir={recordedDir}");
                }

                if (Time.realtimeSinceStartup - frameStart < ReplayFrameSec) continue;
                yield return null;
                frameStart = Time.realtimeSinceStartup;
            }

            // Deterministic post-processing (same as end of GenerateLayout).
            fillMethod.Invoke(null, null);
            removeMethod.Invoke(null, new object[] { Level.GridRoomTupleList, new IntVec2(4, 2) });

            Level.tileGrid                = (TileGrid)AccessTools.Field(typeof(LayoutGenerator), "currentTileGrid").GetValue(null);
            LayoutGenerator.isGenerating  = false;
            Plugin.Log.LogInfo($"[LayoutSync] Layout replay complete. failed={failCount}/{records.Count} " +
                $"rooms={Level.GridRoomTupleList.Count} halls={Level.GridHallTupleList.Count}");
        }

        // Search all LayoutGenerator collections for a stub by name.
        static RoomStub? FindStub(string name)
        {
            foreach (string fn in _singletonFields)
            {
                var s = AccessTools.Field(typeof(LayoutGenerator), fn).GetValue(null) as RoomStub;
                if (s != null && s.name == name) return s;
            }
            foreach (string fn in _dictFields)
            {
                var dict = AccessTools.Field(typeof(LayoutGenerator), fn).GetValue(null)
                    as Dictionary<MapDirections, List<RoomStub>>;
                if (dict == null) continue;
                foreach (var list in dict.Values)
                    foreach (var s in list)
                        if (s != null && s.name == name) return s;
            }
            var misc = AccessTools.Field(typeof(LayoutGenerator), "mainMiscList").GetValue(null)
                as List<RoomStub>;
            if (misc != null)
                foreach (var s in misc)
                    if (s != null && s.name == name) return s;
            return null;
        }

        static readonly string[] _singletonFields =
        {
            "startRoom", "exitRoom", "itemStoreRoom", "skillStoreRoom",
            "cursedStoreRoom", "shufflerRoom", "doctorRoom", "collectorRoom",
            "tailorRoom", "bankerRoom", "pinataRoom", "partyRoom",
            "nsHallway", "ewHallway"
        };

        static readonly string[] _dictFields =
        {
            "mainRoomDict", "mainHallwayDict", "mainFloorPlanDict", "mainEndRoomDict"
        };
    }

    // Host: the layout is final here, and the slow part of the generation is still to come. The
    // guests get it now and decorate at the same time. An attempt that the game gives up never gets here.
    [HarmonyPatch(typeof(TileGrid), "FinalizeTerrain")]
    internal static class LayoutSendPatch
    {
        [HarmonyPrefix]
        static void Prefix(TileGrid __instance)
        {
            // Single rooms finalize their own small grids.
            if (!NetManager.IsHost || !SpawnSync.HostGenActive || !ReferenceEquals(__instance, Level.tileGrid)) return;
            var recordings = LayoutReplay.GetRecordings();
            if (recordings.Count == 0) return;
            byte[] data = LayoutSerializer.Serialize(recordings);
            WorldReplay.RetainLayout(data); // the same bytes for a later joiner
            NetManager.SendMsg(MsgType.LayoutData, data);
            Plugin.Log.LogInfo($"[LayoutSync] LayoutData sent: {recordings.Count} records, {data.Length} bytes");
            LayoutReplay.ClearRecordings();
        }
    }

    // Guest: ends the generation of a floor the guest has already left. Both stages of a tier
    // share a scene name, so the game's own check for that does not notice.
    // It also waits for the host's final terrain, which the host has only after its decorations:
    // right before InitLayerVertices, where TerrainSyncPatch applies it.
    [HarmonyPatch(typeof(LevelGenerator), "Generate")]
    internal static class GuestGeneratePatch
    {
        // The coroutine's own counter: which part of LevelGenerator.Generate runs next.
        private const int InitLayerVerticesNext = 19;

        [HarmonyPostfix]
        static void Postfix(ref IEnumerator __result)
        {
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            IEnumerator game = __result;
            FieldInfo next = AccessTools.Field(game.GetType(), "$PC");
            __result = GuestFloor.Guard(game, GuestFloor.CurrentFloor(), () =>
                NetManager.PendingTerrainData == null && (int)next.GetValue(game) == InitLayerVerticesNext);
        }
    }

    // Guest: one generated floor, from the relayed scene load until its enemies are placed.
    //
    // The floor's data can arrive before the guest starts generating: a join always sends it
    // ahead of the scene, and a slow guest is overtaken by the host. So it is kept, and dropped
    // only when the guest leaves a floor it never finished.
    [ModFeature]
    internal static class GuestFloor
    {
        // Covers the host's own retries (the game allows about 17 s each) on a slow machine.
        internal const float TimeLimit = 90f;

        private static int _floor;          // bumped when a floor is left
        private static int _run;            // bumped by every generation attempt
        private static bool _unfinished;    // generation started, enemies not placed yet
        private static float _startedAt;
        private static byte[]? _layout;     // kept: the game restarts an attempt that took too long

        private static void Init(BepInEx.Configuration.ConfigFile cfg) =>
            Pump.Add(960, "guest floor", () => CheckTimeLimit());

        internal static bool Unfinished => _unfinished;
        internal static bool HasLayout => _layout != null || NetManager.PendingLayoutData != null;
        internal static byte[] Layout => _layout ??= NetManager.ConsumePendingLayoutData();

        // A scene relayed by the host starts loading.
        internal static void Begin()
        {
            if (_unfinished)
            {
                Plugin.Log.LogWarning("[LayoutSync] The host moved on before this floor was finished; dropping it.");
                NetManager.ClearPendingWorldData();
                EnemyStateSync.HoldUntilLevelReady(false);
                EnemyStateSync.ResetLevel();
            }
            Leave();
            EnemyStateSync.HoldUntilLevelReady(true);
        }

        // Returns whether that attempt is still the current one.
        internal static Func<bool> StartGenerating()
        {
            if (!_unfinished) _startedAt = Time.unscaledTime;
            _unfinished = true;
            LayoutReplay.HasPendingOffset = false;
            int run = ++_run;
            return () => run == _run;
        }

        internal static Func<bool> CurrentFloor()
        {
            int floor = _floor;
            return () => floor == _floor;
        }

        // The enemies are placed: what happened to them since can be applied.
        internal static void Finish()
        {
            _unfinished = false;
            _layout = null;
            EnemyStateSync.HoldUntilLevelReady(false);
        }

        // Runs a generation coroutine until it is out of date. An exception in it would otherwise
        // leave the guest on the loading screen for good.
        internal static IEnumerator Guard(IEnumerator inner, Func<bool> current, Func<bool>? hold = null)
        {
            while (current())
            {
                bool more;
                object? step = null;
                try
                {
                    bool held = hold != null && hold();
                    more = held || inner.MoveNext();
                    if (!held) step = inner.Current;
                }
                catch (Exception e)
                {
                    Fail(e.ToString());
                    yield break;
                }
                if (!more) yield break;
                yield return step;
            }
        }

        internal static void Fail(string reason)
        {
            Plugin.Log.LogError($"[LayoutSync] Could not build the host's floor: {reason}");
            PumpStages.EndSessionToTitle("Could not load this level. Please join again.");
        }

        private static void CheckTimeLimit()
        {
            if (_unfinished && Time.unscaledTime - _startedAt > TimeLimit)
                Fail($"not finished after {TimeLimit:F0} s (layout={HasLayout}, " +
                     $"terrain={NetManager.PendingTerrainData != null}, spawns={NetManager.PendingSpawnData != null})");
        }

        private static void Leave()
        {
            _floor++;
            _run++;
            _layout = null;
            if (!_unfinished) return;
            _unfinished = false;
            LayoutReplay.HasPendingOffset = false;
            SpawnSync.ClientGenActive = false;
            LayoutGenerator.isGenerating = false;
        }

        private static void OnSessionEnd()
        {
            Leave();
            ResetWorld();
        }

        private static void OnSceneLoaded(string scene)
        {
            StartGeneratorSyncPatch.NewScene();
            ResetWorld();
        }

        private static void ResetWorld()
        {
            EnemyStateSync.ResetLevel();
            SurvivalRoomSync.Reset();
            if (NetManager.IsConnected) return;
            // The next session starts held: a join sends the floor's events with the floor.
            SurvivalRoomSync.GuestLeaveFloor();
            EnemyStateSync.HoldUntilLevelReady(true);
        }
    }
}

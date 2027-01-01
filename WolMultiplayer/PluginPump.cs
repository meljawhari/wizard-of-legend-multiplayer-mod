using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The mod's own stages. Features add theirs with Pump.Add from Init.
    internal static class PumpStages
    {
        private static float _lastPingTime;

        internal static void Register(Action ensureDeferredPatches)
        {
            // Lambdas on purpose: the bodies are compiled on the first LateUpdate, not during
            // Awake, when static initializers of gameplay types would still fail.
            Pump.Add(100, "input capture", () => InputCapture.FlushAndSend());
            Pump.Add(110, "remote input", () => NetManager.FlushRemoteInput());
            Pump.Add(120, "input stats", () => InputRelayStats.Tick());
            Pump.Add(130, "coop flag", () => PvpModePatch.ClientHoldCoopFlag());
            Pump.Add(140, "mode log", () => PvpModePatch.LogChanges());
            // Host: retry direct spawns for connected slots >= 2. Lives on
            // this pump - the panel-Update hook dies once slot 1's panel
            // deactivates itself (P2JoinPatch.TickDirectSpawns doc).
            Pump.Add(150, "direct spawns", () => P2JoinPatch.TickDirectSpawns());
            Pump.Add(160, "deferred patches", ensureDeferredPatches);

            // Liveness: total inbound silence = dead link (TCP can't detect
            // cable-pull/power-loss on its own). Runs before the ping so a dead
            // session tears down instead of probing it further.
            Pump.Add(200, "liveness", () => NetManager.CheckLiveness());
            Pump.Add(210, "ping", () => Ping());

            Pump.Add(300, "player stream", () => PlayerStateSync.HostSend());
            Pump.Add(310, "enemy stream", () => EnemyStateSync.HostTick());

            // Both sides: loadout ownership sync (send own, reconcile remote).
            Pump.Add(400, "player config", () => PlayerConfigSync.Update());

            Pump.Add(500, "loot retries", () => LootRetries());
            Pump.Add(510, "loot events", () => LootEvents());

            Pump.Add(600, "pvp mode", () => ApplyPvpMode());
            Pump.Add(605, "player state", () => ApplyPlayerState());
            Pump.Add(610, "pvp skill drops", () => ApplyPvpSkillDrops());
            Pump.Add(615, "skill pickups", () => ApplySkillPickups());
            Pump.Add(620, "enemy sync", () => EnemyStateSync.ClientTick());

            Pump.Add(650, "message handlers", () => NetManager.DeliverRegistered());
            Pump.Add(660, "pvp prompt guard", () => PvpPromptGuard());
            Pump.Add(700, "drops and notices", () => DropsAndNotices());
            Pump.Add(710, "return to title", () => ReturnToTitle());
            Pump.Add(720, "peer events", () => NetManager.RaisePeerEvents());
            Pump.Add(730, "session state", () => TrackSession());

            // Host: serve join-time world replay to newly-slotted peers
            // (WorldReplay): every granted slot gets its biome order
            // immediately; peers who missed the current floor's generation
            // broadcasts (mid-level joins + reconnects) additionally get the
            // retained layout/spawn/terrain snapshots and the scene relay so they
            // land as full participants.
            Pump.Add(800, "join replay", () => WorldReplay.HostPump()); // no-op on a guest
            Pump.Add(850, "biome order", () => ApplyBiomeOrder());
            Pump.Add(950, "spawn data", () => ApplySpawnData());
            Pump.Add(990, "scene relay", () => SceneRelay());
            Pump.Add(994, "send frame", () => UdpTransport.SendFrame());
#if DEBUG
            Pump.Add(999, "scripted input", () => InputCapture.PollScriptedProvider()); // for the next frame
#endif
        }

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        // Latency probe: ping the peer twice a second (RTT shown in the HUD).
        private static void Ping()
        {
            if (!NetManager.IsConnected || Time.unscaledTime - _lastPingTime < 0.5f) return;
            _lastPingTime = Time.unscaledTime;
            NetManager.SendPing();
        }

        // Both roles: loot/economy RESULT events. World pickups and gold purchases are
        // relayed h->c, NPC flows c->h (and by the host to the other guests). Held events first:
        // they are older.
        private static void LootRetries()
        {
            if (NetManager.IsConnected) PickupSyncPatch.PumpRetries();
        }

        private static void LootEvents()
        {
            if (!NetManager.IsConnected) return;
            byte[]? data;
            while ((data = NetManager.DequeueLootEvent(out int sender)) != null) PickupSyncPatch.Receive(sender, data);
        }

        private static void ApplyPvpMode()
        {
            if (!IsGuest || NetManager.PendingPvpMode == null) return;
            byte[]? data = NetManager.ConsumePendingPvpMode();
            if (data != null) PvpModePatch.ClientApply(data);
        }

        private static void ApplyPlayerState()
        {
            if (!IsGuest || NetManager.PendingPlayerState == null) return;
            var passed = new System.Collections.Generic.List<byte[]>();
            byte[]? data = NetManager.ConsumePendingPlayerState(passed);
            if (data != null) PlayerStateSync.ClientApply(data, passed);
        }

        private static void ApplyPvpSkillDrops()
        {
            if (IsGuest) Pump.Drain("pvp skill drops", () => NetManager.DequeuePvpSkillDrop(), d => PvpSkillDropRelayPatch.ClientApply(d));
        }

        private static void ApplySkillPickups()
        {
            if (IsGuest) Pump.Drain("skill pickups", () => NetManager.DequeueSkillPickup(), d => PickupSyncPatch.ApplySkillPickup(d));
        }

        // Clear the once-per-prompt relay guard when no prompt is showing
        // (either instance can be the decider).
        private static void PvpPromptGuard()
        {
            if (NetManager.IsConnected && !PvpMatchEnd.PromptActive())
                PvpMatchEnd.ResetPromptGuards();
        }

        // The net thread only sets flags; ending the session and telling the player happen here.
        private static void DropsAndNotices()
        {
            // The request first: whoever ends a session leaves the notice before the request, so what is seen to end has its reason.
            bool end = NetManager.ConsumeDisconnectRequest();
            string? notice = NetManager.ConsumePendingNotice();
            if (notice != null && !ReconnectFlow.AttemptFailed(notice)) TellAtTitle(notice);

            if (end)
            {
                bool guest = !NetManager.IsHost;
                NetManager.DeliverRegistered(); // the host's goodbye arrives together with the end of the connection
                NetManager.Disconnect();
                // A guest has no game of its own to go on with.
                string scene = SceneManager.GetActiveScene().name;
                if (guest && scene != "TitleScreen" && scene != "InitialLoad") ToTitle();
            }

            if (!NetManager.DroppedUnexpectedly) return;
            NetManager.ClearDropFlag();
            ToTitle();
            Plugin.Log.LogWarning("[Net] Connection dropped - returning to title screen.");
            if (ReconnectFlow.Begin()) Notice("Connection lost. Reconnecting...");
            else TellAtTitle("Connection lost. You can join again under Online Multiplayer.");
        }

        // The title screen wipes notices as it starts, so its window repeats this one until it is read.
        internal static void TellAtTitle(string text)
        {
            Notice(text);
            LobbyScreen.ShowMessage(text);
        }

        internal static bool GoingToTitle => _titleLoadPending;

        private static void ToTitle()
        {
            _titleLoadPending = true;
            _titleAttempts = 0;
        }

        private static bool _titleLoadPending;
        private static int _titleAttempts;

        // A return to the title that is still waiting belongs to the previous session.
        internal static void OnSessionStarting()
        {
            _titleLoadPending = false;
            ReconnectFlow.OnSessionStarting();
            LobbyScreen.ClearMessage();
        }

        internal static void EndSessionToTitle(string notice)
        {
            TellAtTitle(notice);
            NetManager.Disconnect();
            NetManager.ClearDropFlag(); // this end is not a surprise, even if the line broke meanwhile
            ToTitle();
        }

        private static void ReturnToTitle()
        {
            if (_titleLoadPending && CanLoadLevel() && LoadLevel("TitleScreen", ref _titleAttempts))
                _titleLoadPending = false;
        }

        private static void TrackSession()
        {
            string scene = ActiveScene.Name;
            // The first title screen after a start still reports "InitialLoad".
            NetManager.TrackSessionActive(scene == "TitleScreen" || scene == "InitialLoad");
        }

        // The notice UI initializes late in the game's boot; a notice must never break its caller.
        private static void Notice(string text)
        {
            try { GameUI.BroadcastNoticeMessage(text); }
            catch (Exception e) { Plugin.Log.LogWarning($"[Net] Could not show the notice \"{text}\": {e.Message}"); }
        }

        private static void ApplyBiomeOrder()
        {
            if (NetManager.IsHost || NetManager.PendingBiomeOrder == null) return;
            string? order = NetManager.ConsumePendingBiomeOrder();
            if (order == null) return;
            string[] biomes = order.Split(',');
            GameController.levelNameList.Clear();
            foreach (string b in biomes) GameController.levelNameList.Add(b);
            Plugin.Log.LogInfo($"[Sync] BiomeOrder applied: {order}");
            // The suppressed NextLevelName setter would normally refresh the
            // loading-screen progress board - do it here instead.
            try
            {
                var ls = GameController.loadingScreen;
                var board = ls != null
                    ? Traverse.Create(ls).Field("gameProgressBoard").GetValue()
                    : null;
                if (board != null)
                    Traverse.Create(board).Method("InitializeTierOrders").GetValue();
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Sync] Progress board refresh failed: {e.Message}");
            }
        }

        // Client: apply enemy/prop spawn data once the level is ready.
        private static void ApplySpawnData()
        {
            if (NetManager.IsHost || NetManager.PendingSpawnData == null || !SpawnSync.ClientLevelReady) return;
            SpawnSync.ClientLevelReady = false;
            byte[]? raw = NetManager.ConsumePendingSpawnData();
            if (raw == null) return;
            try { SpawnApplier.Apply(SpawnData.Deserialize(raw)); }
            catch (Exception e)
            {
                GuestFloor.Fail(e.ToString());
                return;
            }
            GuestFloor.Finish();
        }

        private static string? _relayScene; // the relay being worked on (same string instance)
        private static int _relayAttempts;
        private const float RelayHoldLimit = 30f;
        private static float _relayHeldSince; // unscaled time, negative = not held
        private static bool _overTitle;       // on the way to that scene over the title screen

        // Client: load the scene relayed from the host. The relay stays pending until the game
        // can take it: during boot, or while another load is queued, LoadLevel would run its
        // second phase at once on half-initialized state and the relay would be lost.
        private static void SceneRelay()
        {
            if (NetManager.IsHost) return;
            string? scene = NetManager.PendingSceneName;
            if (scene == null)
            {
                _overTitle = false;
                return;
            }
            // What the host said before the scene can have come in with it, after the stages for it ran in this frame. The
            // map of the loading screen has no place for the old floor's number in the new order of the floors.
            NetManager.DeliverRegistered();
            ApplyPvpMode();
            ApplyBiomeOrder();
            if (NetManager.State == ConnectionState.Idle)
            {
                NetManager.CompletePendingScene(scene); // left over from a session that has ended
                return;
            }
            if (!ReferenceEquals(scene, _relayScene))
            {
                _relayScene = scene;
                _relayAttempts = 0;
                _relayHeldSince = -1f;
            }

            if (!CanLoadLevel() || (_overTitle && ActiveScene.Name != "TitleScreen"))
            {
                if (_relayHeldSince < 0f)
                {
                    _relayHeldSince = Time.unscaledTime;
                    Plugin.Log.LogInfo($"[Sync] Holding scene from host until the game can load: {scene} ({LoadBlockers()})");
                }
                else if (Time.unscaledTime - _relayHeldSince > RelayHoldLimit)
                {
                    Plugin.Log.LogError($"[Sync] The game never became ready to load {scene} ({LoadBlockers()}).");
                    NetManager.CompletePendingScene(scene);
                    EndSessionToTitle("Could not load the next level. Please join again.");
                }
                return;
            }
            _relayHeldSince = -1f;

            // The title screen and not the scene that was missed: it removes the old wizards and the old run as every new start does,
            // is loaded fast, and no wizard is made there.
            if (!_overTitle && NetManager.PendingNewStart && RunChoices.OverTitle(scene, ActiveScene.Name))
            {
                Plugin.Log.LogInfo($"[Sync] The host has begun anew and is in {scene} already: going there over the title screen.");
                _overTitle = LoadLevel("TitleScreen", ref _relayAttempts);
                return;
            }
            if (_overTitle)
            {
                _overTitle = false;
                PvpModePatch.ClientApplyAgain(); // the title screen has reset it
            }

            Plugin.Log.LogInfo($"[Sync] Loading scene from host: {scene}");
            if (LoadLevel(scene, ref _relayAttempts)) NetManager.CompletePendingScene(scene);
        }

        // True when GameController.LoadLevel would start a fresh load. queuedLevelName is null
        // until GameController.Start has run, and null is not "" either. Do not test the scene
        // name: the first title screen after a start still reports "InitialLoad", so a guest
        // waiting there would never get its level.
        internal static bool CanLoadLevel() =>
            GameController.Instance != null
            && GameController.queuedLevelName == string.Empty
            && GameUI.dialogManager != null
            && GameController.loadingScreen != null
            && GameController.cameraController != null;

        private static string LoadBlockers() =>
            $"scene={SceneManager.GetActiveScene().name} controller={GameController.Instance != null} " +
            $"queued='{GameController.queuedLevelName}' dialogs={GameUI.dialogManager != null} " +
            $"loadingScreen={GameController.loadingScreen != null} camera={GameController.cameraController != null}";

        private const int MaxLoadAttempts = 5;

        // Returns true when this load needs no further attempt (started, or given up).
        // ClientRelayLoad lets this (and only this) guest scene load through ClientLoadGatePatch;
        // client-initiated loads stay suppressed.
        private static bool LoadLevel(string scene, ref int attempts)
        {
            PvpMatchEnd.ClientRelayLoad = true;
            try
            {
                GameController.LoadLevel(scene);
                return true;
            }
            catch (Exception e)
            {
                Pump.Fault("load level", e);
                // Queued before the throw: GameController.Update finishes it, a retry would load twice.
                if (GameController.queuedLevelName == scene) return true;
                if (++attempts < MaxLoadAttempts) return false;
                Plugin.Log.LogError($"[Sync] Gave up loading {scene} after {attempts} attempts.");
                // Staying behind on the old floor would show the new one's enemies there.
                if (NetManager.State != ConnectionState.Idle)
                    EndSessionToTitle("Could not load the next level. Please join again.");
                else Notice("Could not return to the title screen. Please restart the game.");
                return true;
            }
            finally { PvpMatchEnd.ClientRelayLoad = false; }
        }
    }

    // Host relayed its authoritative match-end ResetStage(full) - run it on the client
    // (relay-driven, so PvpResetPatch lets it through). The client's OWN MatchOver
    // ResetStage/LoadLevel were suppressed; this + the RoomTransition relay (for exit) are how
    // the client mirrors. The guest's MatchOver may still wait for the answer at that moment, so it
    // is ended here with what the game does after an answer. Left alone it would go on asking
    // unseen, and the guest would begin the next match before the host does.
    [ModFeature]
    internal static class PvpResetRelay
    {
        private static readonly AccessTools.FieldRef<PvpController, bool> MatchInProgress =
            AccessTools.FieldRefAccess<PvpController, bool>("matchInProgress");

        private static void Init(BepInEx.Configuration.ConfigFile cfg) =>
            NetManager.Handle(MsgType.PvpReset, OnReset);

        private static void OnSessionEnd() => PvpModePatch.ForgetApplied();

        private static void OnReset(int senderSlot, byte[] data)
        {
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            var news = VersusNews.Read(data);
            VersusRound.GuestReceive(news);
            if (news.Kind != VersusNewsKind.Rematch) return;
            var ctrl = UnityEngine.Object.FindObjectOfType<PvpController>();
            if (ctrl == null) return;
            if (MatchInProgress(ctrl))
            {
                Plugin.Log.LogInfo("[Pvp] own rematch question ended by the host's reset");
                ctrl.StopAllCoroutines();
                SoundManager.PlayBGM(string.Empty);
                MatchInProgress(ctrl) = false;
            }
            PvpMatchEnd.RelayDrivenReset = true;
            try { AccessTools.Method(typeof(PvpController), "ResetStage").Invoke(ctrl, new object[] { true }); }
            catch (Exception e) { Plugin.Log.LogError($"[Pvp] client ResetStage failed: {e.Message}"); }
            finally { PvpMatchEnd.RelayDrivenReset = false; }
            Plugin.Log.LogInfo("[Pvp] client ResetStage(full) applied from relay");
        }
    }
}

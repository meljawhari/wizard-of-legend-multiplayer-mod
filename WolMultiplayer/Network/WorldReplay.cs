using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using HarmonyLib;
using UnityEngine.SceneManagement;

namespace WolMultiplayer.Network
{
    // ── bounded world replay for mid-level joins/rejoins ───────
    //
    // Host-authoritative record-and-replay stays the mechanism: the host never
    // shares a seed and never assumes determinism — it hands a joining peer
    // byte-identical recorded artifacts (LayoutData/SpawnData/TerrainData)
    // plus BiomeOrder and the scene relay, targeted to the new connection,
    // reliable-ordered so arrival order matches emission order on both
    // transports. The scene relay goes LAST so the client's pending world
    // data is armed before its load begins — the exact order a first-life
    // peer experiences.
    //
    // Retention: snapshot bytes are captured at the exact sites that already
    // broadcast them at generation completion (LayoutSendPatch /
    // Plugin.OnLevelGenerated / TerrainSyncPatch), stamped with the scene they
    // belong to, so a rejoined peer replays THIS floor, not a stale one.
    //
    // Floor classes (all decisions deterministic, never timing-based):
    //   - PROCEDURAL floor with retention matching the current scene: full
    //     bundle (biome + layout + spawn + terrain + scene relay).
    //   - NON-GENERATED scene (hub, tutorial, PvP lobby/arena, boss levels...:
    //     anything outside NextLevelLoader.InTierScene, where LayoutGenerator
    //     never runs): the scene relay ALONE reproduces exactly what
    //     first-life peers get — identical-by-construction content.
    //   - Anything else (generated floor with foreign/partial retention — e.g.
    //     a floor generated while no peer was connected): withheld with a
    //     named warning. Withholding beats half-replaying; half a replay is
    //     the silent-desync class. The peer waits safely at the menu and
    //     fully joins on the next floor transition via the normal broadcasts.
    //
    // Grants taken while the host sits at the title screen flow through the
    // PROVEN generation-broadcast path (stage 1 = biome order only) — that is
    // byte-for-byte what a first-life peer gets.
    public static class WorldReplay
    {
        private struct JoinReplayPeer
        {
            public int ConnId;
            public int Slot;
            public bool BiomeSent;  // stage-1 dedupe across bounded retries
            public long EnqueuedAtMs; // bounded-retry clock for unstable floors
            public long HeldSinceMs;  // when a feature first held this peer, 0 = never
            public bool HoldTold;     // JoinHeld was raised
            public bool SceneRelayed; // a normal transition already told this peer where to go
        }

        private const string InitialScene = "InitialLoad";
        private const string TitleScene = "TitleScreen";

        // A bundle that has waited this long for the host's floor to go stable (grant landing during a
        // load/generation) is noted in the log. It goes on waiting: who was dropped here was never told.
        private const long FloorStableTimeoutMs = 30000;
        // How long features may hold a peer; after that it joins whatever is going on.
        private const long HoldLimitMs = 60000;
        // The guest's own "Connected!" notice comes first.
        private const long HoldNoticeAfterMs = 1000;
        // Max peers processed per pump frame — bounded work, no starvation.
        private const int MaxPumpPerFrame = 4;

        // Monotonic cross-thread-safe clock (Environment.TickCount wraps; this
        // does not). Used only for the bounded-retry deadline.
        private static readonly Stopwatch Clock = Stopwatch.StartNew();

        private static readonly object Gate = new object();
        // Written by the Hello handler on the transport's NET thread; drained
        // by HostPump on the main thread.
        private static readonly Queue<JoinReplayPeer> _pendingPeers = new Queue<JoinReplayPeer>();

        // Retained CURRENT-floor snapshots + the scene they belong to.
        // Written on the main thread at the three generation-broadcast capture
        // points (which all run inside the same scene); read on the main
        // thread in HostPump/ServeFloor. No cross-thread access, no lock.
        private static string? _retainedScene;
        private static byte[]? _retainedLayout;
        private static byte[]? _retainedSpawn;
        private static byte[]? _retainedTerrain;

        // ── seams for features (main thread) ──────────────────────────────
        // Any hold returning true means the floor is not stable yet. Time spent
        // held does not count towards the FloorStableTimeoutMs give-up, but ends after HoldLimitMs.
        internal static readonly List<Func<bool>> JoinHolds = new List<Func<bool>>();
        // Raised once for a peer that has to wait because of a hold, so that it can be told why.
        internal static event Action<int /*slot*/>? JoinHeld;
        // Raised after a peer got the bundle or the relay-only scene.
        internal static event Action<int /*connId*/, int /*slot*/>? Served;

        // ── capture points (host, main thread) ────────────────────────────
        public static void RetainLayout(byte[] data)
        {
            _retainedScene = SceneManager.GetActiveScene().name;
            _retainedLayout = data;
        }
        public static void RetainSpawn(byte[] data) { _retainedSpawn = data; }
        public static void RetainTerrain(byte[] data) { _retainedTerrain = data; }

        // Called from the Hello handler (net thread) on EVERY granted slot —
        // first join, late join, and reconnect alike; the pump sorts out who
        // needs what deterministically.
        public static void EnqueueJoinReplay(int connId, int slot)
        {
            var peer = new JoinReplayPeer
            {
                ConnId = connId,
                Slot = slot,
                BiomeSent = false,
                EnqueuedAtMs = Clock.ElapsedMilliseconds,
            };
            lock (Gate) _pendingPeers.Enqueue(peer);
        }

        // Session teardown (NetManager.Disconnect).
        public static void Reset()
        {
            lock (Gate) _pendingPeers.Clear();
            InvalidateRetention();
        }

        // Drop the retained floor so it can never be replayed onto another one
        // (both stages of a tier share a scene name).
        internal static void InvalidateRetention()
        {
            _retainedScene = null;
            _retainedLayout = null;
            _retainedSpawn = null;
            _retainedTerrain = null;
        }

        // The host starts loading another scene. Queued peers have a slot, so the
        // RoomTransition broadcast reaches them: they join through it like everybody
        // else, and serving them as well would make them load the scene twice.
        internal static void OnHostTransition()
        {
            lock (Gate)
            {
                for (int i = _pendingPeers.Count; i > 0; i--)
                {
                    JoinReplayPeer peer = _pendingPeers.Dequeue();
                    peer.SceneRelayed = true;
                    _pendingPeers.Enqueue(peer);
                }
            }
        }

        // ── pump (host, main thread — Plugin.LateUpdate) ──────────────────
        public static void HostPump()
        {
            if (!NetManager.IsHost) return;
            for (int i = 0; i < MaxPumpPerFrame; i++)
            {
                JoinReplayPeer peer;
                lock (Gate)
                {
                    if (_pendingPeers.Count == 0) return;
                    peer = _pendingPeers.Dequeue();
                }

                // The peer left again before we served it — nothing to do.
                if (!NetManager.IsSlotConnected(peer.Slot))
                {
                    Plugin.Log.LogInfo($"[Sync] JoinReplay dropped for slot {peer.Slot} — peer left before emission.");
                    continue;
                }

                // Its player is back on another line already, and that one has a request of its own. Every feature
                // told the same guest everything twice.
                if (NetManager.ConnIdOfSlot(peer.Slot) != peer.ConnId) continue;

                // Stage 1 — biome order for EVERY granted slot, immediately:
                // parity with the superseded biome-only queue (first joins at
                // the title screen must see zero behavioral change).
                if (!peer.BiomeSent)
                {
                    peer.BiomeSent = true;
                    SendBiomeOrder(peer);
                }

                if (peer.SceneRelayed)
                {
                    Plugin.Log.LogInfo($"[Sync] JoinReplay not needed for slot {peer.Slot}: it joins through the scene change.");
                    continue;
                }

                // Stage 2 — grants taken at the title/pre-game have nothing to
                // replay yet; the proven generation-broadcast flow owns them.
                string scene = ActiveScene.Name;
                if (scene == TitleScene || scene == InitialScene) continue;

                // A grant landing mid-load/mid-generation waits here (bounded)
                // until the floor stops moving, then gets served in full —
                // retention completes BEFORE stability, so the bundle is
                // always self-consistent by the time it can be sent.
                bool credits = scene == EndingSync.CreditsScene;
                bool held = (credits || Held()) && MayStayHeld(ref peer, limited: !credits);
                if (held || !FloorStable())
                {
                    if (held) peer.EnqueuedAtMs = Clock.ElapsedMilliseconds;
                    else if (Clock.ElapsedMilliseconds - peer.EnqueuedAtMs >= FloorStableTimeoutMs)
                    {
                        Plugin.Log.LogWarning($"[Sync] JoinReplay still waits for a stable floor (slot {peer.Slot}).");
                        peer.EnqueuedAtMs = Clock.ElapsedMilliseconds; // said once in that time
                    }
                    lock (Gate) _pendingPeers.Enqueue(peer); // deterministic bounded retry
                    continue;
                }
                ServeFloor(peer);
            }
        }

        // Not limited: the credits. There are no new wizards in them, and the host's next scene takes the peer along.
        private static bool MayStayHeld(ref JoinReplayPeer peer, bool limited)
        {
            long now = Clock.ElapsedMilliseconds;
            if (peer.HeldSinceMs == 0) peer.HeldSinceMs = now;
            long waited = now - peer.HeldSinceMs;
            if (limited && waited >= HoldLimitMs)
            {
                ThrottledLog.Warn("join-hold", $"[Sync] slot {peer.Slot} was held for {HoldLimitMs / 1000}s and joins now.");
                return false;
            }
            if (waited >= HoldNoticeAfterMs && !peer.HoldTold)
            {
                peer.HoldTold = true;
                try { JoinHeld?.Invoke(peer.Slot); }
                catch (Exception e) { Plugin.Log.LogWarning("[Sync] JoinHeld handler failed: " + e); }
            }
            return true;
        }

        // Stage 2 decision tree — see the floor-classes doc at the header.
        private static void ServeFloor(JoinReplayPeer peer)
        {
            string scene = SceneManager.GetActiveScene().name;
            bool complete = _retainedLayout != null && _retainedSpawn != null && _retainedTerrain != null;

            if (complete && _retainedScene == scene)
            {
                NetManager.SendTo(peer.ConnId, MsgType.LayoutData, _retainedLayout!, DeliveryMode.ReliableOrdered);
                NetManager.SendTo(peer.ConnId, MsgType.SpawnData, _retainedSpawn!, DeliveryMode.ReliableOrdered);
                NetManager.SendTo(peer.ConnId, MsgType.TerrainData, _retainedTerrain!, DeliveryMode.ReliableOrdered);
                SendSceneRelay(peer.ConnId, scene);
                Plugin.Log.LogInfo(
                    "[Sync] JoinReplay bundle -> slot " + peer.Slot + " (connId=" + peer.ConnId + "): " +
                    "layout=" + _retainedLayout!.Length + "B, spawn=" + _retainedSpawn!.Length + "B, " +
                    "terrain=" + _retainedTerrain!.Length + "B, scene=" + scene);
                RaiseServed(peer);
                return;
            }

            if (!NextLevelLoader.InTierScene(scene))
            {
                // Static floor: the scene relay alone reproduces exactly what
                // a first-life peer loads (identical-by-construction content).
                SendSceneRelay(peer.ConnId, scene);
                Plugin.Log.LogInfo(
                    "[Sync] JoinReplay relay-only -> slot " + peer.Slot + " (connId=" + peer.ConnId + "): " +
                    "static floor '" + scene + "' — scene relay suffices (first-join parity).");
                RaiseServed(peer);
                return;
            }

            // Generated floor without matching retention: withholding beats
            // half-replaying (silent-desync class). Named warning; the peer
            // fully joins on the next floor transition.
            Plugin.Log.LogWarning(
                "[Sync] JoinReplay withheld for slot " + peer.Slot +
                ": generated scene '" + scene + "' has " + (complete ? "foreign" : "no") +
                " retained generation data (complete=" + complete + ", retainedScene=" +
                (_retainedScene ?? "null") + ") — peer stays at menu; fully joins next transition.");
        }

        // The peer is already served; a failing subscriber stops neither the pump nor those after it. All of them in this picture and in their order
        // (what struck a chest goes before what broke it), and with one look through the scene.
        private static void RaiseServed(JoinReplayPeer peer)
        {
            if (Served == null) return;
            long start = Clock.ElapsedMilliseconds;
            SceneLook.Together(() =>
            {
                foreach (Action<int, int> tell in Served.GetInvocationList())
                {
                    try { tell(peer.ConnId, peer.Slot); }
                    catch (Exception e)
                    {
                        Plugin.Log.LogWarning($"[Sync] JoinReplay Served handler of {tell.Method.DeclaringType} failed: {e}");
                    }
                }
            });
            Plugin.Log.LogInfo($"[Sync] JoinReplay told slot {peer.Slot} what stands: {Clock.ElapsedMilliseconds - start} ms, {SceneLook.Cost}");
        }

        private static void SendSceneRelay(int connId, string scene)
        {
            PvpModePatch.SendPvpModeTo(connId); // before the scene, as in a normal transition
            MuseumSync.SendTo(connId, scene);
            NetManager.SendTo(connId, MsgType.RoomTransition,
                Encoding.UTF8.GetBytes(scene), DeliveryMode.ReliableOrdered);
        }

        private static void SendBiomeOrder(JoinReplayPeer peer)
        {
            string order = string.Join(",", GameController.levelNameList.ToArray());
            NetManager.SendTo(peer.ConnId, MsgType.BiomeOrder,
                Encoding.UTF8.GetBytes(order), DeliveryMode.ReliableOrdered);
            Plugin.Log.LogInfo($"[Sync] JoinReplay biome -> slot {peer.Slot} (connId={peer.ConnId}): {order}");
        }

        // A floor is replayable exactly when nothing about it is still moving.
        private static bool FloorStable()
        {
            string s = ActiveScene.Name;
            if (s == TitleScene || s == InitialScene
                || LoadingScreen.loading || LayoutGenerator.isGenerating) return false;
            return true;
        }

        private static bool Held()
        {
            foreach (var hold in JoinHolds)
                if (hold()) return true;
            return false;
        }
    }

    // Runs before RoomTransitionPatch broadcasts, on the same calls: every load except the
    // game's own second call for a load that is already queued.
    [HarmonyPatch(typeof(GameController), nameof(GameController.LoadLevel))]
    internal static class JoinReplayTransitionPatch
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        static void Prefix(string givenLevelName)
        {
            if (!NetManager.IsHost) return;
            if (GameController.queuedLevelName != string.Empty
                && givenLevelName == GameController.queuedLevelName) return;
            WorldReplay.OnHostTransition();
        }
    }
}

using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Ids for enemies that every instance creates by itself: bosses, which the boss room creates
    // when a wizard walks in, and enemies that are part of a scene or a room. The host announces
    // each one; the guest binds the id to its own copy, found by name and start position. Either
    // side can be first, so the guest keeps both the announcements and the copies left over.
    [ModFeature]
    internal static class SceneEnemySync
    {
        // Marks an EnemySpawn message as such an announcement (0-3 are real parents).
        internal static readonly ParentRef PlacedParent = new ParentRef { Kind = 4, Index = -1, ChildPath = "" };

        private sealed class Local
        {
            public Enemy Enemy = null!;
            public string Key = "";
            public Vector2 StartedAt;
            public float Since;
            public int Frame; // in which it started
        }

        private sealed class Expected
        {
            public int Id;
            public string Key = "";
            public Vector2 StartedAt;
            public float Since;
            public bool Dead;
        }

        private static readonly List<Local> _unbound = new List<Local>();
        private static readonly List<Expected> _expected = new List<Expected>();
        private static string? _loadedScene; // guest: a scene whose enemies have not started yet
        private static int _loadedFrame;

        // Enemies here without an id.
        internal static int UnboundCount
        {
            get
            {
                _unbound.RemoveAll(l => l.Enemy == null);
                return _unbound.Count;
            }
        }

        // For the recorder, in every frame: without garbage.
        internal static void UnboundInto(List<Enemy> into)
        {
            foreach (var local in _unbound)
                if (local.Enemy != null) into.Add(local.Enemy);
        }

        internal static string Describe() => $"no id {UnboundCount}, expected {_expected.Count}";

        private static void Init(ConfigFile cfg)
        {
            Pump.Add(305, "scene enemies", () => HostAnnounce());
            Pump.Add(618, "scene ready", () => GuestSceneReady());
            Pump.Add(619, "scene enemies left over", () => MatchAll());
        }

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(FSM), nameof(FSM.ChangeState)),
                prefix: new HarmonyMethod(typeof(SceneEnemySync), "ChangeStatePrefix"));
            h.Patch(AccessTools.Method(typeof(Enemy), nameof(Enemy.Start)),
                postfix: new HarmonyMethod(typeof(SceneEnemySync), "EnemyStartPostfix"));

            // The host may have played on alone before the first guest came.
            foreach (var enemy in UnityEngine.Object.FindObjectsOfType<Enemy>()) EnemyStartPostfix(enemy);
        }

        // First: others only want to see the changes that really happen.
        [HarmonyPriority(Priority.First)]
        private static bool ChangeStatePrefix(FSM __instance, string targetStateName, bool allowSelfTransition) =>
            !WaitsForHost(__instance) && !WizardHelpers.WaitsForName(__instance, targetStateName) && EnemyStateSync.OnStateChange(__instance, targetStateName, allowSelfTransition);

        // Guest: until the host has announced it, an enemy stays as it is. The hub's doves would
        // fly off from where the wizards still stand after loading, and be gone before that.
        private static bool WaitsForHost(FSM fsm) =>
            _unbound.Count > 0 && NetManager.IsConnected && !NetManager.IsHost && fsm.currentState != null && IsUnbound(fsm);

        // Apart: a method with lambdas makes garbage as soon as it is entered, and every state change of anybody asks.
        // Not a practice dummy: it goes nowhere by itself, and one that the host has not got (a part of the hub that its save has not opened) is this screen's own.
        private static bool IsUnbound(FSM fsm) => _unbound.Exists(l => l.Enemy != null && l.Enemy.fsm == fsm && !(l.Enemy is TrainingDummy));

        private static void EnemyStartPostfix(Enemy __instance)
        {
            if (__instance is TrainingDummy && !TrainingDummies.Shared) return;
            var netId = __instance.GetComponent<EnemyNetId>();
            if (netId != null)
            {
                EnemyStateSync.TrackFsm(__instance, netId);
                return;
            }
            if (_unbound.Exists(l => l.Enemy == __instance)) return;
            var local = new Local
            {
                Enemy = __instance,
                Key = EnemyStateSync.KeyOf(__instance),
                StartedAt = __instance.transform.position,
                Since = Time.unscaledTime,
                Frame = Time.frameCount
            };
            _unbound.Add(local);
        }

        internal static void ResetLevel()
        {
            _unbound.Clear();
            _expected.Clear();
        }

        // Host. A failed attempt at the floor destroyed its rooms a frame ago. The guests never had them,
        // so their enemies must not be announced as gone. What stands in the scene itself stays.
        internal static void HostGenerationStarts() => _unbound.RemoveAll(l => l.Enemy == null);

        // Host. Not during generation: a failed attempt throws its rooms away again.
        private static void HostAnnounce()
        {
            if (!NetManager.IsHost || SpawnSync.HostGenActive || LoadingScreen.loading || _unbound.Count == 0) return;
            foreach (var local in _unbound)
            {
                // A dove next to the arriving wizards can fly off behind the loading screen; the guests'
                // copies wait for the host and would stand there for good.
                if (local.Enemy != null) EnemyStateSync.HostAnnouncePlaced(local.Enemy, local.Key, local.StartedAt);
                else EnemyStateSync.HostAnnounceGone(local.Key, local.StartedAt);
            }
            _unbound.Clear();
        }

        internal static void GuestExpect(int id, string key, Vector2 startedAt)
        {
            if (_expected.Exists(e => e.Id == id)) return;
            _expected.Add(new Expected { Id = id, Key = key, StartedAt = startedAt, Since = Time.unscaledTime });
            MatchAll();
        }

        // It died before the guest's copy appeared: that copy dies as soon as it does.
        internal static void GuestExpectDead(int id)
        {
            var expected = _expected.Find(e => e.Id == id);
            if (expected != null) expected.Dead = true;
        }

        private static void MatchAll()
        {
            if (_expected.Count == 0 || _unbound.Count == 0) return;
            _unbound.RemoveAll(l => l.Enemy == null);
            var expected = _expected.ToArray();
            var locals = _unbound.FindAll(l => CopyPairs.HasStarted(l.Frame, Time.frameCount)).ToArray();
            foreach (var pair in CopyPairs.Find(PlacesOf(expected, e => At(e.Key, e.StartedAt, e.Since)),
                                                PlacesOf(locals, l => At(l.Key, l.StartedAt, l.Since)), Time.unscaledTime))
            {
                var its = expected[pair.Announced];
                var local = locals[pair.Copy];
                float apart = Vector2.Distance(its.StartedAt, local.StartedAt);
                if (apart > CopyPairs.Range)
                    Plugin.Log.LogWarning($"[EnemySync] {its.Key} {its.Id} was left over: bound to the copy {apart:F1} units away");
                _expected.Remove(its);
                _unbound.Remove(local);
                EnemyStateSync.AssignNetId(local.Enemy, its.Id);
                if (its.Dead) EnemyStateSync.ClientKill(new EnemyDeath { Id = (ushort)its.Id }, quiet: true);
                else EnemyStateSync.GuestShowFirst(its.Id, local.Frame);
            }
        }

        private static CopyPairs.Place At(string key, Vector2 at, float since) => new CopyPairs.Place { Key = key, X = at.x, Y = at.y, Since = since };

        private static List<CopyPairs.Place> PlacesOf<T>(T[] all, Converter<T, CopyPairs.Place> place) =>
            new List<CopyPairs.Place>(Array.ConvertAll(all, place));

        private static void OnSceneLoaded(string scene)
        {
            _loadedScene = NetManager.IsConnected && !NetManager.IsHost ? scene : null;
            _loadedFrame = Time.frameCount;
        }

        private static void OnSessionEnd() => _loadedScene = null;

        // The next scene comes before this one was ready: what is held is not for this one.
        internal static void GuestLeaves() => _loadedScene = null;

        // Guest: a scene that is not generated is ready once its enemies have started. A generated
        // one is released by whoever builds it.
        private static void GuestSceneReady()
        {
            if (_loadedScene == null || !CopyPairs.HasStarted(_loadedFrame, Time.frameCount)) return;
            string scene = _loadedScene;
            _loadedScene = null;
            // With another scene on its way, what is held may belong to that one.
            if (NetManager.PendingSceneName != null) return;
            if (!NextLevelLoader.InTierScene(scene)) EnemyStateSync.HoldUntilLevelReady(false);
        }
    }

    // Guest: what an enemy summons comes from the host (EnemySpawn, EntitySpawn). The callers are
    // stopped, not Enemy.Spawn itself, because they use its result without a check.
    [ModFeature]
    internal static class GuestSummonBlock
    {
        private static void Patch(Harmony h)
        {
            Block(h, typeof(Enemy.SummonState), nameof(Enemy.SummonState.SummonEnemy));
            Block(h, typeof(SuperSummoner.SuperSummonerSummonState), nameof(SuperSummoner.SuperSummonerSummonState.SummonOrbFamiliar));
            h.Patch(AccessTools.Method(typeof(SuperRogue), nameof(SuperRogue.SummonClone)), prefix: new HarmonyMethod(typeof(GuestSummonBlock), nameof(ClonePrefix)),
                    postfix: new HarmonyMethod(typeof(GuestSummonBlock), nameof(CloneIsPut)));
            Block(h, typeof(FinalBoss.FinalBossChaosSummonState), nameof(FinalBoss.FinalBossChaosSummonState.SpawnLaserOrb));
            Block(h, typeof(LightningBoss.LightningBossShockBlenderState), nameof(LightningBoss.LightningBossShockBlenderState.SummonMetalOrb));
        }

        private static void Block(Harmony h, Type type, string method) =>
            h.Patch(AccessTools.Method(type, method), prefix: new HarmonyMethod(typeof(GuestSummonBlock), "Prefix"));

        internal static bool Prefix() => !NetManager.IsConnected || NetManager.IsHost;

        // The only one that shows something itself. The places are the host's, see AttackDice. The smoke where a
        // clone was before comes with its new place, see EnemyStateSync.ClientReceive.
        private static bool ClonePrefix(SuperRogue __instance, Vector2 givenPosition, ref KeyValuePair<Rogue, Vector2>? __state)
        {
            if (Prefix())
            {
                // The one that it takes if it has as many as it may have.
                foreach (var clone in __instance.cloneList)
                {
                    if (clone == null) continue;
                    __state = new KeyValuePair<Rogue, Vector2>(clone, clone.transform.position);
                    break;
                }
                return true;
            }
            Enemy.SpawnEnemyPortal(givenPosition);
            return false;
        }

        // The place is new now, its lunge or its hiding begins a frame later.
        private static void CloneIsPut(Rogue __result, string __1, KeyValuePair<Rogue, Vector2>? __state)
        {
            if (NetManager.IsHost && __state != null && __result != null && __result == __state.Value.Key && !string.IsNullOrEmpty(__1))
                EnemyStateSync.PutBeforeItsState(__result, __state.Value.Value);
        }
    }
}

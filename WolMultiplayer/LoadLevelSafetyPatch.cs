using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer
{
    // Keeps a client's relayed LoadLevel from getting stuck in its phase 2.
    //
    //   LoadLevel phase 2 calls PauseAllPlayers() at L373 but clears
    //   queuedLevelName at L375. During a client relay-load the puppet
    //   pipeline can surface an activePlayers entry whose lowerHUD claim
    //   (Player ctor: lowerHUD = GameUI.ClaimLowerHUD(this)) or fsm is still
    //   null - PauseAllPlayers dereferences player.lowerHUD unguarded right
    //   after its player==null check and throws. The throw aborts phase 2
    //   BEFORE queuedLevelName is cleared, so GameController.Update (L615)
    //   re-calls LoadLevel every frame forever: identical NRE storm in the
    //   log, Application.LoadLevel never reached, scene stuck, players gone.
    //   The same unsound entries crashed CameraController.Update via
    //   GetAlivePlayerCount, which iterates activePlayers with NO null check.
    //
    // GetPlayerPositionAverage: CameraController.Update calls it every frame
    // and it dereferences BOTH player.fsm AND player.cameraLockTransform per
    // entry with no guards.
    //
    // Fix law: intervene ONLY where vanilla would throw. Healthy state runs
    // the original untouched; corrupt state degrades gracefully (pausing,
    // counting and averaging only the entries that can take it preserves the
    // semantics everywhere vanilla does not crash). The
    // two-phase deferred re-call gate is deliberately untouched - this fix
    // makes the re-call SUCCEED.
    [ModFeature]
    internal static class LoadLevelSafetyPatch
    {
        private const float WarnIntervalSec = 2f;
        private const string DeadState = "Dead";
        private static float _lastWarnTime = -10f;

        private static void ThrottledWarn(string message)
        {
            if (Time.unscaledTime - _lastWarnTime < WarnIntervalSec) return;
            _lastWarnTime = Time.unscaledTime;
            Plugin.Log.LogWarning(message);
        }

        // The counting functions read nothing but the fsm. A wizard without a HUD (only the
        // own one has it) is sound for them; only PauseAllPlayers uses the HUD.
        private static bool HasUnsoundEntry(Player[] players, bool needsHud = false)
        {
            if (players == null) return true;
            for (int i = 0; i < players.Length; i++)
            {
                var p = players[i];
                if (p == null || p.fsm == null || (needsHud && p.lowerHUD == null)) return true;
            }
            return false;
        }

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(GameController), nameof(GameController.LoadLevel)),
                prefix: new HarmonyMethod(typeof(LoadLevelSafetyPatch), nameof(RemoveHalfBuiltWizards)));
            h.Patch(AccessTools.Method(typeof(GameController), nameof(GameController.ClearLevelStats)),
                prefix: new HarmonyMethod(typeof(LoadLevelSafetyPatch), nameof(GiveNewWizardsStats)));
        }

        // Phase 1 of LoadLevel resets the stats of every active wizard. Player.Start creates them,
        // so a wizard spawned in the same frame has none yet and the rest of phase 1 was lost. It
        // is healthy by phase 2, and its Start replaces these.
        private static void GiveNewWizardsStats()
        {
            foreach (var p in GameController.activePlayers)
                if (p.stats == null) p.stats = new PlayerEndStats();
        }

        // Phase 2 of LoadLevel resets every active wizard after it has cleared queuedLevelName, so
        // one that never finished building throws there and the scene is never loaded. Such a
        // wizard is useless; without it the load goes through and the slot is spawned again.
        private static void RemoveHalfBuiltWizards(string givenLevelName)
        {
            if (GameController.queuedLevelName == string.Empty ||
                givenLevelName != GameController.queuedLevelName) return; // phase 1 only queues

            var wizards = GameController.playerScripts;
            if (wizards == null) return;
            bool removed = false;
            for (int i = 0; i < wizards.Length; i++)
            {
                var p = wizards[i];
                if (p == null || (p.fsm != null && p.health != null && p.overheadPrompt != null)) continue;
                Plugin.Log.LogWarning($"[LoadSafety] Removed the half-built wizard of slot {i} before loading {givenLevelName} " +
                    $"(fsm={p.fsm != null} health={p.health != null} prompt={p.overheadPrompt != null})");
                Object.Destroy(p.gameObject);
                wizards[i] = null;
                removed = true;
            }
            if (removed) Player.UpdateActivePlayers();
        }

        // Vanilla dereferences lowerHUD and fsm of every wizard. Only the own wizard has a HUD, so
        // for the others do the same without it; one without an fsm cannot be paused.
        public static bool PauseAllPlayersPrefix(bool state)
        {
            var players = GameController.activePlayers;
            if (!HasUnsoundEntry(players, needsHud: true)) return true;
            if (players == null) return false;
            string stateName = state ? "Paused" : "Idle";
            foreach (var p in players)
            {
                if (p == null) continue;
                if (p.lowerHUD != null) p.lowerHUD.SetEquipMenuAllowed(!state);
                if (p.fsm == null) continue;
                p.fsm.defaultStateName = stateName;
                if (p.fsm.currentStateName != DeadState) p.fsm.ChangeState(stateName, false);
            }
            return false;
        }

        // PlayerIsDead is called from CameraController.Update every frame and
        // derefs player.fsm per entry with NO null check at all. Degrade:
        // answer "not dead" while any entry is unsound (vanilla would throw;
        // not-dead never triggers a premature run-end mid-load).
        public static bool PlayerIsDeadPrefix(ref bool __result)
        {
            if (!HasUnsoundEntry(GameController.activePlayers)) return true;
            __result = false;
            ThrottledWarn("[LoadSafety] PlayerIsDead degraded -> false: unsound activePlayers entry (vanilla NRE guarded)");
            return false;
        }

        // Vanilla body crashes on null/fsmless entries AND on a null array.
        // In those states count only sound entries instead of throwing; any
        // healthy state runs the original untouched.
        public static bool GetAlivePlayerCountPrefix(ref int __result)
        {
            var players = GameController.activePlayers;
            if (!HasUnsoundEntry(players)) return true;
            int alive = 0;
            if (players != null)
            {
                for (int i = 0; i < players.Length; i++)
                {
                    var p = players[i];
                    if (p == null || p.fsm == null || p.fsm.currentStateName == DeadState) continue;
                    alive++;
                }
            }
            __result = alive;
            ThrottledWarn($"[LoadSafety] GetAlivePlayerCount degraded: {alive} sound of {(players != null ? players.Length : 0)} entries (vanilla NRE guarded)");
            return false;
        }

        // Camera-entry soundness: vanilla GetPlayerPositionAverage derefs
        // p.fsm FIRST and p.cameraLockTransform for every non-dead entry, so
        // either null throws. We treat a null cameraLockTransform as unsound
        // even on dead entries (vanilla would skip them) — deliberate
        // over-guard: the degraded average is still correct, while the
        // alternative (under-guarding) resurrects the storm when an entry is
        // BOTH mid-init AND dead. bosses can be null pre-init, so it is
        // guarded separately in the degrade path.
        private static bool HasUnsoundCameraEntry(Player[] players)
        {
            if (players == null) return true;
            for (int i = 0; i < players.Length; i++)
            {
                var p = players[i];
                if (p == null || p.fsm == null || p.cameraLockTransform == null) return true;
            }
            return false;
        }

        // CameraController.Update calls this every frame. Degrade:
        // average only entries vanilla could not have thrown on, replicating
        // the vanilla math including the boss double-weighting; exact "Dead"
        // match per repo law (Contains false-positives on anim clip names).
        public static bool GetPlayerPositionAveragePrefix(ref Vector3 __result)
        {
            var players = GameController.activePlayers;
            if (!HasUnsoundCameraEntry(players)) return true;
            Vector3 sum = Vector3.zero;
            int n = 0;
            if (players != null)
            {
                for (int i = 0; i < players.Length; i++)
                {
                    var p = players[i];
                    if (p == null || p.fsm == null || p.fsm.currentStateName == DeadState) continue;
                    if (p.cameraLockTransform == null) continue;
                    n++;
                    sum += p.cameraLockTransform.position;
                }
            }
            var bosses = GameController.bosses;
            if (bosses != null && bosses.Count > 0)
            {
                n *= 2;
                sum *= 2f;
                foreach (var boss in bosses)
                {
                    if (boss == null) continue;
                    n++;
                    sum += boss.transform.position;
                }
            }
            __result = n != 0 ? sum / n : Vector3.zero;
            ThrottledWarn($"[LoadSafety] GetPlayerPositionAverage degraded: {n} sound of {(players != null ? players.Length : 0)} entries (vanilla NRE guarded)");
            return false;
        }
    }
}

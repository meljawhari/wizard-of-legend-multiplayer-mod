using HarmonyLib;
using Rewired;
using UnityEngine;
using WolMultiplayer.Network;
#if DEBUG
using WolMultiplayer.AutoTest;
#endif

namespace WolMultiplayer
{
    // Vanilla shows the "press Confirm to join" panels on a guest too, until the host's
    // stream has spawned that slot's wizard. A guest confirming there spawned wizard 0
    // itself, on a device with playerID -1, which the injector treats as local hardware:
    // the host's wizard then copied the guest's aim and attacks on the guest's screen.
    // On the host the second panel stays closed too: the wizards there belong to guests, and a
    // couch player's wizard would get no input. Hosting starts at the title screen only, where no wizard is
    // left, and ends there: so nobody shares the host's couch in a session, and SessionLoadout has no save of such a player to keep.
    [HarmonyPatch(typeof(PlayerCharacterSelectUI), "ClaimInputDevice")]
    internal static class ClientPanelClaimPatch
    {
        [HarmonyPrefix]
        static bool Prefix(PlayerCharacterSelectUI __instance, ref bool __result)
        {
            bool closed = NetManager.HostsSession ? __instance.playerID != 0
                                                  : NetManager.IsConnected && !NetManager.IsHost;
            if (!closed) return true;
            Plugin.Log.LogInfo($"[Sync] Ignored Confirm on join panel {__instance.playerID}");
            __result = false;
            return false;
        }
    }

    /// <summary>
    /// When a network client connects, automatically triggers P2 to join
    /// by finding Rewired player 1 and setting up a ChaosInputDevice for them,
    /// then calling SpawnPlayer directly.
    /// </summary>
    [HarmonyPatch(typeof(PlayerCharacterSelectUI), "Update")]
    internal static class P2JoinPatch
    {
        static bool Prefix(PlayerCharacterSelectUI __instance)
        {
            // Host only: spawn joiners whenever the panel is up, P1 has joined,
            // and they haven't. Not a one-shot on join — PvP's ResetStage
            // destroys players and clears p2Joined between rounds, so everyone
            // must auto-rejoin every time.
            // (Client puppets spawn from the PlayerState stream, not from this
            // UI; ClientPanelClaimPatch keeps the client's panels inert.)
            if (!NetManager.IsConnected || !NetManager.IsHost) return true;

            bool didSpawn = false;

            // ── Slot 1: the REAL char-select UI path ─────────────────────────
            // Wait for P1 to join first so we don't race ahead of them.
            if (__instance.playerID == 1
                && __instance.activated
                && GameController.playerScripts[1] == null
                && NetManager.IsSlotConnected(1)
                && VersusRound.MaySpawn(1)
                && GameController.p1Joined)
            {
                Rewired.Player rewiredP1 = ReInput.players.GetPlayer(1);
                if (rewiredP1 == null)
                {
                    Plugin.Log.LogWarning("[Net] Rewired player 1 not found.");
                    return true;
                }

                // Do NOT add a physical controller to rewiredP1.
                // Adding the keyboard here marks it as "assigned" in ClaimController,
                // which blocks P1 from claiming it when they press Confirm to join.
                // InputInjector handles all P2 input from the network instead.
                var inputDev = new ChaosInputDevice(rewiredP1);
                // ROUTING-CRITICAL: the injector keys off device.playerID.
                // Without this the P2 device keeps playerID=0 -> host routes it as
                // vanilla/original -> P2's puppet reads dead unclaimed Rewired maps and
                // freezes in gameplay.
                inputDev.playerID = 1;
                // The remote player uses a keyboard; without a primary controller the
                // inputScheme defaults to Gamepad and P2's prompts render controller glyphs.
                if (ReInput.controllers.Keyboard != null)
                    inputDev.SetPrimaryController(ReInput.controllers.Keyboard);
                AccessTools.Field(typeof(PlayerCharacterSelectUI), "playerInputDev").SetValue(__instance, inputDev);

                // Call SpawnPlayer directly — bypasses the controllerCount > 0 gate in Update
                // that would otherwise require a physical controller to be assigned.
                Plugin.Log.LogInfo("[Net] Auto-joining P2 via network...");
                AccessTools.Method(typeof(PlayerCharacterSelectUI), "SpawnPlayer").Invoke(__instance, null);
                AccessTools.Method(typeof(PlayerCharacterSelectUI), "Disable").Invoke(__instance, new object[] { false });

                Plugin.Log.LogInfo("[Net] P2 spawned.");
                didSpawn = true;
            }

            // ── SLOTS 2..N live in TickDirectSpawns() — see it for why they
            //    CANNOT ride this panel's Update (Disable() deactivates the
            //    GameObject, killing Unity Update callbacks after slot 1).

            // Skip the panel's normal Update body only on frames we acted.
            return !didSpawn;
        }

        // Slots 2..N direct-spawn retry loop — HOST ONLY, called once per frame
        // from the pump. Spawned EXACTLY like stream puppets:
        // Player.Spawn + AssignPlayerID + device.playerID set. Gated on a live
        // network peer holding the slot so empty slots stay empty. RE-CHECKED
        // EVERY FRAME: a single shot would lose any slot whose peer handshake
        // lands late or whose spawn throws transiently. Idempotent via the scripts[s] null-check;
        // re-fires after PvP ResetStage destroys players, same as the P2 path.
        //
        // AT MOST ONE SPAWN PER FRAME. Placement searches sample Physics2D
        // colliders; a transform-only teleport made in the SAME frame still
        // holds its OLD collider pose, so back-to-back placements would
        // double-book one cell or read every candidate as blocked. Spacing
        // spawns across frames lets each body settle before the next search.
        // This loop does NOT live in the P2JoinPatch prefix: that patch rides
        // PlayerCharacterSelectUI.Update, and Disable() calls SetActive(false)
        // — after slot 1 joins the panel never Updates again.
        //
        // Slot 1 comes here only where the game shows no join panel (on a floor). Panels react
        // within a frame, so a slot 1 that is still missing after this long will not get one.
        private const float PanelWaitSec = 1f;
        private static float _slot1MissingSince = -1f; // unscaled time, negative = not missing

        internal static void TickDirectSpawns()
        {
            if (!NetManager.IsConnected || !NetManager.IsHost) return;
            if (!GameController.p1Joined) return;

            var scripts = GameController.playerScripts;
            if (scripts == null) return;
            // STRICT ORDER: slots >= 2
            // place only AFTER a slot 1 that is about to come. Slot 1 is placed by the vanilla
            // SpawnPlayer tail, which knows nothing of our separation floor — if
            // a direct slot lands first, vanilla later drops slot 1 wherever it
            // likes and the baseline pairwise margin collapses to ~0.01u.
            if (scripts.Length < 2) return;
            if (scripts[1] == null && NetManager.IsSlotConnected(1) && VersusRound.MaySpawn(1))
            {
                if (_slot1MissingSince < 0f || LoadingScreen.loading) _slot1MissingSince = Time.unscaledTime;
                if (Time.unscaledTime - _slot1MissingSince < PanelWaitSec) return;
                _slot1MissingSince = -1f;
                if (!SpawnDirectSlot(1)) return;
                GameController.p2Joined = true;
                var panel = CharacterSelectUI.P2CharacterSelectUI;
                if (panel != null && panel.activated) panel.Disable(false);
                return;
            }
            _slot1MissingSince = -1f;
            for (int s = 2; s < NetManager.MaxSlots && s < scripts.Length; s++)
            {
                if (scripts[s] != null) continue;              // already in-game
                if (!NetManager.IsSlotConnected(s)) continue;  // nobody owns this slot
                if (!VersusRound.MaySpawn(s)) continue;        // joined during a round
                SpawnDirectSlot(s);
                break;                                         // one spawn per frame
            }
        }

        // Direct spawn for one network slot plus the pieces the UI path
        // gets natively from SpawnPlayer: the active-set refresh (root duo
        // cap) and near-partner placement (without it slots materialize
        // stacked on the shared PlayerSpawnArea origin).
        private static bool SpawnDirectSlot(int s)
        {
#if DEBUG
            CoverageProbe.Hit("F2.spawn.slot-direct");
#endif
            try
            {
                var dev = new ChaosInputDevice(ReInput.players.GetPlayer(0)); // backing only — queries intercepted
                dev.playerID = s;
                if (ReInput.controllers.Keyboard != null)
                    dev.SetPrimaryController(ReInput.controllers.Keyboard);
                var player = Player.Spawn(dev);
                player.AssignPlayerID(s);

                // Refresh the generalized active set BEFORE the placement
                // search — TeleportToPartner walks activePlayers.
                Player.UpdateActivePlayers();
                PlaceNearPartner(player);

                // C14 guard (diagnostic): a null device here would send Awake
                // down ClaimFreeController -> chaosInputs[Players[playerID]],
                // an out-of-range resolution for slots >= 2. Spawn() always
                // binds ours, so hitting this means something released it.
                if (player.inputDevice == null)
                {
#if DEBUG
                    CoverageProbe.Hit("F2.spawn.device-null-guard");
#endif
                    Plugin.Log.LogError($"[Net] Slot {s} spawned with NULL inputDevice — ClaimFreeController risk.");
                }

                var pos = player.transform.position;
                Plugin.Log.LogInfo($"[Net] Slot {s} wizard spawned host-side at ({pos.x:F1},{pos.y:F1}) " +
                                   $"activePlayers={GameController.activePlayers?.Length.ToString() ?? "null"}");
                return true;
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogError($"[Net] Slot {s} spawn failed: {e.Message}");
                return false;
            }
        }

        // Beside another wizard, like the tail of the game's CharacterSelectUI.SpawnPlayer. The game takes
        // any free place around that wizard by chance. With three or four wizards that can be a taken one: it
        // looks at colliders, and those of a wizard placed in this frame are still where it came from. So
        // take the place furthest from everybody.
        private static void PlaceNearPartner(Player player)
        {
            Vector2? best = null;
            float room = 0f;
            foreach (var other in GameController.playerScripts)
            {
                if (other == null || other == player) continue;
                foreach (var place in Entity.GetAvailableNearbyLocations(other.transform.position, true))
                {
                    float distance = ToNearestWizard(place, player);
                    if (distance <= room + 0.01f) continue;
                    room = distance;
                    best = place;
                }
            }
            if (best != null)
            {
                player.transform.position = best.Value;
#if DEBUG
                CoverageProbe.Hit("F2.spawn.partner-placed");
#endif
            }
            else
            {
#if DEBUG
                CoverageProbe.Hit("F2.spawn.partner-fallback");
#endif
                Plugin.Log.LogWarning($"[Net] Slot {player.playerID}: no free place beside another wizard");
                player.TeleportToPartner(-1, showSpawnPortal: false, excludeOrigin: true); // guests show the small effect below
            }
            PoolManager.GetPoolItem<AnimEffect>("TeleportEffect").Play(player.transform.position, string.Empty);
        }

        private static float ToNearestWizard(Vector2 place, Player except)
        {
            float nearest = float.MaxValue;
            foreach (var wizard in GameController.playerScripts)
                if (wizard != null && wizard != except)
                    nearest = Mathf.Min(nearest, Vector2.Distance(place, wizard.transform.position));
            return nearest;
        }
    }
}

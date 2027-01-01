using System.IO;
using System.Reflection;
using HarmonyLib;
using Rewired;
using UnityEngine;
using UnityEngine.UI;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The host decides who wins a round and when the next one begins (VersusRound.cs). Three more
    // local-random / local-input decisions are relayed here:
    //   1. Skill drops (timing, skill, location, empowered) — host relays DropSkill.
    //   2. The client's HandleSkillSpawn is suppressed (its rolls would diverge).
    //   3. The post-match rematch prompt polls local input — host relays its
    //      ResetStage(fullReset: true); the client fabricates a Confirm press.

    // Client: never roll skill drops locally.
    [HarmonyPatch(typeof(PvpController), "HandleSkillSpawn")]
    internal static class PvpSkillSpawnSuppressPatch
    {
        [HarmonyPrefix]
        static bool Prefix()
        {
            Running = true;
            return !(NetManager.IsConnected && !NetManager.IsHost);
        }

        /// <summary>The arena gives an arcana right now, and opens a portal for it.</summary>
        internal static bool Running { get; private set; }

        [HarmonyFinalizer]
        static void Finalizer() => Running = false;
    }

    // PvP skill drops: the final resting position is RANDOMIZED inside
    // ItemSpawner.SpawnItem (GetRandomSpawnLocation → item.targetVector) with
    // independent UnityEngine.Random on each instance, so relaying only the base
    // spawn location would leave the arcana at DIFFERENT spots on each screen. So the
    // host's ACTUAL final position (targetVector) is relayed and the client's item
    // hops there with NO re-randomization, from the place where the host's appeared. Its portal
    // opens there too: it stood below the resting place, up to 2.9 units from the host's, in every
    // match (landing-press-versus 2026-12-28_16-24-16, 48.5 s), and also under an arcana that a wizard put down, which has none.
    //
    // NOT attribute-patched — applied deferred (see PROGRESS.md static-init rule).
    internal static class PvpSkillDropRelayPatch
    {
        // True while the client spawns a relayed drop — lets that spawn through the
        // client-suppress prefix and stops the host postfix from re-relaying.
        internal static bool Applying;

        // Host postfix on ItemSpawner.SpawnItem: relay every PvP SkillDrop's resolved
        // skill (otherValue carries the Signature/Empowered/New suffixes) + final pos.
        internal static void SpawnItemPostfix(ItemSpawner.PoolType poolType, Vector2 __1,
            string otherValue, bool useLifeTime, PickupItem __result)
        {
            if (Applying || __result == null) return;
            if (!NetManager.IsConnected || !NetManager.IsHost || !GameController.pvpOn) return;
            if (poolType != ItemSpawner.PoolType.SkillDrop) return;

            Vector2 finalPos = __result.finishedMoving
                ? (Vector2)__result.transform.position
                : __result.targetVector;

            NetManager.SendMsg(MsgType.PvpSkillDrop,
                new ArenaDrop
                {
                    X = finalPos.x, Y = finalPos.y, Skill = otherValue ?? string.Empty, TimesOut = useLifeTime,
                    FromX = __1.x, FromY = __1.y, Hops = !__result.finishedMoving, Portal = PvpSkillSpawnSuppressPatch.Running,
                }.Write());
            Plugin.Log.LogInfo($"[Pvp] SkillDrop relayed: {otherValue} @ {finalPos}");
        }

        // Client prefix on ItemSpawner.SpawnItem: never spawn a PvP skill drop
        // locally — the client's drops come exclusively from the host relay.
        internal static bool SpawnItemPrefix(ItemSpawner.PoolType poolType, ref PickupItem __result)
        {
            if (Applying) return true; // this IS the relayed spawn
            if (NetManager.IsConnected && !NetManager.IsHost && GameController.pvpOn
                && poolType == ItemSpawner.PoolType.SkillDrop)
            {
                __result = null!;
                return false;
            }
            return true;
        }

        public static void ClientApply(byte[] data)
        {
            var drop = ArenaDrop.Read(data);
            var pos = new Vector2(drop.X, drop.Y);
            Applying = true;
            try
            {
                // No re-randomization (randomizeSpawnLocation:false, randomizeMovement:false).
                var from = new Vector2(drop.FromX, drop.FromY);
                var item = GameController.itemSpawner.SpawnItem(
                    ItemSpawner.PoolType.SkillDrop, drop.Hops ? from : pos,
                    randomizeSpawnLocation: false, 1.5f, drop.Skill,
                    useMinDist: false, drop.TimesOut,
                    randomizeMovement: false);
                if (drop.Hops && item != null) // as FloorLootSync.Create
                {
                    item.targetVector = pos;
                    item.SetInitDistance();
                }
                SoundManager.PlayAudio("DropSpell", 1f, false, -1f, -1f); // as LootManager.DropSkill
                if (drop.Portal) Player.SpawnAllyPortal(from + 0.5f * Vector2.down, 0.5f); // as HandleSkillSpawn
            }
            finally { Applying = false; }
            Plugin.Log.LogInfo($"[Pvp] SkillDrop applied: {drop.Skill} @ {pos}");
        }
    }

    // ── Match-end (rematch/exit) sync ────────────────────────────────────────
    //
    // The vanilla end-of-match prompt is decided by the WINNER, who can be on
    // EITHER instance. The HOST is the sole executor of ResetStage(full)[+LoadLevel]
    // (authoritative for scene transitions); the client must NEVER run them from its
    // own MatchOver (black screen when a guest wins and chooses Exit).
    //
    // Symmetric choice sync (no fragile winner/decider reflection — a WinnerId
    // disagreement between instances could deadlock the host):
    // during the prompt, each instance RELAYS its local human's Confirm/Cancel to the
    // peer AND resolves its own prompt from a relayed choice. Whoever presses (the
    // winner, in practice) drives both. The HOST executes; the client's ResetStage/
    // LoadLevel are suppressed and it mirrors via PvpReset + RoomTransition relays.
    internal static class PvpMatchEnd
    {
        internal static bool RelayDrivenReset;  // set while a relayed PvpReset is applied
        internal static bool ClientRelayLoad;   // set while a relayed scene load starts
        private static bool _relayedThisPrompt;
        internal static bool Injecting;         // this GetAnyDeviceButton call is an injected choice

        // Cached from PvpController.Awake. We cache the buttonPrompts GameObject directly
        // so PromptActive() is O(1) — NO FindObjectOfType, NO per-call reflection. The
        // prompt patches run PromptActive() on every InputController.GetAnyDeviceButton
        // call (incl. the title-screen menu every frame), where a scan makes the cursor choppy.
        private static GameObject? _buttonPrompts;
        internal static PvpController? Controller; // Unity-null once its scene is gone

        internal static void SetCtrl(PvpController c)
        {
            Controller = c;
            _buttonPrompts = Traverse.Create(c).Field("buttonPrompts").GetValue() as GameObject;
        }

        internal static bool PromptActive()
        {
            // _buttonPrompts becomes Unity-null when its PvpController is destroyed
            // (scene change) → false with no scan. Only ever true inside a PvP match.
            return _buttonPrompts != null && _buttonPrompts.activeInHierarchy;
        }

        internal static void ResetPromptGuards() => _relayedThisPrompt = false;

        // Relay this instance's local choice to the peer, once per prompt.
        internal static void RelayChoiceOnce(int selection)
        {
            if (_relayedThisPrompt) return;
            _relayedThisPrompt = true;
            NetManager.SendMsg(MsgType.PvpChoice, new byte[] { (byte)selection });
            Plugin.Log.LogInfo($"[Pvp] Match-end choice relayed: {(selection == 0 ? "rematch" : "exit")}");
        }
    }

    // Host: relay the authoritative ResetStage(full) so the client mirrors it.
    [HarmonyPatch(typeof(PvpController), "ResetStage")]
    internal static class PvpResetPatch
    {
        [HarmonyPrefix]
        static bool Prefix(bool fullReset)
        {
            if (!NetManager.IsConnected) return true;

            if (NetManager.IsHost)
            {
                NetManager.SendMsg(MsgType.PvpReset, new VersusNews
                {
                    Kind = fullReset ? VersusNewsKind.Rematch : VersusNewsKind.NextRound,
                    LastState = PlayerStateSync.LastSent
                }.Write());
                if (fullReset)
                {
                    Plugin.Log.LogInfo("[Pvp] ResetStage(full) relayed");
                    PvpWinTokenWidenPatch.RemoveRows();
                    VersusRound.RematchBegins();
                }
                return true; // host executes
            }

            // Client: both are host-driven. The one between two rounds waits for the host's
            // (VersusRound), at match end only a relay-applied reset passes. (The LoadLevel that follows
            // in MatchOver's exit branch is blocked deterministically by ClientLoadGatePatch.)
            if (!PvpMatchEnd.RelayDrivenReset && (fullReset || !VersusRound.MayReset()))
                return false;
            if (fullReset) PvpWinTokenWidenPatch.RemoveRows();
            return true;
        }
    }

    // Client scene loads are host-authoritative: suppress any client-initiated
    // GameController.LoadLevel EXCEPT relay-driven ones and TitleScreen (exit/disconnect).
    // This is what stops the client's MatchOver LoadLevel("PvP") from black-screening
    // the client; it covers every caller, not only NextLevelLoader.
    [HarmonyPatch(typeof(GameController), "LoadLevel")]
    internal static class ClientLoadGatePatch
    {
        [HarmonyPrefix]
        static bool Prefix(string givenLevelName)
        {
            if (!NetManager.IsConnected || NetManager.IsHost) return true;
            // LoadLevel is a two-phase deferred load: the first call queues (sets
            // queuedLevelName) and returns; GameController.Update then re-calls
            // LoadLevel(queuedLevelName) to actually load. That deferred re-call MUST
            // be allowed or an approved load never finishes → client hangs on the
            // loading screen. Gate only INITIAL calls.
            if (GameController.queuedLevelName != string.Empty
                && givenLevelName == GameController.queuedLevelName) return true;
            if (PvpMatchEnd.ClientRelayLoad) return true;      // relay-driven initial load
            if (givenLevelName == "TitleScreen") return true;  // exit/disconnect
            Plugin.Log.LogInfo($"[Net] Suppressed client-initiated LoadLevel: {givenLevelName}");
            return false;
        }
    }

    // Cache the PvpController so PromptActive() is reliable.
    [HarmonyPatch(typeof(PvpController), "Awake")]
    internal static class PvpControllerCachePatch
    {
        [HarmonyPostfix]
        static void Postfix(PvpController __instance) => PvpMatchEnd.SetCtrl(__instance);
    }

    [HarmonyPatch(typeof(StageTitleUI), "Announce")]
    internal static class PvpWinnerTextPatch
    {
        private static readonly AccessTools.FieldRef<StageTitleUI, UnityEngine.UI.Text> Line = AccessTools.FieldRefAccess<StageTitleUI, UnityEngine.UI.Text>("stageTitleText");

        // A name of 32 wide letters is several times as wide as the screen in these large ones: smaller letters, then fewer.
        private static string Shorter(StageTitleUI title, string name, string won, ref int fontSize)
        {
            var line = Line(title);
            if (line == null || LineWidth.CanvasOf(line) == null) return name;
            string shown = NameFit.Fit(name, fontSize, fontSize / 2, LineWidth.OfScreen(line),
                (text, size) => LineWidth.Of(line, text + won, TextManager.GetAdjustedFontSize(size)), out int fitted);
            fontSize = fitted;
            return shown;
        }

        [HarmonyPrefix]
        static bool Prefix(StageTitleUI __instance, ref string announceText, ref int fontSize)
        {
            if (!NetManager.IsConnected || PvpMatchEnd.Controller == null) return true;
            if (VersusRound.WrongDraw(announceText))
            {
                __instance.AnnounceVictory(TextManager.GetUIText("pvp-victory")); // comes back here with that text
                return false;
            }
            int size = fontSize;
            announceText = VersusRound.ResultText(announceText, (name, won) => Shorter(__instance, name, won, ref size));
            fontSize = size;
            return true;
        }
    }

    // ── versus for N>=3 players ──────────────────────────────────────────
    // Vanilla hardcodes numberOfPlayers=2, which sizes every round array and gates
    // warmup via BothPlayersAlive (activePlayers.Length == numberOfPlayers) — never
    // true at 3-4 players (the warmup deadlock). Setting the real count BEFORE
    // vanilla Start() allocates makes ALL duo loops/widens work unchanged.
    [HarmonyPatch(typeof(PvpController), "Start")]
    internal static class PvpNPlayerStartPatch
    {
        [HarmonyPrefix]
        static void Prefix(PvpController __instance)
        {
            if (!NetManager.IsConnected) return;
            int n = GameController.activePlayers?.Length ?? 0;
            if (n < 2) n = NetManager.PeerSlotCount + 1; // boot-race fallback
            int target = Mathf.Clamp(n, 2, NetManager.MaxSlots);
            AccessTools.Field(typeof(PvpController), "numberOfPlayers")
                       .SetValue(__instance, target);
            Plugin.Log.LogInfo($"[Pvp] numberOfPlayers -> {target} (active={n})");
        }
    }

    // Before the first bell the game leaves slots 2+ where they were created.
    [HarmonyPatch(typeof(PvpController), "SetStageLayout")]
    internal static class PvpExtraSpawnPlacementPatch
    {
        [HarmonyPostfix]
        static void Postfix(PvpController __instance)
        {
            if (!NetManager.IsConnected || GameController.activePlayers == null) return;
            foreach (Player wizard in GameController.activePlayers)
                if (wizard != null && wizard.playerID >= 2)
                    PlayerStateSync.Place(wizard, VersusPlaces.Of(__instance, wizard.playerID));
        }
    }

    // ── multi-round: FFA round semantics at N>2 ───────────────────────────
    // Vanilla round lifecycle assumes DUO everywhere:
    //   * Update()'s live-match gate `!BothPlayersAlive` ends the round on the
    //     FIRST death (at N=3 two wizards are still standing). The INTENT is
    //     last-man-standing: the round must continue while >= 2 wizards are
    //     alive. Warmup (its other call site) keeps the all-alive meaning.
    //   * AddWinToken() clamps playerID to 0..1 and the UI ships only
    //     P1WinCount/P2WinCount containers - slots 2+ wins land on P2's row.
    //
    // Alive-gate override: ONLY during a live match (playersReady && !matchOver)
    // reinterpret BothPlayersAlive as "more than one wizard standing"; warmup
    // and duo runs keep exact vanilla behavior (at 2 players both formulas are
    // identical, so this is provably duo-neutral).
    [HarmonyPatch(typeof(PvpController), "BothPlayersAlive", MethodType.Getter)]
    internal static class PvpFfaAliveGatePatch
    {
        // Cached: PvpController.Update asks this every frame.
        private static readonly FieldInfo PlayersReadyField =
            AccessTools.Field(typeof(PvpController), "playersReady");
        private static readonly FieldInfo MatchOverField =
            AccessTools.Field(typeof(PvpController), "matchOver");

        [HarmonyPostfix]
        static void Postfix(PvpController __instance, ref bool __result)
        {
            // Only RESCUE false results: at N>=2 the roster count never shrinks
            // on death, so vanilla "all alive" stays true forever and the round
            // can NEVER end naturally past duo - the real defect. While two or
            // more wizards stand during a LIVE match, report true (round keeps
            // running); at <=1 alive leave vanilla false -> MatchOver fires.
            // Duo is provably untouched: after the single death alive==1 ->
            // stays false, exactly vanilla.
            if (!NetManager.IsConnected) return;
            bool ready = (bool)PlayersReadyField.GetValue(__instance);
            bool over = (bool)MatchOverField.GetValue(__instance);
            if (!ready || over) return;
            if (!NetManager.IsHost)
            {
                __result = !VersusRound.EndDue; // who lies dead here does not count
                return;
            }
            if (__result) return;

            var players = GameController.activePlayers;
            int alive = 0;
            if (players != null)
                foreach (var p in players)
                    if (p != null && (p.fsm == null || p.fsm.currentStateName != "Dead"))
                        alive++;
            if (alive >= 2) __result = true; // keep the round running
        }
    }

    // Win-token widening: slots 2+ get their own row, cloned from P2's and stacked below the
    // duo rows. The row must exist before the slot's first token: vanilla clamps the slot to
    // 0..1 and would hang the token on P2's row.
    [HarmonyPatch(typeof(PvpController), "AddWinToken")]
    internal static class PvpWinTokenWidenPatch
    {
        internal static readonly Transform[] ExtraContainers =
            new Transform[NetManager.MaxSlots];

        private static Transform RowFor(PvpController ctrl, int slot)
        {
            if (ExtraContainers[slot] != null) return ExtraContainers[slot];
            var p2Row = ((Transform[])AccessTools.Field(typeof(PvpController),
                "winCountTransform").GetValue(ctrl))[1];
            var row = Object.Instantiate(p2Row.gameObject, p2Row.parent).GetComponent<RectTransform>();
            row.name = "P" + (slot + 1) + "WinCount";
            for (int i = row.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(row.GetChild(i).gameObject); // the wins P2 already has
            row.anchoredPosition = p2Row.GetComponent<RectTransform>().anchoredPosition
                                   + new Vector2(0f, -60f * (slot - 1));
            Plugin.Log.LogInfo($"[Pvp] cloned win-count row for slot {slot}");
            return ExtraContainers[slot] = row;
        }

        // The win that the counter of this slot now stands at, for who was not there when it was won.
        internal static void Hang(PvpController ctrl, int slot)
        {
            Player[] wizards = GameController.playerScripts;
            Color cape = slot < wizards.Length && wizards[slot] != null ? wizards[slot].capeColor : Color.gray;
            AccessTools.Method(typeof(PvpController), "AddWinToken").Invoke(ctrl, new object[] { slot, cape });
        }

        internal static void TakeOff(PvpController ctrl, int slot)
        {
            Transform row = slot > 1 ? ExtraContainers[slot] : ((Transform[])AccessTools.Field(typeof(PvpController), "winCountTransform").GetValue(ctrl))[slot];
            for (int i = row != null ? row.childCount - 1 : -1; i >= 0; i--)
                if (row!.GetChild(i).Find("CapeColor") != null) Object.DestroyImmediate(row.GetChild(i).gameObject);
        }

        // A rematch starts at zero wins; vanilla only empties the duo rows.
        internal static void RemoveRows()
        {
            for (int s = 0; s < ExtraContainers.Length; s++)
            {
                if (ExtraContainers[s] != null) Object.Destroy(ExtraContainers[s].gameObject);
                ExtraContainers[s] = null!;
            }
        }

        [HarmonyPrefix]
        static bool Prefix(PvpController __instance, int playerID, Color capeColor)
        {
            if (playerID <= 1 || !NetManager.IsConnected) return true;
            try
            {
                var row = RowFor(__instance, playerID);
                var prefab = (GameObject)AccessTools.Field(typeof(PvpController),
                    "winCountTokenPrefab").GetValue(__instance);
                var counts = (int[])AccessTools.Field(typeof(PvpController),
                    "playerWinCounts").GetValue(__instance);
                var go = Object.Instantiate(prefab);
                var rt = go.GetComponent<RectTransform>();
                rt.SetParent(row, false);
                float num = 0.14f * (counts[playerID] - 1);
                rt.anchorMin = new Vector2(num, 0f);
                rt.anchorMax = new Vector2(num + 0.14f, 1f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                go.transform.Find("CapeColor").GetComponent<Image>().color =
                    capeColor * 1.4f;
                var dim = capeColor * 0.4f; dim.a = 1f;
                go.transform.Find("Circle").GetComponent<Image>().color = dim;
                go.GetComponent<Animator>().Play("Spawn");
                Plugin.Log.LogInfo($"[Pvp] win token routed to extra row slot {playerID}");
                return false; // vanilla duo path skipped for slots 2+
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"[Pvp] extra win token failed: {e.Message}");
                return true; // fall back to vanilla rather than lose the event
            }
        }
    }

    // ── readiness generalization ──────────────────────────────────────────
    // Vanilla warmup readiness is PHYSICS-TRIGGER positional: each player's
    // own "AllyFloorContact" child collider must overlap one of the TWO
    // trigger zones shipped with each arena (OnTriggerStay2D keyed by
    // col.transform.parent.GetComponent<Player>()). At N>2 there are no
    // zones for extra slots and none ship as world objects to clone, and a
    // wizard parked exactly on a cloned lookalike never latches. Generalize the INTENT instead of the
    // mechanism: everyone is "in position" when every wizard is alive and
    // stationary (warmup has no movement input; during live rounds wizards
    // move, so vanilla behavior is untouched there).
    [HarmonyPatch(typeof(PvpController), "BothPlayersReady", MethodType.Getter)]
    internal static class PvpNPlayerReadyPatch
    {
        private const float StationarySpeed = 0.1f;

        [HarmonyPostfix]
        static void Postfix(PvpController __instance, ref bool __result)
        {
            if (__result || !NetManager.IsConnected) return;
            var players = GameController.activePlayers;
            if (players == null || players.Length < 2) return;
            for (int i = 0; i < players.Length; i++)
            {
                var p = players[i];
                if (p == null) return;
                if (p.fsm != null && p.fsm.currentStateName == "Dead") return;
                var rb = p.GetComponent<Rigidbody2D>();
                float speed = rb != null ? rb.velocity.magnitude : 0f;
                if (speed > StationarySpeed) return;
            }
            __result = true;
        }
    }

    // ── roster-array guard for PvpController.Update ──────────────────────
    // Vanilla sizes playerReadyCheck/playerFallCheck/playerWinCounts to numberOfPlayers and
    // Update indexes them by EVERY active player's playerID. Stray joins
    // ("Press A/Space" windows) create transient players
    // whose IDs exceed the arrays -> IndexOutOfRangeException every tick ->
    // PvpController.Update dies -> bell never rings -> round frozen. Grow the arrays defensively whenever a
    // higher ID appears; vanilla logic otherwise untouched.
    [HarmonyPatch(typeof(PvpController), "Update")]
    internal static class PvpRosterArrayGuardPatch
    {
        // Cached: this runs on every PvpController.Update.
        private static readonly FieldInfo NumberOfPlayersField =
            AccessTools.Field(typeof(PvpController), "numberOfPlayers");
        private static readonly FieldInfo ReadyCheckField =
            AccessTools.Field(typeof(PvpController), "playerReadyCheck");
        private static readonly FieldInfo FallCheckField =
            AccessTools.Field(typeof(PvpController), "playerFallCheck");
        private static readonly FieldInfo WinCountsField =
            AccessTools.Field(typeof(PvpController), "playerWinCounts");

        [HarmonyPrefix]
        static void Prefix(PvpController __instance)
        {
            var players = GameController.activePlayers;
            if (players == null || players.Length == 0) return;

            // Keep numberOfPlayers coupled to the LIVE roster. Start-time
            // sampling races puppet streaming on clients (frozen at 2 while 3
            // stand -> warmup check unsatisfiable -> bell never rings).
            // Between rounds the wizards come back one by one. The host counts the
            // guests whose wizard is still to come, or the next round starts without
            // them: not reset, not at their start position, not protected until the bell.
            int roster = players.Length;
            if (NetManager.IsConnected && NetManager.IsHost)
                roster = Mathf.Max(roster, NetManager.PeerSlotCount + 1);
            int expected = Mathf.Clamp(roster, 2, NetManager.MaxSlots);
            int current = (int)NumberOfPlayersField.GetValue(__instance);
            if (current != expected)
            {
                NumberOfPlayersField.SetValue(__instance, expected);
                Plugin.Log.LogInfo($"[Pvp] numberOfPlayers {current} -> {expected} (live roster)");
            }

            int needed = 0;
            foreach (var p in players)
                if (p != null && p.playerID + 1 > needed) needed = p.playerID + 1;
            if (needed == 0) return;
            Grow<bool>(ReadyCheckField, __instance, needed);
            Grow<bool>(FallCheckField, __instance, needed);
            // MatchOver also reads win counts for every i < numberOfPlayers.
            Grow<int>(WinCountsField, __instance, Mathf.Max(needed, expected));
        }

        private static void Grow<T>(FieldInfo field, PvpController instance, int needed)
        {
            var arr = field.GetValue(instance) as T[];
            if (arr == null || arr.Length >= needed) return;
            var grown = new T[needed];
            arr.CopyTo(grown, 0);
            field.SetValue(instance, grown);
            Plugin.Log.LogInfo($"[Pvp] grew {field.Name} -> {needed} (stray join guard)");
        }
    }

    // Prompt input: relay the local human's press to the peer AND inject the peer's
    // relayed choice. Symmetric on both instances; the host executes, client suppressed.
    [HarmonyPatch(typeof(InputController), "GetAnyDeviceButtonDown")]
    internal static class PvpPromptConfirmPatch
    {
        [HarmonyPrefix]
        static bool Prefix(string buttonName, ref Controller __result)
        {
            PvpMatchEnd.Injecting = false;
            if (buttonName != "Confirm" || !NetManager.IsConnected) return true;
            if (!PvpMatchEnd.PromptActive()) return true;
            // Receiver path: resolve from the relayed choice (Confirm == rematch == 0).
            if (NetManager.PendingPvpChoice == 0)
            {
                NetManager.ConsumePvpChoice();
                __result = ReInput.controllers.Keyboard;
                PvpMatchEnd.Injecting = true;
                return false;
            }
            return true; // otherwise read the local human's real input
        }

        [HarmonyPostfix]
        static void Postfix(string buttonName, Controller __result)
        {
            if (PvpMatchEnd.Injecting) { PvpMatchEnd.Injecting = false; return; }
            if (buttonName != "Confirm" || !NetManager.IsConnected) return;
            if (!PvpMatchEnd.PromptActive()) return;
            if (__result != null) PvpMatchEnd.RelayChoiceOnce(0); // local rematch → relay
        }
    }

    [HarmonyPatch(typeof(InputController), "GetAnyDeviceButtonUp")]
    internal static class PvpPromptCancelPatch
    {
        [HarmonyPrefix]
        static bool Prefix(string buttonName, ref Controller __result)
        {
            PvpMatchEnd.Injecting = false;
            if (buttonName != "Cancel" || !NetManager.IsConnected) return true;
            if (!PvpMatchEnd.PromptActive()) return true;
            if (NetManager.PendingPvpChoice == 1)
            {
                NetManager.ConsumePvpChoice();
                __result = ReInput.controllers.Keyboard;
                PvpMatchEnd.Injecting = true;
                return false;
            }
            return true;
        }

        [HarmonyPostfix]
        static void Postfix(string buttonName, Controller __result)
        {
            if (PvpMatchEnd.Injecting) { PvpMatchEnd.Injecting = false; return; }
            if (buttonName != "Cancel" || !NetManager.IsConnected) return;
            if (!PvpMatchEnd.PromptActive()) return;
            if (__result != null) PvpMatchEnd.RelayChoiceOnce(1); // local exit → relay
        }
    }

    // ── Prompt-window input isolation ────────────────────────────────────────
    //
    // The injected match-end choice rides InputController.GetAnyDeviceButtonDown/
    // Up, which MANY UI systems poll (verified via decompile: PauseMenuUI,
    // MinimapFullscreen, ConfigMenu, OptionsMenu, LevelSummary, …). During the
    // prompt window only one of those is a realistic competitor — PauseMenuUI's
    // HandleConfirmInput polls "Confirm" whenever it has focus (MinimapFullscreen
    // polls only "Map"; GameController only "Debug") — and a stolen injected edge
    // deadlocks the match-end flow (the choice is consumed by the wrong reader).
    // Block the pause menu from opening AND from handling Confirm while the
    // prompt is up; that both removes the steal vector and matches vanilla intent
    // (the winner shouldn't pause through their own prompt either).
    [HarmonyPatch(typeof(PauseMenuUI), "TogglePause")]
    internal static class PvpPromptPauseBlockPatch
    {
        [HarmonyPrefix]
        static bool Prefix()
        {
            if (NetManager.IsConnected && PvpMatchEnd.PromptActive())
                return false; // no pausing while the rematch/exit prompt is showing
            return true;
        }
    }

    [HarmonyPatch(typeof(PauseMenuUI), "HandleConfirmInput")]
    internal static class PvpPromptPauseConfirmGuardPatch
    {
        [HarmonyPrefix]
        static bool Prefix()
        {
            if (NetManager.IsConnected && PvpMatchEnd.PromptActive())
                return false; // an already-open menu must not consume prompt edges
            return true;
        }
    }
}

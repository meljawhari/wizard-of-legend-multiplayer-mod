using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // What happens to a wizard who dies in co-op. The rules are the game's own; the host applies
    // them and the guests show the result.
    //   - While somebody lives, the fallen become ghosts that stay near a living wizard. Souls of
    //     slain enemies fill the ghost's bar; when it is full, Confirm brings the wizard back.
    //   - A resurrection item brings its wearer back at once, on Confirm.
    //   - Whoever is still dead gets up on the next floor with 15% health (GameController.LoadLevel).
    //   - The run is over when nobody lives and nobody can get up with an item.
    // Changed for three and four players: a ghost whose wizard dies goes on to the next living
    // one (the game removed the ghost). Interact does the same by choice. The camera shows
    // whom the own ghost follows, see CameraSyncPatch.
    // Getting up is always Player.ResetPlayer on the host, whatever the reason; it reaches the
    // guests through PlayerState. FallenState carries what is needed around it. In versus none
    // of this applies, and the duel after a boss belongs to BossDuel.
    [ModFeature]
    internal static class Spectate
    {
        private const float SummaryDelaySec = 1f;     // DeadState.deathSummaryDelay
        private const float OwnGhostSlack = 1.5f;     // units; the own ghost moves ahead of the host's
        private const float GhostJump = 8f;           // farther than this it is placed, not moved
        private const float CatchUpPerSec = 12f;
        private const float HintSec = 6f;
        private const string GhostPrefab = "Assets/Prefabs/Player/Ghost.prefab"; // as DeadState has it

        // Nobody can go on. Stays set until the next scene.
        internal static bool RunOver { get; private set; }

        /// <summary>For how long, 0 or more.</summary>
        internal static float RunOverFor => Time.unscaledTime - _runOverAt;
        private static float _runOverAt = float.MinValue;
#if DEBUG
        internal static void SetRunOverFor(float seconds) => _runOverAt = Time.unscaledTime - seconds; // last-shots
#endif

        private static bool _summaryShown;
        private static float _summaryAt;
        private static bool _hintShown;
        private static string _hint = string.Empty;
        private static readonly FallenBeat _beat = new FallenBeat(); // host
        private static float _sendUntil;                             // host
        private static FallenState? _state;                          // guest: the latest one
        private static bool _hadState;                               // guest: one has been shown on this floor already
        private static bool _stateIsNew;
        private static ushort _taken;                                // host: souls taken in this session. Guest: those of the state shown last
        private static readonly StreamOrder _order = new StreamOrder(); // guest
        private static ushort _number;                                  // host: of the last one sent
        private static readonly bool[] _wasDead = new bool[NetManager.MaxSlots];
        private static readonly Fallen[] _how = new Fallen[NetManager.MaxSlots]; // guest: the last heard
        private static readonly string?[] _getsUpWith = new string?[NetManager.MaxSlots]; // guest: the ID of the item with which it began to get up

        private static bool Leading => NetManager.SessionActive && NetManager.IsHost;
        private static bool Following => NetManager.IsConnected && !NetManager.IsHost;

        private static FieldInfo DeadField(string name) => AccessTools.Field(AccessTools.Inner(typeof(Player), "DeadState"), name);

        private static void Init(ConfigFile cfg)
        {
            NetManager.Handle(MsgType.FallenState, OnState);
            Pump.Add(310, "fallen wizards (host)", () => Lead());
            Pump.Add(660, "fallen wizards", () => Tick());
            // Whoever joins now would get a wizard in a run that is already over.
            WorldReplay.JoinHolds.Add(() => RunOver);
        }

        private static void Patch(Harmony h)
        {
            Type dead = AccessTools.Inner(typeof(Player), "DeadState");
            h.Patch(AccessTools.Method(dead, "OnEnter"),
                prefix: new HarmonyMethod(typeof(Spectate), "DeathPrefix"),
                finalizer: new HarmonyMethod(typeof(Spectate), "DeathFinalizer"));
            h.Patch(AccessTools.Method(dead, "HandleResurrect"),
                prefix: new HarmonyMethod(typeof(Spectate), "ResurrectPrefix"));
            h.Patch(AccessTools.Method(typeof(GameController), "AllPlayersDead"),
                prefix: new HarmonyMethod(typeof(Spectate), "AllDeadPrefix"));
            h.Patch(AccessTools.Method(typeof(Ghost), "OtherPlayerDead"),
                prefix: new HarmonyMethod(typeof(Spectate), "WatchedDeadPrefix"));
            h.Patch(AccessTools.Method(typeof(Ghost), "Update"),
                postfix: new HarmonyMethod(typeof(Spectate), "GhostPostfix"));
            h.Patch(AccessTools.Method(AccessTools.Inner(typeof(Ghost), "MoveOnState"), "OnEnter"),
                prefix: new HarmonyMethod(typeof(Spectate), "MoveOnPrefix"));
            h.Patch(AccessTools.Method(typeof(SoulPowerup), "OnTriggerStay2D"),
                prefix: new HarmonyMethod(typeof(Spectate), "SoulTouchedPrefix"), postfix: new HarmonyMethod(typeof(Spectate), "SoulTouchedPostfix"));
        }

        private static void OnSceneLoaded(string scene)
        {
            RunOver = false;
            _summaryShown = false;
            Forget();
        }

        private static void OnSessionEnd()
        {
            _runOverAt = float.MinValue;
            _hintShown = false;
            _taken = 0;
#if DEBUG
            Returns = ReturnPortals = 0;
#endif
            _order.Clear();
            Forget();
        }

        private static void Forget()
        {
            Array.Clear(_getsUpWith, 0, _getsUpWith.Length);
            _state = null;
            _hadState = false;
            Array.Clear(_wasDead, 0, _wasDead.Length);
            Array.Clear(_how, 0, _how.Length);
        }

        // -- Both ------------------------------------------------------------------------------

        // Whom the player of this slot sees while dead, or null.
        internal static Player? WatchedBy(int slot)
        {
            Ghost? ghost = GhostOf(slot);
            return ghost != null && ghost.otherPlayer != null && !ghost.otherPlayer.IsDead ? ghost.otherPlayer : null;
        }

        /// <summary>Whom the camera shows to the player of this slot while dead, or null. Also one who has just fallen, until the host names the next one: in
        /// between the camera of a guest went back toward its own body, and then on to the next one.</summary>
        internal static Player? ShownTo(int slot)
        {
            Ghost? ghost = GhostOf(slot);
            return ghost != null && ghost.otherPlayer != null ? ghost.otherPlayer : null;
        }

        internal static Ghost? GhostOf(int slot)
        {
            foreach (GameObject item in GameController.ghosts)
            {
                Ghost? ghost = item != null ? item.GetComponent<Ghost>() : null;
                if (ghost != null && ghost.parentPlayer != null && ghost.parentPlayer.playerID == slot) return ghost;
            }
            return null;
        }

        private static Player? WizardOf(int slot)
        {
            Player[] all = GameController.playerScripts;
            return all != null && slot < all.Length && all[slot] != null ? all[slot] : null;
        }

        private static void Tick()
        {
            if (LoadingScreen.loading) { _state = null; _hadState = false; return; }
            if (Following) Follow();
            if (RunOver) ShowSummary();
            if (!NetManager.SessionActive || GameController.ghosts == null) return;

            // Of wizards who got up another way (next to a shop's potion, for a duel) or were removed.
            foreach (GameObject item in GameController.ghosts)
            {
                Ghost? ghost = item != null ? item.GetComponent<Ghost>() : null;
                if (ghost != null && (ghost.parentPlayer == null || !ghost.parentPlayer.IsDead)) Remove(ghost);
            }

            // The button above a head is only for the player it belongs to.
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
            {
                if (slot == InputCapture.LocalSlot) continue;
                Player? wizard = WizardOf(slot);
                if (wizard != null && wizard.IsDead) Hide(wizard.overheadPrompt);
                Hide(GhostOf(slot)?.overheadPrompt);
            }
            ShowHint();
        }

        private static void Hide(OverheadPrompt? prompt)
        {
            if (prompt != null && prompt.gameObject.activeSelf) prompt.HidePrompt(string.Empty);
        }

        // The ghost does the rest itself in its next Update.
        private static void Remove(Ghost ghost) =>
            AccessTools.Field(typeof(Ghost), "queueDestroyGhost").SetValue(ghost, true);

        private static void ShowHint()
        {
            if (_hintShown || GhostOf(InputCapture.LocalSlot) == null) return;
            int living = 0;
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
            {
                Player? wizard = WizardOf(slot);
                if (wizard != null && !wizard.IsDead) living++;
            }
            if (living == 0) return; // everybody fell at once
            _hintShown = true;
            string button = living > 1 ? InteractName() : "";
            _hint = "Collect souls to come back" + (button.Length > 0 ? $".\nPress {button} to follow another player" : "");
            GameUI.BroadcastNoticeMessage(_hint, HintSec);
        }

        // As on the player's keyboard or gamepad; the game itself only has pictures of the buttons. Its
        // options change keys and mouse buttons only, so a gamepad's button is always the same.
        internal static string InteractName()
        {
            if (UsesKeyboard())
                return KeyName(GameDataManager.gameSettings.inputSettings.GetKeyStr("Interact"));
            return GameUI.switchGamepad ? "Y" : GameUI.psGamepad ? "Square" : "X";
        }

        // Somebody who watches a round of versus without a wizard of their own has no device yet.
        private static bool UsesKeyboard()
        {
            Player? own = WizardOf(InputCapture.LocalSlot);
            return own != null ? own.inputDevice.inputScheme == ChaosInputDevice.InputScheme.Keyboard : !InputInjector.LastUsedIsGamepad;
        }

        // From Unity's name of a key ("Alpha1", "LeftShift"); empty if no key is set.
        private static string KeyName(string key)
        {
            switch (key)
            {
                case "None": return "";
                case "Mouse0": return "the left mouse button";
                case "Mouse1": return "the right mouse button";
                case "Mouse2": return "the middle mouse button";
            }
            if (key.StartsWith("Alpha")) return key.Substring("Alpha".Length);
            return Regex.Replace(key, "(?<=[a-z])(?=[A-Z0-9])", " ");
        }

        // As DeadState does it, but exactly once, and also when the last living wizard did not die
        // but was taken out of the game.
        private static void EndRun()
        {
            RunOver = true;
            _runOverAt = Time.unscaledTime;
            _summaryAt = Time.time + SummaryDelaySec;
            SoundManager.BGMPaused = true;
            GameController.pauseTimer = true;
            if (GameUI.noticeText == _hint) GameUI.noticeText = string.Empty; // no way back any more
            Plugin.Log.LogInfo($"[Fallen] {(Following ? "guest" : "host")}: the run is over");
        }

        private static void ShowSummary()
        {
            if (_summaryShown || Time.time < _summaryAt) return;
            _summaryShown = true;
            GameUI.deathSummary.Activate(-1f);
            if (!Level.isBossRushMode && GameController.loopCount > 0) RunHistoryEntry.Save();
        }

        // -- Host ------------------------------------------------------------------------------

        private static void Lead()
        {
            if (!Leading || LoadingScreen.loading || CameraFocus.IsVersus()) return;
            if (!RunOver && WizardsReady() && GameController.AllPlayersDead()) EndRun();

            float now = Time.unscaledTime;
            if (!NetManager.IsConnected || !_beat.IsDue(now, HowTheyAre())) return;
            FallenState state = Collect();
            if (!state.IsEmpty) _sendUntil = now + FallenBeat.EmptySec;
            if (now >= _sendUntil) return;
            state.Number = _number = Numbers.After(_number);
            NetManager.SendMsg(MsgType.FallenState, state.Serialize());
        }

        // A wizard that is just being spawned has no state yet, and AllPlayersDead does not check.
        private static bool WizardsReady() =>
            GameController.activePlayers != null
            && Array.TrueForAll(GameController.activePlayers, wizard => wizard != null && wizard.fsm != null);

        private static int HowTheyAre()
        {
            int all = 0;
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
            {
                Player? wizard = WizardOf(slot);
                if (wizard != null && wizard.IsDead) all |= FallenBeat.Of(slot, HowIs(wizard, GhostOf(slot)));
            }
            return all;
        }

        private static Fallen HowIs(Player wizard, Ghost? ghost) =>
            ghost != null ? Fallen.Ghost
            : !(bool)DeadField("resAvailable").GetValue(wizard.fsm.currentState) ? Fallen.Lying
            : (bool)DeadField("resQueued").GetValue(wizard.fsm.currentState) ? Fallen.GettingUp : Fallen.HasItem;

        private static FallenState Collect()
        {
            var state = new FallenState { RunOver = RunOver, RunTime = GameController.totalTime, Taken = _taken };
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
            {
                Player? wizard = WizardOf(slot);
                if (wizard == null || !wizard.IsDead) continue;
                Ghost? ghost = GhostOf(slot);
                var fallen = new FallenWizard { Slot = (byte)slot, Watched = FallenState.Nobody, How = HowIs(wizard, ghost) };
                if (ghost != null)
                {
                    fallen.X = ghost.transform.position.x;
                    fallen.Y = ghost.transform.position.y;
                    fallen.Souls = (ushort)ghost.soulCount;
                    fallen.Watched = ghost.otherPlayer != null ? (byte)ghost.otherPlayer.playerID
                        : FallenState.WillFollow(slot, Lives, Departures.IsAway);
                }
                state.Wizards.Add(fallen);
            }

            PickupItem[] pool = SoulPool();
            for (int i = 0; i < pool.Length && i <= byte.MaxValue && state.Souls.Count < FallenState.MaxSouls; i++)
                if (pool[i] != null && pool[i].gameObject.activeSelf)
                    state.Souls.Add(new SoulSpot { Number = (byte)i, X = pool[i].transform.position.x, Y = pool[i].transform.position.y });
            return state;
        }

        private static bool Lives(int slot)
        {
            Player? wizard = WizardOf(slot);
            return wizard != null && !wizard.IsDead;
        }

        // The same on every instance, so a soul is known by its place in it.
        private static PickupItem[] SoulPool()
        {
            ItemSpawner spawner = GameController.itemSpawner;
            if (spawner == null || !spawner.itemPoolDict.TryGetValue(ItemSpawner.PoolType.SoulPowerup, out var entry)
                || entry.itemArray == null) return new PickupItem[0];
            return entry.itemArray;
        }

        // The next living wizard after the one the ghost follows; those whose player is away only
        // if there is no other.
        private static Player? NextLiving(Ghost ghost)
        {
            int from = ghost.otherPlayer != null ? ghost.otherPlayer.playerID : 0;
            Player? away = null;
            for (int step = 1; step <= NetManager.MaxSlots; step++)
            {
                int slot = (from + step) % NetManager.MaxSlots;
                Player? wizard = WizardOf(slot);
                if (wizard == null || wizard.IsDead) continue;
                if (slot == 0 || NetManager.IsSlotConnected(slot)) return wizard;
                if (away == null) away = wizard;
            }
            return away;
        }

        // -- Guest -----------------------------------------------------------------------------

        private static void OnState(int senderSlot, byte[] data)
        {
            var state = FallenState.Deserialize(data);
            if (!_order.IsNewer(data)) return;
            _state = state;
            _stateIsNew = true;
        }

        private static void Follow()
        {
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
            {
                Player? wizard = WizardOf(slot);
                bool dead = wizard != null && wizard.IsDead;
                if (_wasDead[slot] && !dead)
                {
                    if (wizard != null) ShowReturn(wizard, _how[slot]);
                    _how[slot] = Fallen.Lying;
                }
                _wasDead[slot] = dead;
            }

            if (_state == null || CameraFocus.IsVersus()
                || GameController.activePlayers == null || GameController.activePlayers.Length == 0) return;
            if (_state.RunOver && !RunOver)
            {
                GameController.totalTime = _state.RunTime;
                EndRun();
            }

            Ghost? collector = null;
            int collected = 0; // since the last message
            foreach (FallenWizard fallen in _state.Wizards)
            {
                Player? wizard = WizardOf(fallen.Slot);
                if (wizard == null || !wizard.IsDead) continue; // PlayerState is not there yet
                ShowItem(wizard, fallen.How);
                _how[fallen.Slot] = fallen.How;
                Ghost? ghost = GhostOf(fallen.Slot);
                if (fallen.How != Fallen.Ghost)
                {
                    if (ghost != null) Remove(ghost);
                    continue;
                }
                if (ghost == null) ghost = CreateGhost(wizard, fallen);
                ghost.otherPlayer = WizardOf(fallen.Watched);
                if (fallen.Souls > ghost.soulCount)
                {
                    collector = ghost;
                    collected += fallen.Souls - ghost.soulCount;
                    ShowCollected(ghost);
                }
                ghost.soulCount = fallen.Souls;
                CatchUp(ghost, new Vector2(fallen.X, fallen.Y), fallen.Slot == InputCapture.LocalSlot);
            }
            PlaceSouls(collector, collected);
            if (_stateIsNew) _taken = _state.Taken;
            _stateIsNew = false;
            _hadState = true;
        }

        private static Ghost CreateGhost(Player wizard, FallenWizard fallen)
        {
            var item = (GameObject)UnityEngine.Object.Instantiate(ChaosBundle.Get(GhostPrefab),
                new Vector3(fallen.X, fallen.Y, wizard.transform.position.z), Quaternion.identity);
            var ghost = item.GetComponent<Ghost>();
            ghost.parentPlayer = wizard;
            ghost.inputDevice = wizard.inputDevice;
            ghost.soulCount = fallen.Souls;
            Plugin.Log.LogInfo($"[Fallen] Ghost of slot {fallen.Slot}, follows slot {fallen.Watched}, needs {ghost.soulRequired} souls");
            return ghost;
        }

        private static void CatchUp(Ghost ghost, Vector2 target, bool own)
        {
            Vector2 at = ghost.transform.position;
            float distance = Vector2.Distance(at, target);
            if (own && distance <= OwnGhostSlack) return;
            MoveTo(ghost.transform, distance > GhostJump ? target : Vector2.Lerp(at, target, CatchUpPerSec * Time.deltaTime));
        }

        private static void MoveTo(Transform item, Vector2 to)
        {
            var body = item.GetComponent<Rigidbody2D>();
            if (body != null) body.position = to;
            item.position = new Vector3(to.x, to.y, item.position.z);
        }

        // Which item, if any, is the host's to say; DeadState then shows the button.
        private static void ShowItem(Player wizard, Fallen how)
        {
            object state = wizard.fsm.currentState;
            bool available = how == Fallen.HasItem || how == Fallen.GettingUp;
            if (!available && (bool)DeadField("resAvailable").GetValue(state)) Hide(wizard.overheadPrompt);
            DeadField("resAvailable").SetValue(state, available);
            if (how != Fallen.GettingUp || _how[wizard.playerID] == Fallen.GettingUp) return;
            _getsUpWith[wizard.playerID] = wizard.inventory.GetResurrectItem()?.ID;

            if ((bool)DeadField("resQueued").GetValue(state)) return; // the own player pressed the button here
            DeadField("resQueued").SetValue(state, true);
            Hide(wizard.overheadPrompt);
            wizard.anim.Play("GetUp", 0, 0f);
            FriendSounds.Play("Resurrect", wizard);
        }

        // By an item, by souls or by a shop's potion: the game brings the wizard through a portal. The duel after a boss shows its own, and moves nobody by a teleport.
        // By souls or a potion the portal belongs to the teleport. If the game finds that it cannot teleport, it only puts the wizard onto the friend, and nothing is seen: the second of
        // two wizards that came back 17 ms apart after the earth boss (playthrough-earth 2026-12-30_17-08-13, 327.9 s). The guests showed none for the first one either, because
        // the duel's last phase, Exit, comes without a duel too. So the host's count of teleports decides, which comes with the state in which it stands again.
#if DEBUG
        internal static int Returns, ReturnPortals; // wizards that came back here, and portals shown for them; read by boss-duel-3p
#endif

        private static void ShowReturn(Player wizard, Fallen how)
        {
#if DEBUG
            Returns++;
#endif
            if (how == Fallen.GettingUp) UseUpItem(wizard);
            // Who gets up with an item while nobody else stands does so where it lies (ResurrectItem.TeleportToOtherPlayer).
            bool stays = how == Fallen.GettingUp && !AnotherStood(wizard.playerID);
            bool teleported = how == Fallen.GettingUp || WizardMoves.CameByTeleport(wizard.playerID);
            if (how != Fallen.Lying && !stays && teleported && !CameraFocus.IsVersus())
            {
#if DEBUG
                ReturnPortals++;
#endif
                Player.SpawnAllyPortal(wizard.transform.position, 1f, true);
            }
        }

        // Of two who get up in the same message the first does not count for itself, but for the second.
        private static bool AnotherStood(int slot)
        {
            for (int other = 0; other < NetManager.MaxSlots; other++)
            {
                Player? wizard = other != slot ? WizardOf(other) : null;
                if (wizard != null && !wizard.IsDead && !_wasDead[other]) return true;
            }
            return false;
        }

        // ResurrectItem.ResurrectPlayer without the part the host has done.
        private static void UseUpItem(Player wizard)
        {
            // Only the one with which it began to get up. The host's list of relics can be here before the wizard stands, and has then taken the ring: asked now, the game
            // names the next one, and the arcana of a friend were given up as well (spectate-2p 2026-12-29_18-43-27).
            string? id = _getsUpWith[wizard.playerID];
            _getsUpWith[wizard.playerID] = null;
            if (id == null || !wizard.inventory.itemDict.TryGetValue(id, out Item its) || !(its is ResurrectItem item) || !item.IsAvailable) return;
            if (item is PotionPack) AccessTools.Field(typeof(PotionPack), "resurrectUsed").SetValue(item, true);
            item.HandleReset();
        }

        private static void ShowCollected(Ghost ghost)
        {
            FriendSounds.Play("Powerup", ghost);
            var prefab = (GameObject)AccessTools.PropertyGetter(typeof(SoulPowerup), "SoulEffectPrefab").Invoke(null, null);
            var effect = (GameObject)UnityEngine.Object.Instantiate(prefab, ghost.transform.position, Quaternion.identity);
            effect.transform.SetParent(ghost.transform);
        }

        private static void PlaceSouls(Ghost? collector, int collected)
        {
            PickupItem[] pool = SoulPool();
            bool dropped = false;
            foreach (SoulSpot spot in _state!.Souls)
            {
                if (spot.Number >= pool.Length || pool[spot.Number] == null) continue;
                PickupItem soul = pool[spot.Number];
                var target = new Vector2(spot.X, spot.Y);
                if (soul.gameObject.activeSelf)
                {
                    MoveTo(soul.transform, Vector2.Lerp(soul.transform.position, target, CatchUpPerSec * Time.deltaTime));
                    continue;
                }
                Appear(soul, target);
                dropped = true;
            }
            if (!_stateIsNew)
            {
                ShowDropped(dropped);
                return;
            }

            int vanished = 0;
            for (int i = 0; i < pool.Length; i++)
            {
                if (pool[i] == null || !pool[i].gameObject.activeSelf || Lists(i)) continue;
                Vanish(pool[i], collector != null);
                vanished++;
            }
            collected = FallenState.NeverLay(_taken, _state.Taken, collected, vanished);
            // Dropped onto a ghost and collected between two messages: it was never here. Its effects are
            // those of a soul that appears and vanishes.
            for (int i = 0; i < pool.Length && collected > 0; i++)
            {
                if (pool[i] == null || pool[i].gameObject.activeSelf) continue;
                Appear(pool[i], collector!.transform.position);
                Vanish(pool[i], true);
                collected--;
                dropped = true;
            }
            ShowDropped(dropped);
        }

        // The rest of LootManager.DropSoul, which only the host runs (FloorLootSync.NotOnGuest): the ghost notices it. Not for souls that lay
        // there before this guest came.
        private static void ShowDropped(bool dropped)
        {
            Ghost ghost = Ghost.currentGhost;
            if (dropped && _hadState && ghost != null && ghost.emoteEmitter != null)
                ghost.emoteEmitter.Emit((EmoteType)2, null, null, ParticleEffectOverrides.LayerOverlayDoodad, null, 0f, null, ghost.emoteTrans);
        }

        private static void Appear(PickupItem soul, Vector2 at)
        {
            soul.Reset();
            soul.transform.position = at;
            soul.useLifeTime = false;
            soul.finishedMoving = true; // the host moves it
            soul.Activate(false);
        }

        private static void Vanish(PickupItem soul, bool collected)
        {
            AccessTools.Field(typeof(SoulPowerup), "pickedUp").SetValue(soul, collected);
            soul.Disable();
        }

        private static bool Lists(int number)
        {
            foreach (SoulSpot spot in _state!.Souls)
                if (spot.Number == number) return true;
            return false;
        }

        // -- Patches ---------------------------------------------------------------------------

        // A guest gets its ghosts from the host. The end of the run is decided in Lead.
        private static void DeathPrefix(Player ___parent, out bool __state)
        {
            __state = ___parent.spawnGhostOnDeath;
            if (Following) ___parent.spawnGhostOnDeath = false;
        }

        private static void DeathFinalizer(Player ___parent, ref bool ___deathSummaryQueued, bool __state)
        {
            ___parent.spawnGhostOnDeath = __state;
            if (Leading || Following) ___deathSummaryQueued = false;
        }

        // After the button was pressed all that is left is getting up, and that is for the host.
        private static bool ResurrectPrefix(bool ___resQueued) => !(Following && ___resQueued);

        private static bool AllDeadPrefix(ref bool __result)
        {
            if (!RunOver && (!Following || CameraFocus.IsVersus())) return true;
            __result = RunOver;
            return false;
        }

        // True sends the ghost away for good, so it is only true once the run is over.
        private static bool WatchedDeadPrefix(Ghost __instance, ref bool __result)
        {
            if (!Leading && !Following) return true;
            __result = Leading && RunOver;
            if (Leading && (__instance.otherPlayer == null || __instance.otherPlayer.IsDead
                            || Departures.IsAway(__instance.otherPlayer.playerID)))
            {
                // Without a living one somebody lies there with an item: wait where we are.
                Player? next = NextLiving(__instance);
                if (next != null) __instance.otherPlayer = next;
                else if (__instance.otherPlayer == null) __instance.otherPlayer = __instance.parentPlayer;
            }
            return false;
        }

        private static void GhostPostfix(Ghost __instance)
        {
            if (!Leading || __instance.parentPlayer == null || !__instance.inputDevice.GetButtonDown("Interact")) return;
            Player? next = NextLiving(__instance);
            if (next == null || next == __instance.otherPlayer) return;
            __instance.otherPlayer = next;
            Plugin.Log.LogInfo($"[Fallen] Ghost of slot {__instance.parentPlayer.playerID} now follows slot {next.playerID}");
        }

        // On a guest the button only asks the host. The ghost stays until the wizard is up.
        private static bool MoveOnPrefix(Ghost ___parent)
        {
            if (!Following) return true;
            ___parent.fsm.ChangeState("Idle", false);
            return false;
        }

        // The engine tells of every ghost that touches it in this step, also after the first has taken it.
        private static void SoulTouchedPostfix(SoulPowerup __instance, bool __state)
        {
            if (__state && NetManager.IsConnected && !__instance.gameObject.activeSelf) _taken++;
        }

        private static bool SoulTouchedPrefix(SoulPowerup __instance, Collider2D __0, out bool __state)
        {
            __state = Leading && __instance.gameObject.activeSelf;
            if (Following) return false;
            if (!Leading || !__0.CompareTag("Ghost") || __0.transform.parent == null || !(__0.transform.parent.GetComponent<Ghost>() is Ghost ghost)) return true;
            return !FallenState.LeavesSouls(ghost.soulCount, ghost.soulRequired, LackOfOthers(ghost));
        }

        private static IEnumerable<int> LackOfOthers(Ghost ghost)
        {
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
                if (GhostOf(slot) is Ghost other && other != ghost) yield return other.soulRequired - other.soulCount;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
#if DEBUG
using WolMultiplayer.AutoTest;
#endif
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    [ModFeature]
    [HarmonyPatch(typeof(ChaosInputDevice))]
    internal static class InputInjector
    {
        // Client mode: INPUT-DRIVEN local simulation with authoritative correction.
        // The client's OWN slot's player simulates fully from live local input;
        // every OTHER slot's device is driven by that slot's relayed input stream.
        // Animations, dashes, skill casts and their VFX emerge from the game's own
        // code; the host's 60Hz PlayerState stream corrects position/HP/death on top.
        // The host relays the other guests' button edges too, without Interact and Confirm
        // (InputState.SerializeForPuppets).
        //   - Interact is the only WORLD action (host-exclusive): relayed to the host
        //     to execute exactly once, and answered locally on the client only when
        //     its OWN player owns the interaction context (NPC flow or UI focus).
        //   - Confirm is a PER-PLAYER action (verified: only menu-select,
        //     dialogue-advance and self-revive read it), answered locally for the
        //     own slot like any other per-player action.

        // Where a device's queries come from. Routing key = device.playerID (the
        // game/network slot), NOT rewiredPlayer.id — puppet devices may share a
        // backing Rewired player, so rewired ids cannot distinguish slots 2/3.
        private enum Source { Original, Remote, Local }
        private static Source SourceOf(ChaosInputDevice dev, out int slot)
        {
            slot = dev.playerID;
#if DEBUG
            // Scripted-input routing: while a test scenario feeds scripted
            // bytes, the OWNING instance's device answers from the script
            // timeline instead of hardware/vanilla — host slot 0 (classified
            // Original below, whose prefixes all `return true`) and the
            // client's own Welcome-granted slot. FlushAndSend only sends, so
            // without this no wizard would move under script.
            if (InputCapture.ScriptedOwns(slot))
            {
                CoverageProbe.Hit("F1.inject.sourceof-scripted");
                return Source.Local;
            }
#endif
            // While we host, a guest's wizard never reads our own keyboard, also when its player or
            // the whole session is gone: RemoteInputs is empty then and it stands still.
            if (NetManager.HostsSession && slot > 0 && slot < NetManager.MaxSlots) return Source.Remote;
            // The game gives its first player only the device it joined with. The host's other devices would
            // move its wizard on the other screens (InputCapture hears them all) but not here.
            if (NetManager.HostsSession && IsOwn(dev)) return Source.Local;
            if (!NetManager.IsConnected) return Source.Original;
            if (NetManager.IsHost || slot < 0 || slot >= NetManager.MaxSlots) return Source.Original;
            return slot == NetManager.OwnSlot ? Source.Local : Source.Remote;
        }

        // While the own pause menu is open the world goes on, and the own wizard with it, but every key belongs to the menu: the wizard feels none, as its copies
        // on the other screens, which are sent none (InputCapture.OwnPlayerInMenu). Only in its own updates: the menu asks the same device.
        // The ghost of the own wizard has its own updates, and so have what waits for a second press to set an arcana off and the relic that counts dashes: a button
        // of the menu made the ghost show an emote on this screen alone (moments-random 2026-12-29_00-15-02, 314.6 s). tools/PatchCheck/Pressing.cs finds all that ask.
        private static bool _behindMenu;
        private static bool _letsGo; // a wizard lets go of what it charges. Not a ghost: with enough souls it stands up when Confirm is let go

        private static readonly Type[] WaitForAPress =
            { typeof(Player.ShootBoltClaymore), typeof(Player.ShootGravityVortex), typeof(Player.UseVinePullProjectile), typeof(Player.UseChaosSwordSummon), typeof(Player.ChargeState) };
        private static readonly Dictionary<Type, KeyValuePair<FieldInfo, FieldInfo>> StateOf = new Dictionary<Type, KeyValuePair<FieldInfo, FieldInfo>>(); // of a wait: its state, and whose that is

        private static void OnSessionEnd() => _behindMenu = _letsGo = false;

        // Host: also with nobody connected, when only its own pause holds the world.
        private static bool OwnMenuIsOpen => (NetManager.IsConnected || NetManager.IsHost) && GameUI.pauseMenu != null && GameUI.pauseMenu.paused || PauseSync.HostHolds;

        private static void PatchOthersThatAsk(Harmony h)
        {
            void Behind(MethodBase asks, string prefix) =>
                h.Patch(asks, prefix: new HarmonyMethod(typeof(InputInjector), prefix), finalizer: new HarmonyMethod(typeof(InputInjector), nameof(MenuAsBefore)));
            Behind(AccessTools.DeclaredMethod(typeof(Ghost), "Update"), nameof(GhostBehindMenu));
            Behind(AccessTools.DeclaredMethod(typeof(Ghost), "FixedUpdate"), nameof(GhostBehindMenu));
            Behind(AccessTools.DeclaredMethod(typeof(JustFrameDashListener), "Update"), nameof(DashesBehindMenu));
            foreach (var state in WaitForAPress)
            {
                string named = state == typeof(Player.ChargeState) ? "<ChargeOn>" : "<HandleDetonation>";
                var wait = AccessTools.FirstInner(state, t => t.Name.StartsWith(named, StringComparison.Ordinal));
                StateOf[wait] = new KeyValuePair<FieldInfo, FieldInfo>(AccessTools.Field(wait, "$this"), AccessTools.Field(state, "parent"));
                Behind(AccessTools.DeclaredMethod(wait, "MoveNext"), nameof(WaitBehindMenu));
            }
        }

        // The first step of a wait runs in its wizard's own update, so afterwards it is as it was, not off.
        private static void GhostBehindMenu(Ghost __instance, out KeyValuePair<bool, bool> __state)
        {
            __state = new KeyValuePair<bool, bool>(_behindMenu, _letsGo);
            if (!OwnMenuIsOpen || __instance.inputDevice == null || !IsOwn(__instance.inputDevice)) return;
            _behindMenu = true;
            _letsGo = false;
        }

        private static void DashesBehindMenu(Player ___player, out KeyValuePair<bool, bool> __state)
        {
            __state = new KeyValuePair<bool, bool>(_behindMenu, _letsGo);
            if (OwnMenuIsOpen && ___player != null && ___player == OwnWizard()) _behindMenu = _letsGo = true;
        }

        private static void WaitBehindMenu(object __instance, out KeyValuePair<bool, bool> __state)
        {
            __state = new KeyValuePair<bool, bool>(_behindMenu, _letsGo);
            if (!OwnMenuIsOpen || !StateOf.TryGetValue(__instance.GetType(), out var of)) return;
            if (of.Value.GetValue(of.Key.GetValue(__instance)) is Player caster && caster == OwnWizard()) _behindMenu = _letsGo = true;
        }

        private static void MenuAsBefore(KeyValuePair<bool, bool> __state)
        {
            _behindMenu = __state.Key;
            _letsGo = __state.Value;
        }

        private static bool BehindMenu(ChaosInputDevice device, out int slot)
        {
            slot = device.playerID;
            return _behindMenu;
        }

        // The wizard's own device, not one that a join panel holds.
        private static bool IsOwn(ChaosInputDevice device)
        {
            var own = OwnWizard();
            return own != null && own.inputDevice == device;
        }

        // Interact is the sole host-exclusive world action.
        private static bool IsWorldAction(string buttonName) =>
            buttonName == "Interact";

        // Client answers a world action locally only for ITS OWN slot's device,
        // and only to code that runs for this player alone: its NPC flow, its platinum
        // purchase, its menus and dialogues (LocalNpcScope). Things in the world never get it,
        // also not while a menu is open: the host does not hear of that press, so it would call
        // a floor's guardian on this screen only. Never under the pause menu either.
        // The host's own wizard acts in the world itself.
        internal static bool AnswerWorldActionLocally(int slot) =>
            NetManager.HostsSession ? slot == 0
                : slot == NetManager.OwnSlot
                    && NpcOwnershipPatch.LocalNpcScope
                    && !(GameUI.pauseMenu != null && GameUI.pauseMenu.paused);

#if DEBUG
        // A scripted guest's Interact is the host's business too, as a player's is. It was answered here: two guests closed an exit on their own screens, were paused by that
        // in the same frame, and the host never heard of the press (both-at-once 2026-12-28_21-33-24). Five tests had taken it away again, each by itself.
        private static bool ScriptIsHeard(string buttonName, int slot) =>
            !IsWorldAction(buttonName) || !NetManager.IsConnected || NetManager.IsHost || AnswerWorldActionLocally(slot);
#endif

        [HarmonyPatch(nameof(ChaosInputDevice.GetButtonDown))]
        [HarmonyPrefix]
        static bool PrefixGetButtonDown(ChaosInputDevice __instance, string buttonName, ref bool __result)
        {
            // The host's own device too, which the game asks directly.
            if (IsWorldAction(buttonName) && VersusWatch.TakesInteract && IsOwn(__instance))
            {
                __result = false;
                return false;
            }
            int slot;
            if (BehindMenu(__instance, out slot))
            {
                __result = slot == NetManager.OwnSlot && OwnActionPrediction.RepeatsDown(buttonName);
                return false;
            }
            var src = SourceOf(__instance, out slot);
            if (src == Source.Original) return true;

#if DEBUG
            if (src == Source.Local && InputCapture.ScriptedActive)
            {
                // Scripted owner: fully synthetic device. A human host's slot-0
                // device would run Original — ALL actions execute locally from
                // its input — so the scripted host must NOT fall through to the
                // generic Local path, whose world-action gating (below) exists
                // for RELAYED clients and would eat Interact/Confirm edges.
                __result = InputCapture.AnyPlayerButtonDown(buttonName) && ScriptIsHeard(buttonName, slot) && !(slot == NetManager.OwnSlot && OwnActionPrediction.Hides(buttonName)) || (slot == NetManager.OwnSlot && OwnActionPrediction.RepeatsDown(buttonName));
                CoverageProbe.Hit("F1.inject.scripted-btn-down");
                return false;
            }
#endif

            if (IsWorldAction(buttonName))
            {
                // F7: a REMOTE slot querying a world action is that player's
                // owner-of-interaction INTENT arriving by relay — answer from
                // its edge stream so host-exclusive interactables (requireInteract
                // relics, chests, doors) react to the client's press. Execution
                // still happens exactly once, here on the hosting instance;
                // owner-gated flows (stores via NpcOwnershipPatch.StoreBuyPrefix,
                // NPC dialogs via UpdatePrefix) suppress foreign execution.
                if (src == Source.Remote)
                {
#if DEBUG
                    WolMultiplayer.AutoTest.CoverageProbe.Hit("F7.inject.remote-world-action");
#endif
                    __result = slot >= 0 && slot < NetManager.MaxSlots
                        && NetManager.RemoteInputs[slot].PressedButtons.Contains(buttonName);
                }
                else
                    __result = src == Source.Local
                        && AnswerWorldActionLocally(slot)
                        && InputCapture.AnyPlayerButtonDown(buttonName);
            }
            else if (src == Source.Remote && SecondPresses.ByWord(out bool counted)) __result = counted;
            else if (src == Source.Remote && GhostEmotes.DanceByWord(buttonName, out bool begins)) __result = begins;
            else if (src == Source.Remote)
                __result = !StepShots.MakesNow(slot) && NetManager.RemoteInputs[slot].PressedButtons.Contains(buttonName) && !WolMultiplayer.HeldCasts.Waits(slot, buttonName) && !GhostEmotes.ComesByWord(buttonName);
            else // Local
                __result = InputCapture.AnyPlayerButtonDown(buttonName) && !OwnActionPrediction.Hides(buttonName) || OwnActionPrediction.RepeatsDown(buttonName);
            return false;
        }

        [HarmonyPatch(nameof(ChaosInputDevice.GetButtonUp))]
        [HarmonyPrefix]
        static bool PrefixGetButtonUp(ChaosInputDevice __instance, string buttonName, ref bool __result)
        {
            int slot;
            if (BehindMenu(__instance, out slot))
            {
                __result = _letsGo;
                return false;
            }
            var src = SourceOf(__instance, out slot);
            if (src == Source.Original) return true;

#if DEBUG
            if (src == Source.Local && InputCapture.ScriptedActive)
            {
                __result = InputCapture.AnyPlayerButtonUp(buttonName) && ScriptIsHeard(buttonName, slot) || (slot == NetManager.OwnSlot && OwnActionPrediction.RepeatsUp(buttonName));
                CoverageProbe.Hit("F1.inject.scripted-btn-up");
                return false;
            }
#endif

            if (IsWorldAction(buttonName))
            {
                if (src == Source.Remote) // F7: relayed intent — see GetButtonDown
                    __result = slot >= 0 && slot < NetManager.MaxSlots
                        && NetManager.RemoteInputs[slot].ReleasedButtons.Contains(buttonName);
                else
                    __result = src == Source.Local
                        && AnswerWorldActionLocally(slot)
                        && InputCapture.AnyPlayerButtonUp(buttonName);
            }
            else if (src == Source.Remote)
                __result = NetManager.RemoteInputs[slot].ReleasedButtons.Contains(buttonName);
            else
                __result = InputCapture.AnyPlayerButtonUp(buttonName) || OwnActionPrediction.RepeatsUp(buttonName);
            return false;
        }

        [HarmonyPatch(nameof(ChaosInputDevice.GetButton))]
        [HarmonyPrefix]
        static bool PrefixGetButton(ChaosInputDevice __instance, string buttonName, ref bool __result)
        {
            int slot;
            if (BehindMenu(__instance, out slot))
            {
                __result = slot == NetManager.OwnSlot && OwnActionPrediction.RepeatsHeld(buttonName);
                return false;
            }
            var src = SourceOf(__instance, out slot);
            if (src == Source.Original) return true;
            if (OwnActionPrediction.HidesSignatureButton(slot))
            {
                __result = false;
                return false;
            }

#if DEBUG
            if (src == Source.Local && InputCapture.ScriptedActive)
            {
                __result = InputCapture.AnyPlayerButton(buttonName) && ScriptIsHeard(buttonName, slot) && !(slot == NetManager.OwnSlot && OwnActionPrediction.Hides(buttonName)) || (slot == NetManager.OwnSlot && OwnActionPrediction.RepeatsHeld(buttonName));
                CoverageProbe.Hit("F1.inject.scripted-btn-held");
                return false;
            }
#endif

            if (IsWorldAction(buttonName))
            {
                if (src == Source.Remote) // F7: relayed intent — see GetButtonDown
                    __result = slot >= 0 && slot < NetManager.MaxSlots
                        && NetManager.RemoteInputs[slot].HeldButtons.Contains(buttonName);
                else
                    __result = src == Source.Local
                        && AnswerWorldActionLocally(slot)
                        && InputCapture.AnyPlayerButton(buttonName);
            }
            else if (src == Source.Remote && StepShots.MakesNow(slot)) __result = false;
            else if (src == Source.Remote && SecondPresses.ByWord(out bool counted)) __result = counted;
            else if (src == Source.Remote && GhostEmotes.DanceByWord(buttonName, out bool goesOn)) __result = goesOn;
            else if (src == Source.Remote)
                __result = NetManager.RemoteInputs[slot].HeldButtons.Contains(buttonName) && !HeldCasts.WasRefused(slot, buttonName) && !PlayerStateSync.RepeatWaits(slot, buttonName) && !WolMultiplayer.HeldCasts.Waits(slot, buttonName)
                    || NetManager.OwesCast(slot, buttonName) || NetManager.TapsSignature(slot, buttonName) || NetManager.RepeatsNow(slot, buttonName) || HeldCasts.StaysDown(slot, buttonName);
            else
                __result = InputCapture.AnyPlayerButton(buttonName) && !OwnActionPrediction.Hides(buttonName) || OwnActionPrediction.RepeatsHeld(buttonName);
            return false;
        }

        [HarmonyPatch(nameof(ChaosInputDevice.GetMoveVector))]
        [HarmonyPrefix]
        static bool PrefixGetMoveVector(ChaosInputDevice __instance, ref Vector2 __result)
        {
            int slot;
            if (BehindMenu(__instance, out slot))
            {
                __result = Vector2.zero;
                return false;
            }
            var src = SourceOf(__instance, out slot);
            if (src == Source.Original) return true;

#if DEBUG
            if (src == Source.Local && InputCapture.ScriptedActive)
            {
                __result = InputCapture.ScriptedMoveVector;
                CoverageProbe.Hit("F1.inject.scripted-move");
                return false;
            }
#endif

            __result = src == Source.Remote
                ? NetManager.MoveOf(slot)
                : InputCapture.AnyPlayerMoveVector();
#if DEBUG
            if (src == Source.Remote && PressFacing.WalksInstead != Vector2.zero && __result != Vector2.zero) __result = PressFacing.WalksInstead;
#endif
            return false;
        }

        [HarmonyPatch(nameof(ChaosInputDevice.GetAimVector))]
        [HarmonyPrefix]
        static bool PrefixGetAimVector(ChaosInputDevice __instance, ref Vector2 __result)
        {
            int slot;
            if (BehindMenu(__instance, out slot))
            {
                __result = InputCapture.LastAim;
                return false;
            }
            var src = SourceOf(__instance, out slot);
            if (src == Source.Original) return true;      // host human / unset devices: vanilla aim
            if (src == Source.Local && slot == NetManager.OwnSlot && OwnActionPrediction.RepeatsAim(out __result)) return false;
#if DEBUG
            if (src == Source.Local && InputCapture.ScriptedActive)
            {
                // Scripted owner: script-fed aim (deterministic). The vanilla
                // body would also deref device.player.attackOriginTrans, which
                // synthetic devices may not have bound — interception keeps the
                // whole scripted run off hardware paths.
                __result = InputCapture.ScriptedAimVector;
                CoverageProbe.Hit("F1.inject.scripted-aim");
                return false;
            }
#endif
            if (src == Source.Local) return true;         // own device: the game's mouse or controller aim

            __result = NetManager.AimOf(slot);
#if DEBUG
            if (PressFacing.MissedAim != Vector2.zero && __result == PressFacing.MissedAim) __result = Vector2.zero;
#endif
            return false;
        }

        // A yes/no question inside a menu (saved loadouts) reads the wizard's own Rewired player, which has
        // no controller in a guest's game: "yes" could not be reached there.
        [HarmonyPatch(nameof(ChaosInputDevice.DirectionWasPressed))]
        [HarmonyPrefix]
        static bool PrefixDirectionWasPressed(ChaosInputDevice __instance, InputDirection __0, ref bool __result)
        {
            var src = SourceOf(__instance, out _);
            if (src == Source.Original) return true;
            __result = src == Source.Local && InputController.GetAnyDeviceDirection(__0, true);
            return false;
        }

        // The game looks for the last used controller among those of the device's Rewired player. A
        // guest's own wizard has none there, and the host's only the one it joined with.
        [HarmonyPatch("HandleInputSchemeSwitch")]
        [HarmonyPrefix]
        static bool PrefixSchemeSwitch(ChaosInputDevice __instance)
        {
            if (NetManager.HostsSession ? !IsOwn(__instance) : !NetManager.IsConnected || __instance.playerID != NetManager.OwnSlot) return true;
            if (!Rewired.ReInput.isReady || ChaosInputDevice.lockControllerInput) return false;
            FollowLastUsed(__instance);
            return false;
        }

        /// <summary>Controller or keyboard and mouse, whichever was used last on this PC.</summary>
        internal static void FollowLastUsed(ChaosInputDevice device)
        {
            var used = Rewired.ReInput.controllers.GetLastActiveController();
            if (used == null) return;
            bool gamepad = IsGamepad(used);
            if (gamepad != (device.inputScheme == ChaosInputDevice.InputScheme.Gamepad))
                device.SetPrimaryController(used);
        }

        internal static bool LastUsedIsGamepad =>
            Rewired.ReInput.isReady && Rewired.ReInput.controllers.GetLastActiveController() is { } used && IsGamepad(used);

        private static bool IsGamepad(Rewired.Controller used) =>
            used.type != Rewired.ControllerType.Keyboard && used.type != Rewired.ControllerType.Mouse;

        // The game never gives the number to a device that joined at the panel, which is the host's own: it stays
        // -1, and whoever asks for it (Interact here, Confirm in RunOverWait) takes the wizard for somebody else's.
        private static void NumberDevice(Player __instance)
        {
            if (__instance.inputDevice != null) __instance.inputDevice.playerID = __instance.playerID;
        }

        // Every button picture on this screen is meant for the player in front of it. The game takes
        // some from the first wizard (summaries) or the winner, which can be somebody else's.
        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(Player), "AssignPlayerID"),
                postfix: new HarmonyMethod(typeof(InputInjector), nameof(NumberDevice)));
            h.Patch(AccessTools.Method(typeof(InputController), "OnControllerDisconnected"),
                postfix: new HarmonyMethod(typeof(InputInjector), nameof(PauseWhenUnplugged)));
            h.Patch(AccessTools.Method(typeof(GameUI), "GetInputSprite"),
                prefix: new HarmonyMethod(typeof(InputInjector), nameof(OwnPictures)));
            foreach (var update in new[] { "Update", "FixedUpdate" })
                h.Patch(AccessTools.DeclaredMethod(typeof(Player), update),
                    prefix: new HarmonyMethod(typeof(InputInjector), nameof(UseTheirOptions)),
                    finalizer: new HarmonyMethod(typeof(InputInjector), nameof(RestoreOptions)));
            PatchOthersThatAsk(h);
        }

        // The game opens the pause menu when the controller in use is unplugged. It knows only the devices of
        // its own two players, and a guest's wizard has another one.
        private static void PauseWhenUnplugged(Rewired.ControllerStatusChangedEventArgs __0)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || GameUI.pauseMenu == null || GameUI.pauseMenu.paused) return;
            var used = OwnWizard()?.inputDevice?.primaryController;
            if (used != null && used.type == __0.controllerType && used.id == __0.controllerId) GameController.pauseQueued = true;
        }

        private static Player? OwnWizard()
        {
            var wizards = GameController.playerScripts;
            int slot = InputCapture.LocalSlot;
            return wizards != null && slot < wizards.Length ? wizards[slot] : null;
        }

        private static void OwnPictures(ref ChaosInputDevice.InputScheme __0)
        {
            if (!NetManager.IsConnected) return;
            var own = OwnWizard();
            if (own != null && own.inputDevice != null) __0 = own.inputDevice.inputScheme;
        }

        // The game keeps Mouse Aim, Mouse Dash and the aim lock once for the whole PC. A remote
        // wizard runs with those of its own player, or it would dash and step differently here.
        private static void UseTheirOptions(Player __instance, out AimOptions? __state)
        {
            __state = null;
            _behindMenu = _letsGo = OwnMenuIsOpen && __instance == OwnWizard();
            var device = __instance.inputDevice;
            if (device == null || SourceOf(device, out int slot) != Source.Remote) return;
            __state = OptionsOf(device);
            SetOptions(device, NetManager.RemoteInputs[slot].Options);
        }

        private static void RestoreOptions(Player __instance, AimOptions? __state)
        {
            _behindMenu = _letsGo = false;
            if (__state.HasValue) SetOptions(__instance.inputDevice, __state.Value);
        }

        internal static AimOptions OptionsOf(ChaosInputDevice device) =>
            (device.inputScheme == ChaosInputDevice.InputScheme.Gamepad ? AimOptions.Gamepad : 0)
            | (ChaosInputDevice.allowMouseAim ? AimOptions.MouseAim : 0)
            | (ChaosInputDevice.allowMouseDash ? AimOptions.MouseDash : 0)
            | (ChaosInputDevice.lockControllerAim ? AimOptions.LockAim : 0);

        private static void SetOptions(ChaosInputDevice device, AimOptions options)
        {
            device.inputScheme = (options & AimOptions.Gamepad) != 0
                ? ChaosInputDevice.InputScheme.Gamepad : ChaosInputDevice.InputScheme.Keyboard;
            ChaosInputDevice.allowMouseAim = (options & AimOptions.MouseAim) != 0;
            ChaosInputDevice.allowMouseDash = (options & AimOptions.MouseDash) != 0;
            ChaosInputDevice.lockControllerAim = (options & AimOptions.LockAim) != 0;
        }

        // With Mouse Aim, melee steps and leaps stay on the spot when the pointer is close.
        [HarmonyPatch("GetMouseDist", MethodType.Getter)]
        [HarmonyPrefix]
        static bool PrefixMouseDist(ChaosInputDevice __instance, ref float __result)
        {
            var source = SourceOf(__instance, out int slot);
            if (source == Source.Local && slot == NetManager.OwnSlot && OwnActionPrediction.RepeatsPointer(out byte near))
            {
                __result = PointerNear.Distance(near);
                return false;
            }
#if DEBUG
            if (InputCapture.ScriptedOwns(slot))
            {
                __result = InputCapture.ScriptedPointer;
                return false;
            }
#endif
            if (source != Source.Remote) return true;
            __result = NetManager.PointerOf(slot);
            return false;
        }

        [HarmonyPatch("GetSqMouseDist", MethodType.Getter)]
        [HarmonyPrefix]
        static bool PrefixSqMouseDist(ChaosInputDevice __instance, ref float __result)
        {
            if (PrefixMouseDist(__instance, ref __result)) return true;
            __result *= __result;
            return false;
        }
    }
}

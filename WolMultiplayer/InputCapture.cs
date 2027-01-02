using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;
#if DEBUG
using WolMultiplayer.AutoTest;
#endif

namespace WolMultiplayer
{
    /// <summary>
    /// Captures the LOCAL player's input each frame and relays it to the peer.
    /// Host and guests do the same explicit poll from LateUpdate. Postfixes on the
    /// game's own queries would miss the edges its state machine doesn't poll.
    /// </summary>
    internal static class InputCapture
    {
        // This frame's input, rebuilt from scratch by every capture.
        private static readonly InputState frameState = new InputState();

        // Not one per rendered frame (500-1000+/s). Move/aim/held are sampled
        // state and only need a steady rate; button edges are sent the frame they happen.
        private const float SendIntervalSec = 1f / 60f;
        private static float _nextSendAt;
        private static bool _sentStill = true;
        private static ulong _sentShot;
        private static ulong _sentHand;
        private static RunOut _sentRan;
        private static Vector2 _sentAim;
        private static float _sentAt;
#if DEBUG
        /// <summary>For step-ways: seconds until the next input is due anyway.</summary>
        internal static float SlotInSec => _nextSendAt - Time.unscaledTime;
        /// <summary>For step-ways: pictures in which the aim that steers own booms had turned and did not go out, and for how long at most.</summary>
        internal static int TurnsUnsaid;
        internal static float TurnWaitedSec;
        private static float _turnedAt = -1f;
#endif

        // ── SCRIPTED INPUT (AutoTest only) ────────────────────────────────────
        // When a test scenario sets this provider, capture reads FROM IT instead
        // of hardware. The returned state still flows through FlushAndSend ->
        // SendInput -> remote injection -> simulation -> authoritative correction:
        // the IDENTICAL pipeline human input travels. This is what makes gameplay-
        // tier scenarios "real players": same bytes, same paths, no shortcuts.
        // Compiled out of Release entirely (#if DEBUG) — never set outside
        // DEBUG AutoTest code.
#if DEBUG
        internal static System.Func<InputState>? ScriptedInputProvider;

        // Latest provider output; consumed by BOTH legs each frame — the relay
        // (FlushAndSend -> SendInput) and the local simulation (InputInjector's
        // scripted-owning branches read the same cache via the helpers below),
        // so a wizard never diverges between what THIS instance simulates and
        // what the peer is told.
        private static InputState _scripted = new InputState();
        private static bool _scriptedActive;
        private static bool _scriptedFaulted;

        // AutoTestRunner subscribes at construction; a provider throw must FAIL
        // "scripted-input" and quit cleanly, never wedge the process.
        internal static System.Action<string>? ScriptedFaultListener;

        // Asked at the very end of a frame, for the next one: so a scripted press takes the way of a key. The wizard meets it first, and at the end of
        // that frame it is sent with what it did. Until package BOTH5 it was sent first, and the mod had to guess what its wizard would do with it: with
        // a signature in the air, a dash out of a cast and the aim the guess was wrong, and what failed then was the test. A null provider deactivates.
        internal static void PollScriptedProvider()
        {
            if (ScriptedInputProvider == null)
            {
                _scriptedActive = false;
                return;
            }
            if (_scriptedFaulted) { _scriptedActive = false; return; }
            try
            {
                InputState? s = ScriptedInputProvider();
                if (s == null) throw new System.InvalidOperationException("provider returned null state");
                _scripted = s;
                _scriptedActive = true;
                CoverageProbe.Hit("F1.capture.provider-poll");
            }
            catch (System.Exception e)
            {
                _scriptedActive = false;
                CoverageProbe.Hit("F1.capture.provider-fault");
                if (!_scriptedFaulted)
                {
                    _scriptedFaulted = true;
                    Plugin.Log.LogError($"[AUTOTEST] scripted input provider threw: {e}");
                    ScriptedFaultListener?.Invoke($"provider threw: {e.Message}");
                }
            }
        }

        // True when this instance's OWN device(s) must answer from the script:
        // host slot 0 or (client) the slot granted by the Welcome handshake.
        internal static bool ScriptedActive => _scriptedActive;

        /// <summary>The script plays the first wizard without a session too (memory-growth-alone).</summary>
        internal static bool ScriptedAlone;

        // Only InputInjector asks: whatever else the mod does with a scripted press it does with a real one (tools/PatchCheck, Scripted.cs).
        internal static bool ScriptedOwns(int slot) =>
            _scriptedActive &&
            (NetManager.IsHost || ScriptedAlone && !NetManager.IsConnected ? slot == 0 : slot == NetManager.OwnSlot && NetManager.OwnSlot >= 0);

        internal static bool ScriptedButtonDown(string action) => _scripted.PressedButtons.Contains(action);
        internal static bool ScriptedButtonUp(string action) => _scripted.ReleasedButtons.Contains(action);
        internal static bool ScriptedHeld(string action) => _scripted.HeldButtons.Contains(action);
        internal static Vector2 ScriptedMoveVector => _scripted.MoveVector;
        internal static Vector2 ScriptedAimVector => _scripted.AimVector;

        /// <summary>How far the pointer is from the wizard. Far, if the script does not say. Never the pointer of who works at this PC: within about
        /// 2.2 units a leap stays on the spot and a blow makes no step (swing-turn 2026-12-28_09-45-27: 18 casts of Earth Jump, none left the spot).</summary>
        internal static float ScriptedPointer => _scripted.MouseDistance > 0f ? _scripted.MouseDistance : PointerFar;
        private const float PointerFar = 7.5f; // InputState carries just under 8

        // Test/diagnostic seam for scenarios (CoopMoveSmoke sets it via runner).
        internal static void SetScriptedProvider(System.Func<InputState>? provider)
        {
            ScriptedInputProvider = provider;
            if (provider == null) _scriptedActive = false;
        }
#endif

        // Gameplay actions relayed to the host (they drive the authoritative sim).
        // assignedSkills is a 6-slot array → actions Skill0..Skill5 (basic, dash,
        // arcana, signature all live here). Everything else (Menu, Cancel, EquipMenu)
        // is UI: answered locally, never relayed.
        internal static readonly string[] GameplayActions =
        {
            "Skill0", "Skill1", "Skill2", "Skill3", "Skill4", "Skill5",
            "Interact", "Confirm"
        };

        // ── Any-device reads over all three Rewired players (Player0/Player1/Sys) ──
        // Same pattern as InputController.GetAnyDeviceButton. This is the LOCAL
        // player's real input on both sides: on the host P1's controller is on
        // Player0; on the client the human's input is on SysPlayer. The remote
        // player (P2 on host) is injected into a ChaosInputDevice, NOT a Rewired
        // player, so it is never seen here. Works regardless of claim state and,
        // crucially, regardless of whether the game's FSM polled the button this
        // frame.
        internal static bool AnyPlayerButtonDown(string action)
        {
#if DEBUG
            // Scripted-active instances read the script instead of hardware (RawDown),
            // and what a menu has used is spent for the wizard as with a key.
            if (_scriptedActive) CoverageProbe.Hit("F1.capture.any-down-scripted");
#endif
            if (action == "Interact") LookForThing(); // before the thing hears the press and is gone
            if (action == "Interact" && VersusWatch.TakesInteract) return false;
            return !IsSpent(action) && !PauseMenuTakes(action) && RawDown(action);
        }

        internal static bool AnyPlayerButtonUp(string action)
        {
#if DEBUG
            if (_scriptedActive) CoverageProbe.Hit("F1.capture.any-up-scripted");
#endif
            return !IsSpent(action) && RawUp(action);
        }

        internal static bool AnyPlayerButton(string action)
        {
#if DEBUG
            if (_scriptedActive) CoverageProbe.Hit("F1.capture.any-held-scripted");
#endif
            if (action == "Interact" && VersusWatch.TakesInteract) return false;
            return !IsSpent(action) && RawHeld(action);
        }

        /// <summary>The press with which a fallen player goes on to the next one. No wizard hears of it, here or on the host. Not behind a menu.</summary>
        internal static bool InteractForWatching => !PauseMenuTakes("Interact") && !MenuHasInput() && RawDown("Interact");

        private static bool RawDown(string action)
        {
#if DEBUG
            if (_scriptedActive) return ScriptedButtonDown(action);
#endif
            if (!Rewired.ReInput.isReady) return false;
            foreach (var rp in InputController.Players)
                if (rp != null && rp.GetButtonDown(action)) return true;
            return false;
        }

        private static bool RawUp(string action)
        {
#if DEBUG
            if (_scriptedActive) return ScriptedButtonUp(action);
#endif
            if (!Rewired.ReInput.isReady) return false;
            foreach (var rp in InputController.Players)
                if (rp != null && rp.GetButtonUp(action)) return true;
            return false;
        }

        private static bool RawHeld(string action)
        {
#if DEBUG
            if (_scriptedActive) return ScriptedHeld(action);
#endif
            if (!Rewired.ReInput.isReady) return false;
            foreach (var rp in InputController.Players)
                if (rp != null && rp.GetButton(action)) return true;
            return false;
        }

        // ── Presses that belong to a menu ────────────────────────────────────

        // Menu: Esc closes the ping wheel, and would open the pause menu in the same frame.
        private static readonly string[] SharedWithMenus = { "Skill0", "Skill1", "Skill2", "Skill3", "Skill4", "Skill5", "Menu" };
        private static readonly SpentPresses _spent = new SpentPresses(SharedWithMenus.Length);

        private static bool IsSpent(string action)
        {
            int button = System.Array.IndexOf(SharedWithMenus, action);
            return button >= 0 && (WheelTakes || (LookForThing() && RawDown(action)) || _spent.IsSpent(button, MenuHasInput(), RawDown(action)));
        }

        // The pause menu and what is opened from it hear these presses by themselves. Without this a talk behind
        // the menu would go on or end with each of them: online its time does not stand still.
        internal static bool PauseMenuHasInput =>
            (GameUI.pauseMenu != null && GameUI.pauseMenu.paused) || PauseMenuSettingsPatch.ClosedFrame == Time.frameCount;
        private static bool PauseMenuTakes(string action) =>
            (action == "Confirm" || action == "Cancel" || action == "Interact") && PauseMenuHasInput;

        // Cancel closes the wheel at the end of this frame.
        private static bool WheelTakes => PingEmote.WheelOpen && RawDown("Cancel");

        // On a controller Interact is the button of the first arcana too. Where the press takes something from the floor or
        // buys it, the game calls the blow off, but only on the host, where that happens: on the other screens the wizard struck.
        // The same at a portal to another floor, which holds all wizards at once.
        private static readonly FieldInfo Shoppers = AccessTools.Field(typeof(StoreItem), "shoppers");
        private static readonly AccessTools.FieldRef<NextLevelLoader, Player> AtPortal = AccessTools.FieldRefAccess<NextLevelLoader, Player>("player");
        private static readonly AccessTools.FieldRef<NextLevelLoader, bool> PortalEntered = AccessTools.FieldRefAccess<NextLevelLoader, bool>("portalEntered");
        private static readonly Collider2D[] _near = new Collider2D[64];
        private const float ThingRange = 2f;
        private static int _lookedAt = -1;
        private static bool _thingTakes;

        /// <summary>Interact goes down in this frame, and something here waits for it. Once a frame.</summary>
        private static bool LookForThing()
        {
            if (_lookedAt == Time.frameCount) return _thingTakes;
            _lookedAt = Time.frameCount;
            _thingTakes = NetManager.SessionActive && RawDown("Interact") && ThingWaits();
            return _thingTakes;
        }

        // The conditions of PickupItem.HandleInteractRequirement, StoreItem.Update and NextLevelLoader.Update.
        private static bool ThingWaits()
        {
            var wizards = GameController.playerScripts;
            Player? own = wizards != null && LocalSlot < wizards.Length ? wizards[LocalSlot] : null;
            if (own == null || own.fsm == null) return false;
            string state = own.fsm.currentStateName ?? "";
            if (!state.Contains("Idle") && !state.Contains("Run")) return false;
            int count = Physics2D.OverlapCircleNonAlloc(own.transform.position, ThingRange, _near);
            for (int i = 0; i < count; i++)
            {
                var item = _near[i].GetComponentInParent<PickupItem>();
                if (item != null && item.requireInteract && FloorLootSync.WizardsAt(item).Contains(own)) return true;
                var shelf = _near[i].GetComponentInParent<StoreItem>();
                if (shelf != null && ((List<Player>)Shoppers.GetValue(shelf)).Contains(own)) return true;
                var portal = _near[i].GetComponentInParent<NextLevelLoader>();
                if (portal != null && !PortalEntered(portal) && AtPortal(portal) == own) return true;
            }
            return false;
        }

        // Not a cutscene or a summary, which hold the wizard as well: nobody confirms anything there.
        private static bool MenuHasInput()
        {
            if (GameUI.pauseMenu != null && GameUI.pauseMenu.paused) return true;
            var wizards = GameController.playerScripts;
            int own = LocalSlot;
            return wizards != null && own >= 0 && own < wizards.Length && MenuStance.IsOpen(wizards[own]);
        }

        // After the capture, which must still see this frame as the wizard saw it.
        private static void FollowSpentPresses()
        {
            bool menu = MenuHasInput(), other = WheelTakes || LookForThing();
            for (int i = 0; i < SharedWithMenus.Length; i++)
                _spent.Follow(i, menu || other, RawDown(SharedWithMenus[i]), RawHeld(SharedWithMenus[i]));
            _spent.EndFrame(menu);
        }

        internal static Vector2 AnyPlayerMoveVector()
        {
#if DEBUG
            if (_scriptedActive)
            {
                CoverageProbe.Hit("F1.capture.any-move-scripted");
                return ScriptedMoveVector;
            }
#endif
            if (!Rewired.ReInput.isReady) return Vector2.zero;
            Vector2 move = Vector2.zero;
            foreach (var rp in InputController.Players)
            {
                if (rp == null) continue;
                var v = rp.GetAxis2D("MoveHorizontal", "MoveVertical");
                if (v.sqrMagnitude > move.sqrMagnitude) move = v;
            }
            return move.normalized;
        }

        // Poll the local player's input once per frame into frameState. Unconditional
        // (not gated on the game querying), so every edge is captured — the fix for
        // rapid-attack drops.
        private static void CaptureLocalPlayerInput()
        {
            frameState.PressedButtons.Clear();
            frameState.ReleasedButtons.Clear();
            frameState.HeldButtons.Clear();
            frameState.MoveVector = Vector2.zero;
            frameState.AimVector = Vector2.zero;

            if (!Rewired.ReInput.isReady) return;

            foreach (var action in GameplayActions)
            {
                if (AnyPlayerButtonDown(action)) frameState.PressedButtons.Add(action);
                if (AnyPlayerButtonUp(action))   frameState.ReleasedButtons.Add(action);
                if (AnyPlayerButton(action))     frameState.HeldButtons.Add(action);
            }

            frameState.MoveVector = AnyPlayerMoveVector();

            // Real mouse-aware aim from the local player's own device. Host slot-0
            // device and the client's OWN device both run the original GetAimVector.
            int localId = LocalSlot;
            var scripts = GameController.playerScripts;
            var own = (scripts != null && localId >= 0 && localId < scripts.Length) ? scripts[localId] : null;
            frameState.AimVector = frameState.MoveVector;
            // Mouse aim dereferences Camera.main and the wizard's attack origin;
            // both can be missing during a level change. A throw here would take
            // the rest of the frame's network pump with it.
            if (own == null || Camera.main == null || own.attackOriginTrans == null) return;
            var dev = own.inputDevice;
            if (dev == null) return;
            try
            {
                frameState.AimVector = dev.GetAimVector(); // also switches between controller and keyboard
                frameState.Options = InputInjector.OptionsOf(dev);
                frameState.MouseDistance = dev.GetMouseDist;
            }
            catch { /* keep the move-vector aim */ }
        }

        /// <summary>Where the own player aimed in the input captured last.</summary>
        internal static Vector2 LastAim => frameState.AimVector;

        /// <summary>That is only where the wizard looked: its player did not aim.</summary>
        internal static bool LastAimRests => PressLook.IsAtRest(frameState.Faces);

        /// <summary>How close the pointer was at that press (PointerNear).</summary>
        internal static byte LastNear => PointerNear.In(frameState.Faces);

        // Menus/dialogues put the local player in a Paused FSM state; while paused,
        // raw keys are menu navigation, not gameplay — relaying them made the remote
        // copy of the player walk out of the interaction region.
        internal static bool OwnPlayerInMenu()
        {
            // Pause menu open on THIS instance -> treat as in-menu (local-only pause;
            // navigation input must not drive the remote copy of the player).
            if (GameUI.pauseMenu != null && GameUI.pauseMenu.paused || PauseSync.HostHolds) return true;

            var players = GameController.playerScripts;
            int id = LocalSlot;
            if (players == null || id < 0 || id >= players.Length) return false;
            var p = players[id];
            return p != null && p.fsm != null
                && p.fsm.currentStateName != null
                && p.fsm.currentStateName.Contains("Paused");
        }

#if DEBUG
        /// <summary>For tests: what the own input said last about its aim and its wizard.</summary>
        internal static AimOptions SaidOptions => frameState.Options;
#endif

        // This instance's local human's network slot, until the title screen.
        internal static int LocalSlot => NetManager.LocalSlot;

        // Pump stage, once per frame.
        public static void FlushAndSend()
        {
            CaptureAndSend();
            if (NetManager.SessionActive) FollowSpentPresses();
        }

        private static void CaptureAndSend()
        {
            if (!NetManager.CountsInputs) return;

            // Only relay while a local player exists (in-game): on the title screen there is
            // nobody to move, and the work would make its cursor stutter.
            var scripts = GameController.playerScripts;
            int localId = LocalSlot;
            if (scripts == null || localId < 0 || localId >= scripts.Length || scripts[localId] == null)
                return;

            CaptureLocalPlayerInput();

            if (OwnPlayerInMenu())
            {
                // Keys pressed inside a menu are navigation — send neutral input.
                frameState.PressedButtons.Clear();
                frameState.ReleasedButtons.Clear();
                frameState.HeldButtons.Clear();
                frameState.MoveVector = Vector2.zero;
                frameState.AimVector = Vector2.zero;
            }
            else if (NetManager.IsHost)
            {
                // Slot 0 (the host human)'s world interactions and menu/dialogue/
                // self-revive run on the HOST; remote copies must not re-execute
                // them. Skills and movement ARE relayed so puppets fight in sync.
                frameState.PressedButtons.Remove("Interact");
                frameState.PressedButtons.Remove("Confirm");
                frameState.ReleasedButtons.Remove("Interact");
                frameState.ReleasedButtons.Remove("Confirm");
                frameState.HeldButtons.Remove("Interact");
                frameState.HeldButtons.Remove("Confirm");
            }

            // The signature began while its button was down already: the others hear of it as of a new press.
            if (OwnActionPrediction.StartsAnew >= 0) frameState.PressedButtons.Add(GameplayActions[OwnActionPrediction.StartsAnew]);

            // With the stick at rest an arcana goes where its wizard looks. A blow that this screen has not seen yet can have turned the host's: a signature, which goes
            // off even so, spun to the left there and to the right here (moments-versus 2026-12-28_23-31-32, 180.0 s). So a press says where the own one looks.
            bool rests = frameState.PressedButtons.Count > 0 && frameState.AimVector == Vector2.zero;
            if (rests && scripts[localId] is Player looks)
                frameState.AimVector = Entity.GetFacingDirectionVector(PressFacing.SaysAtPress(looks) is byte way && way > 0 ? (FacingDirection)(way - 1) : looks.facingDirection);
            frameState.Faces = frameState.PressedButtons.Count > 0 ? PressFacing.SaysAtPress(scripts[localId]) : (byte)0;
            if (rests) frameState.Faces |= PressLook.AtRest;
            if (frameState.PressedButtons.Count > 0) frameState.Faces |= PressFacing.NearAtPress(frameState.MouseDistance);
            frameState.Looks = (byte)(PressFacing.Says(scripts[localId]) | VolleyShots.OwnNear);

            if (MenuStance.Says(scripts[localId])) frameState.Options |= AimOptions.InMenu;
            else frameState.Options &= ~AimOptions.InMenu;
            if (RunSlide.OwnIsFast(scripts[localId])) frameState.Options |= AimOptions.FastRun;
            else frameState.Options &= ~AimOptions.FastRun;

            frameState.Options = (frameState.Options & ~(AimOptions.WindsUp | AimOptions.Holds)) | HoldTells.Of(scripts[localId]);
            if ((frameState.Options & (AimOptions.WindsUp | AimOptions.Holds)) == 0) frameState.Options |= ChargedSwings.Of(scripts[localId]);

            frameState.Shot = VolleyShots.OwnShot;
            frameState.ShotMore = VolleyShots.OwnShotMore;
            frameState.ShotWay = VolleyShots.OwnWay;
            frameState.Hand = CastHands.OwnWord;
            frameState.Cut = CastHands.OwnCut;
            frameState.Ran = RunOuts.Own;
            bool isDue = SendIsDue();
#if DEBUG
            WatchTheTurn(isDue);
#endif
            if (!isDue) return;

            // Without it every input would claim slot 0, which the host drives itself.
            frameState.Slot = (byte)LocalSlot;
#if DEBUG
            CoverageProbe.Hit("F1.relay.slot-stamped");
#endif
            NetManager.SendInput(frameState);
            _sentStill = Still;
            _sentShot = frameState.ShotWord;
            _sentHand = frameState.Hand;
            _sentRan = frameState.Ran;
            _sentAim = frameState.AimVector;
            _sentAt = Time.unscaledTime;
        }

#if DEBUG
        private static void WatchTheTurn(bool isDue)
        {
            float now = Time.unscaledTime;
            if (!isDue && SteeredAim.GoesOut(BoomSteering.OwnSteers, now - _sentAt, frameState.AimVector.x, frameState.AimVector.y, _sentAim.x, _sentAim.y))
            {
                TurnsUnsaid++;
                if (_turnedAt < 0f) _turnedAt = now;
            }
            if (!isDue) return;
            if (_turnedAt >= 0f) TurnWaitedSec = Mathf.Max(TurnWaitedSec, now - _turnedAt);
            _turnedAt = -1f;
        }
#endif

        private static bool Still => frameState.MoveVector == Vector2.zero;

        // An edge goes out immediately, in its own message, so presses and releases are never
        // merged or delayed. So does the start or end of walking: a cast ends early for a wizard that
        // walks, and a stop that comes later than its press ends it on one screen only. A volley's shot too: the others
        // fire theirs a frame later, the same way. And the hand of a cast, and a run out of one, and an aim that steers booms in the air (SteeredAim). Everything else
        // waits for the 60 Hz slot.
        private static bool SendIsDue()
        {
            float now = Time.unscaledTime;
            if (now >= _nextSendAt)
            {
                // Advance from the schedule, not from now, or 100 fps would send at 50 Hz.
                _nextSendAt = Mathf.Max(_nextSendAt, now - SendIntervalSec) + SendIntervalSec;
                return true;
            }
            if (frameState.PressedButtons.Count == 0 && frameState.ReleasedButtons.Count == 0 && Still == _sentStill
                && frameState.ShotWord == _sentShot && frameState.Hand == _sentHand && frameState.Ran.Equals(_sentRan)
                && !SteeredAim.GoesOut(BoomSteering.OwnSteers, now - _sentAt, frameState.AimVector.x, frameState.AimVector.y, _sentAim.x, _sentAim.y)) return false;
            _nextSendAt = now + SendIntervalSec;
            return true;
        }
    }
}

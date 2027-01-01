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
    // A guest that joins, or comes back, in the middle of a boss fight. Wall, boss, arena and music
    // appear on a screen when a wizard crosses the strip at the entrance; whoever was not there gets
    // them here, silently. The boss's place, health and state come from the enemy stream.
    //
    // The host tells what there is to see in one byte (BossDuel, phase boss):
    //   bits 0-1  0 = nothing yet: an intro runs, or the boss is beaten; else the boss's form, 1 to 3
    //             (only the last boss has more than one)
    //   bit 2     the last boss will have a third form. By itself every screen would ask its own save
    //   bits 3-5  how many of the boss's speeches are over
    //   bit 6     the first intro still runs. Not told to a joiner
    //   bit 7     the boss is beaten: the room is won. Guests do not judge that themselves (BossForms.IsWon)
    // Sent to everybody when it changes; at 0 (without the speeches) only the joiner has to do something: wait, and leave the
    // strip alone. A guest that was there from the start and is only behind, still loading for example, has bit 6 and sees the intro.
    //
    // What stays of the last boss's intros, from the game's code:
    //   BossIntro + SummonArena  arena instead of the throne room, light, camera locks, music
    //   ChaosIntro (2nd form)    chaosMode off (that is his first form), more health
    //   SuperIntro (3rd form)    superMode on, material and aura, more health; the wizards evade less
    //                            and lose two relics
    // A guest that is there runs these intros itself. Should it miss one, it gets the form here as well (CatchUp).
    //
    // Speeches: every screen reads them by itself, and its wizards stand still until its own player is through. In the
    // original one press ends them for all. The host's boss attacked guests who were still reading, and held the wizard
    // of a guest that was through first. So a speech ends on the guests when it does on the host. Who is through first reads that
    // it is the host's turn.
    //
    // An intro that still runs here when the host's boss has fought for BossForms.MostLateSec is cut short (CutIntro): the host does
    // not hold this guest's wizard, so the boss hit it for seconds while its player could not move.
    // The rest is show: dialogs, pauses, walking in, portals, power-up, sounds, shaking.
    [ModFeature]
    internal static class BossFightJoin
    {
        internal const byte Nothing = 0;
        internal const byte FormBits = 3;
        internal const byte ThirdForm = 4;

        // Guest: this screen has not met the boss, and must not on its own.
        internal static bool Waiting { get; private set; }

        private static void Patch(Harmony h)
        {
            var after = new HarmonyMethod(typeof(BossFightJoin), nameof(UpdatePostfix));
            h.Patch(AccessTools.DeclaredMethod(typeof(BossRoomEventHandler), "Update"), postfix: after);
            h.Patch(AccessTools.DeclaredMethod(typeof(FinalBossRoomEventHandler), "Update"), postfix: after);
            var verdict = new HarmonyMethod(typeof(BossFightJoin), nameof(HostSaysWhoWon));
            h.Patch(AccessTools.DeclaredMethod(typeof(BossRoomEventHandler), "Update"), transpiler: verdict);
            h.Patch(AccessTools.DeclaredMethod(typeof(FinalBossRoomEventHandler), "Update"), transpiler: verdict);
            h.Patch(AccessTools.Method(typeof(DialogManager), "HandleDialog"),
                prefix: new HarmonyMethod(typeof(BossFightJoin), nameof(SpeechPrefix)),
                postfix: new HarmonyMethod(typeof(BossFightJoin), nameof(SpeechPostfix)));
            var before = new HarmonyMethod(typeof(BossFightJoin), nameof(StepPrefix));
            var step = new HarmonyMethod(typeof(BossFightJoin), nameof(StepPostfix));
            foreach (var intro in new[] { Intro(typeof(BossRoomEventHandler), "BossIntro", 1), Intro(typeof(FinalBossRoomEventHandler), "BossIntro", 1),
                                          Intro(typeof(FinalBossRoomEventHandler), "ChaosIntro", 2), Intro(typeof(FinalBossRoomEventHandler), "SuperIntro", 3) })
                h.Patch(AccessTools.DeclaredMethod(intro, "MoveNext"), prefix: before, postfix: step);
        }

        // if (!bossDefeated && lying != wizards): the two numbers go to Lost instead.
        private static IEnumerable<CodeInstruction> HostSaysWhoWon(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            var defeated = AccessTools.Field(typeof(BossRoomEventHandler), "bossDefeated");
            int changed = 0;
            for (int i = 0; i + 4 < code.Count; i++)
            {
                if (code[i].opcode != OpCodes.Ldfld || !Equals(code[i].operand, defeated)) continue;
                var jump = code[i + 4];
                if (jump.opcode != OpCodes.Beq && jump.opcode != OpCodes.Beq_S) continue;
                jump.opcode = OpCodes.Brtrue;
                code.InsertRange(i + 4, new[] { new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(BossFightJoin), nameof(Lost))) });
                changed++;
                i += 6;
            }
            if (changed != 1) Plugin.Log.LogError($"[BossDuel] Who won in a boss room: {changed} places found, expected 1");
            return code;
        }

        private static bool Lost(int lying, int wizards, BossRoomEventHandler room)
        {
            bool formsFollow = Get<Boss>(room, "boss") is FinalBoss last && (last.chaosMode || Get<bool>(room, "superModeAvailable") && !last.superMode);
            return !BossForms.IsWon(IsGuest ? _hostsFight : (byte?)null, formsFollow, lying, wizards);
        }

        // The game's coroutine as a class.
        private static Type Intro(Type room, string name, int leadsTo)
        {
            foreach (var type in room.GetNestedTypes(AccessTools.all))
                if (type.Name.StartsWith("<" + name + ">", StringComparison.Ordinal))
                {
                    _leadsTo[type] = leadsTo;
                    return type;
                }
            throw new MissingMethodException(room.Name, name);
        }

        private static byte _hostsFight; // guest: the host's last word
        private static float _fightsSince; // since when the boss is in this form there, or in none
        private static readonly Dictionary<Type, int> _leadsTo = new Dictionary<Type, int>(); // the intros, and the form after each
        private static IEnumerator? _intro; // the one that runs
        private static bool _skips; // guest: an intro is being run through at once
        private static IEnumerator? _cut; // guest: the game's own intro that CutIntro runs through
        private static bool _steps; // a step by us
        private static BossRoomEventHandler? _room; // the one we are in
        private static int _speeches; // of its boss that are over on this screen
        private static bool _read; // guest: the one that runs, by this player
        private static bool _leftWaiting; // the session ended in between: that speech is over, the game would open it again
        private static readonly WaitLine _line = new WaitLine();
        private static bool _held; // guest, waiting: all wizards are held as on the host
        private static float _hostFreeAt;

        private static void OnSceneLoaded(string scene) => Forget();

        private static void OnSessionEnd()
        {
            if (_held) GameController.PauseAllPlayers(false);
            bool waits = _read;
            Forget();
            _leftWaiting = waits;
        }

        private static void Forget()
        {
            Waiting = false;
            _hostsFight = Nothing;
            _room = null;
            _speeches = 0;
            _read = _leftWaiting = _skips = _held = false;
            _intro = null;
            HideLine();
        }

        private static void ShowLine()
        {
            if (_line.Due(Time.unscaledTime, GameUI.noticeText == RunOverWait.WaitingText))
                GameUI.BroadcastNoticeMessage(RunOverWait.WaitingText, 600f); // until HideLine
        }

        // Guest: the room was cleared in the middle of a speech.
        internal static void SpeechIsCut()
        {
            _read = _skips = false;
            _intro = _cut = null;
            HideLine();
        }

        private static void HideLine()
        {
            _line.Over();
            if (GameUI.noticeText == RunOverWait.WaitingText) GameUI.noticeText = string.Empty;
        }

        // Called every frame of a speech, true once it is over. The end as the game does it.
        private static bool SpeechPrefix(string __0, bool __1, bool __2, ref bool __result)
        {
            if (_leftWaiting)
            {
                _leftWaiting = false;
                Close(__0, __1, __2);
                __result = true;
                return false;
            }
            if (_room == null || !IsGuest) return true;
            if (!_skips && !BossForms.SpeechIsOver(_hostsFight, _speeches, _read))
            {
                if (!_read) return true;
                GameController.PauseAllPlayers(true);
                ShowLine();
                return false;
            }
            _read = true;
            Plugin.Log.LogInfo($"[BossDuel] The speech {__0} is over on the host");
            HideLine();
            Close(__0, __1, __2);
            __result = true;
            return false;
        }

        private static void Close(string speech, bool reset, bool unpause)
        {
            if (reset) GameUI.dialogManager.ResetDialog(speech, 0);
            GameUI.dialogManager.Deactivate(false);
            if (unpause) GameController.PauseAllPlayers(false);
        }

        private static void SpeechPostfix(ref bool __result)
        {
            if (_room == null || !__result) return;
            if (IsGuest && !_read)
            {
                _read = true;
                __result = false;
                GameController.PauseAllPlayers(true); // after the last words the game has just let them go, for a frame
                return;
            }
            _read = false;
            _speeches++;
        }

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void UpdatePostfix(BossRoomEventHandler __instance)
        {
            if (!NetManager.IsConnected && !NetManager.IsHost) return;
            _room = __instance;
            byte fight = Get<bool>(__instance, "bossDefeated") ? BossForms.Beaten : FightIn(__instance);
            if (NetManager.IsHost) BossDuel.TellFight(BossForms.WithSpeeches(IntroRuns(__instance) ? BossForms.Intro : fight, _speeches));
            else
            {
                if (_intro != null && !_skips && BossForms.IntroIsLate(_hostsFight, _leadsTo[_intro.GetType()], Time.unscaledTime - _fightsSince))
                    __instance.StartCoroutine(CutIntro(__instance, _intro));
                CatchUp(__instance);
                HoldWithHost();
            }
            if ((fight & FormBits) == 3) WeakenLateWizards(__instance);
        }

        private static void HoldWithHost()
        {
            var own = SessionLoadout.OwnSlot >= 0 ? GameController.playerScripts[SessionLoadout.OwnSlot] : null;
            if (own == null || own.fsm == null) return;
            bool hostFree = PlayerStateSync.HostFree[own.playerID];
            if (hostFree || !Waiting) _hostFreeAt = Time.unscaledTime;
            bool holds = BossForms.IsHeld(_held, Waiting, PlayerStateSync.IsFree(own), hostFree, Time.unscaledTime - _hostFreeAt);
            if (holds == _held) return;
            _held = holds;
            Plugin.Log.LogInfo($"[BossDuel] The wizards are {(holds ? "held as on the host" : "free again")}");
            GameController.PauseAllPlayers(holds);
        }

        // Once the first speech is over. Before it there is nothing to tell: the intro starts by itself everywhere.
        private static bool IntroRuns(BossRoomEventHandler room) => _speeches > 0 && !Get<bool>(room, "bossSpawned");

        private static byte FightIn(BossRoomEventHandler room)
        {
            var boss = Get<Boss>(room, "boss");
            if (boss == null || !Get<bool>(room, "bossSpawned") || Get<bool>(room, "bossDefeated")) return Nothing;
            var last = boss as FinalBoss;
            if (last == null) return 1;
            if (!last.health.showDamageNumbers) return Nothing; // off from his fall to the end of the next intro
            return (byte)(FormOf(last) | (last.superModeAvailable ? ThirdForm : 0));
        }

        private static int FormOf(FinalBoss last) => last.chaosMode ? 1 : last.superMode ? 3 : 2;

        // Guest: in the wrong form his death would only end that form here. No win, no reward in the own save.
        private static void CatchUp(BossRoomEventHandler room)
        {
            if ((_hostsFight & FormBits) < 2 || !(Get<Boss>(room, "boss") is FinalBoss last) || last.fsm == null) return;
            if (!BossForms.IsBehind(_hostsFight & FormBits, FormOf(last), last.fsm.currentStateName, Get<bool>(room, "bossSpawned"))) return;
            Plugin.Log.LogWarning($"[BossDuel] The last boss is in form {FormOf(last)} here and in form {_hostsFight & FormBits} on the host; put right");
            ShowForm(room, last, _hostsFight);
        }

        // Host: somebody has crossed the strip.
        internal static bool HasBegun(BossRoomEventHandler room) => !Strip(room).enabled;

        // Guest, as soon as it is here: the next word can come in the same frame, and only the last one is followed.
        internal static void Hear(byte fight)
        {
            if (_room != null) Note(fight);
        }

        private static void Note(byte fight)
        {
            if ((fight & FormBits) != (_hostsFight & FormBits)) _fightsSince = Time.unscaledTime;
            _hostsFight = fight;
        }

        // Guest, by the host's word.
        internal static void Follow(BossRoomEventHandler room, byte fight)
        {
            if (Strip(room).enabled && BossForms.MissedTheIntro(fight))
            {
                Strip(room).enabled = false;
                Waiting = true;
            }
            Note(fight);
            if (Waiting) _speeches = BossForms.Speeches(fight); // those it was not there for
            if ((fight & FormBits) == Nothing) return;
            TellThirdForm(room, fight);
            if (!Waiting) return;
            Waiting = false;
            Join(room, fight);
        }

        private static void TellThirdForm(BossRoomEventHandler room, byte fight)
        {
            if (!(Get<Boss>(room, "boss") is FinalBoss last)) return;
            last.superModeAvailable = (fight & ThirdForm) != 0;
            Set(room, "superModeAvailable", last.superModeAvailable);
        }

        // What the strip does when a wizard crosses it.
        private static void Join(BossRoomEventHandler room, byte fight)
        {
            Plugin.Log.LogInfo($"[BossDuel] Joining the boss fight without the intro, form {fight & FormBits}");
            if (Get<bool>(room, "useTriggerWall")) Get<GameObject>(room, "triggerWall").SetActive(true);
            foreach (var wizard in GameController.activePlayers)
                wizard.lastCheckpoint = Get<Vector3>(room, "bossSpawnPosition") + Vector3.down;
            // Out of reach: only who saw the whole fight can call it perfect.
            var healthAtStart = new int[GameController.playerScripts.Length];
            for (int i = 0; i < healthAtStart.Length; i++) healthAtStart[i] = int.MaxValue;
            Set(room, "playerStartHealthValues", healthAtStart);
            room.StartCoroutine(SkipIntro(room, fight));
        }

        // The game's coroutine still runs the intro that is being cut. If its wait ended in the frame in which the last boss was
        // switched on, it let him fight before his Start: an exception, and no fight on this screen for good. It has to wait.
        private static bool StepPrefix(object __instance, ref bool __result)
        {
            if (_steps || !ReferenceEquals(_cut, __instance)) return true;
            __result = true;
            return false;
        }

        // After every step of an intro. One that is over can be asked once more, by the game's own wait.
        private static void StepPostfix(object __instance, bool __result)
        {
            if (__result) _intro = (IEnumerator)__instance;
            else if (ReferenceEquals(_intro, __instance))
            {
                _intro = null;
                if (IsGuest && !_skips && (_hostsFight & FormBits) >= _leadsTo[__instance.GetType()])
                    Plugin.Log.LogInfo($"[BossDuel] The intro ended here {Time.unscaledTime - _fightsSince:F2} s after the host's fight began");
            }
        }

#if DEBUG
        internal static int Cuts;
        internal static bool IntroIsHere => _intro != null;
#endif

        // Runs the rest of an intro, silently and without its pauses, so nothing of it is missing and nothing comes twice. The game's own
        // coroutine then finds it over.
        private static IEnumerator CutIntro(BossRoomEventHandler room, IEnumerator intro)
        {
            Plugin.Log.LogInfo($"[BossDuel] The host's boss fights already, form {_hostsFight & FormBits}; the intro is cut short");
#if DEBUG
            Cuts++;
#endif
            byte fight = _hostsFight;
            bool comes = Get<Boss>(room, "boss") == null;
            var camera = GameController.cameraController;
            // The last boss's first intro waits until the wizards have walked in. The host has put them where they are.
            var walked = intro.GetType().GetField("<moveDone>__3", AccessTools.all);
            _skips = true;
            _cut = intro;
            try
            {
                for (bool more = true; more;)
                {
                    walked?.SetValue(intro, true);
                    camera.overrideCameraUpdate = false; // it waits for the camera too
                    more = Step(room, intro, Get<bool>(room, "playBossDialog"));
                    if (more && intro.Current == null) yield return null; // the boss starts, and is given its id
                }
            }
            finally
            {
                _skips = false;
                _cut = null;
            }
            HideLine();
            // The intro turns the wizards' backs to us as they have walked in, and the boss's words, which are left out here, turn them back.
            if (walked != null)
                foreach (var wizard in GameController.activePlayers) WizardFacing.StandAsItLooks(wizard);
            if (comes) Get<Boss>(room, "boss").healthBar.FadeIn(); // otherwise done by the entrance
            if (walked != null)
                foreach (var wizard in GameController.activePlayers) wizard.movement.EndMovement();
            if (Get<Boss>(room, "boss") is FinalBoss last) ShowForm(room, last, fight);
            // The camera's ways to the boss and back, one after the other, each to its end at once.
            for (float until = Time.unscaledTime + 1f; Time.unscaledTime < until && (camera.overrideCameraUpdate || CameraMoves() > 0);)
            {
                CameraMovesNow.SetValue(camera, false);
                yield return null;
            }
        }

        private static readonly FieldInfo CameraMovesField = AccessTools.Field(typeof(CameraController), "currentOverrideAndMoveCount");
        private static readonly FieldInfo CameraMovesNow = AccessTools.Field(typeof(CameraController), "overrideCameraInProgress");
        private static int CameraMoves() => (int)CameraMovesField.GetValue(null);

        // One step of an intro without its show. A tier boss, which the intro creates, starts idle instead of making its entrance.
        private static bool Step(BossRoomEventHandler room, IEnumerator intro, bool dialog)
        {
            if (intro.Current is IEnumerator arena)
            {
                Set(room, "playBossDialog", true); // without the dialog it moves the wizards
                PropSync.Quietly(() => { while (arena.MoveNext()) { } });
                Set(room, "playBossDialog", dialog);
            }
            var prefab = Get<Boss>(room, "boss") == null ? Get<GameObject>(room, "bossPrefab") : null;
            var original = prefab != null ? prefab.GetComponent<Boss>() : null;
            bool entrance = original != null && original.transitionToIntro;
            bool more = false;
            if (original != null) original.transitionToIntro = false;
            _steps = true;
            try { PropSync.Quietly(() => more = intro.MoveNext()); }
            finally
            {
                _steps = false;
                if (original != null) original.transitionToIntro = entrance;
            }
            return more;
        }

        // Runs the game's own first intro, silently and without its pauses. Left of it are the boss,
        // the arena, the camera of the fight and the music. A tier boss, which the intro creates,
        // starts idle instead of making its entrance.
        private static IEnumerator SkipIntro(BossRoomEventHandler room, byte fight)
        {
            bool dialog = Get<bool>(room, "playBossDialog"); // also for the boss's last words
            Set(room, "playBossDialog", false);
            var intro = (IEnumerator)AccessTools.Method(typeof(BossRoomEventHandler), "BossIntro").Invoke(room, null);

            _skips = true;
            try
            {
                for (bool more = true; more;)
                {
                    more = Step(room, intro, dialog: false);
                    if (more && intro.Current == null) yield return null; // the boss starts, and is given its id
                }
            }
            finally { _skips = false; }

            Set(room, "playBossDialog", dialog);
            var boss = Get<Boss>(room, "boss");
            boss.healthBar.FadeIn(); // otherwise done by the entrance
            if (boss is FinalBoss last) ShowForm(room, last, fight);
        }

        private static void ShowForm(BossRoomEventHandler room, FinalBoss boss, byte fight)
        {
            TellThirdForm(room, fight);
            var lights = GameObject.Find("Lights"); // unless the arena has put them away
            if (lights != null)
                foreach (var torch in lights.GetComponentsInChildren<Torch>()) torch.Toggle(true);

            int form = fight & FormBits;
            if (form >= 2)
            {
                boss.chaosMode = false;
                Set(room, "secondFormStarted", true);
            }
            if (form == 3)
            {
                boss.superMode = true;
                boss.spriteRenderer.material = boss.superMaterial;
                boss.superAuraObj.SetActive(true);
                LastBossPuppet.ShowOutline(boss, boss.fsm.currentStateName); // the new material has none
                Set(room, "thirdFormStarted", true);
            }
        }

        // What the third form's intro did to the wizards, for one that was not there. The host takes
        // the relics; the guests get its list.
        private static void WeakenLateWizards(BossRoomEventHandler room)
        {
            var evadeLess = Get<NumVarStatMod>(room, "devadeMod");
            foreach (var wizard in GameController.activePlayers)
            {
                if (!SessionLoadout.HasStarted(wizard) || wizard.health.evadeStat.GetModIndex(evadeLess.ID) >= 0) continue;
                if (NetManager.IsHost && !PlayerConfigSync.IsApplied(wizard.playerID, wizard)) continue; // not dressed yet
                wizard.health.evadeStat.AddMod(evadeLess);
                if (!NetManager.IsHost) continue;
                wizard.inventory.RemoveItem(FlatDamage.staticID, true, false);
                if (wizard.inventory.RemoveItem(OneHPOneDamage.staticID, true, false))
                    wizard.health.RestoreHealth(999, true, true, true, true); // as the intro does
            }
        }

        private static Collider2D Strip(BossRoomEventHandler room) => room.GetComponent<Collider2D>();

        // The last boss's room has fields of its own.
        private static FieldInfo Field(BossRoomEventHandler room, string name) => AccessTools.Field(room.GetType(), name);

        private static T Get<T>(BossRoomEventHandler room, string name) => (T)Field(room, name).GetValue(room);

        private static void Set(BossRoomEventHandler room, string name, object value) => Field(room, name).SetValue(room, value);
    }
}

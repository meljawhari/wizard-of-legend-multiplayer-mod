using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The museum tutorial and the wake-up scene after it, for more than one machine.
    //
    // Dialogues run on the screen of the player who talks, so everything a dialogue changes has
    // to be carried to the others:
    //  - arcana a museum worker hands out go to every wizard on every screen;
    //  - the final talk starts the cutscene on every screen, once. Guests ask, the host decides: the wizard must be there, and may
    //    arrive a little later (LastTalk). The game never lets anybody talk to that person twice, so a guest whose request
    //    came to nothing gets it back;
    //  - the host's cutscene loads the next scene for everybody. If it does not, the host loads
    //    it after CutsceneLimitSec.
    // Scripted dialogues (waking up, the knight's greeting in the hub) are read by each player
    // on their own screen and pause only their own wizard. EndingSync does the same after a won run.
    //
    // Wire, TutorialEvent: [u8 kind] and for AssignSkill [string skillId][i8 slot][bool signature].
    [ModFeature]
    internal static class TutorialSync
    {
        private const byte KindAssignSkill = 1;
        private const byte KindAdventureRequest = 2; // guest -> host
        private const byte KindAdventureStart = 3;   // host -> guests
        private const byte KindWaitForCutscene = 4;  // host -> a guest whose join is held

        private const string MuseumScene = "Tutorial";
        private const string WakeUpScene = "PlayerRoomTutorial";
        private const string LastTalker = "MuseumFinalEventNpc";

        // The cutscene takes well under half of this. Game time, so a paused game does not count.
        private const float CutsceneLimitSec = 45f;

        // The only arcana the museum workers hand out.
        private static readonly string[] MuseumSkills =
            { "WindSlashBasic", "Dash", "ShootFireArc", "ShootFireball" };

        private static bool _adventureStarted; // the host decided, for this visit to the museum
        private static bool _cutscenePlayed;   // on this screen
        private static bool _startingCutscene; // our own StartCoroutine call is running
        private static float _deadline;        // host
        private static readonly LastTalk _lastTalk = new LastTalk(NetManager.MaxSlots); // host
        private static float _againAt;         // guest: 0 = has not asked
#if DEBUG
        internal static int CutscenesPlayed;   // since the game started
        internal static int Requests;          // host: how often a guest has asked; for tutorial-behind and tutorial-far
        internal static float FarForSec;       // host: for so long after the first request every guest counts as far away
        private static float _farUntil;
        internal static void AskForCutscene() => NetManager.SendMsg(MsgType.TutorialEvent, new[] { KindAdventureRequest });
#endif

        private static FieldInfo? _adventureStep;
        private static FieldInfo? _wakeUpStep;
        private static FieldInfo? _wakeUpRoom;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.TutorialEvent, OnEvent);
            Pump.Add(655, "tutorial", () => Tick());
            WorldReplay.JoinHolds.Add(() => CutsceneRunning());
            WorldReplay.JoinHeld += slot =>
                NetManager.SendToSlot(slot, MsgType.TutorialEvent, new[] { KindWaitForCutscene });
        }

        private static void OnSceneLoaded(string scene)
        {
            if (scene != MuseumScene) Reset();
        }

        private static void OnSessionEnd() => Reset();

        private static void Reset()
        {
            _adventureStarted = false;
            _cutscenePlayed = false;
            _againAt = 0f;
            _lastTalk.Clear();
        }

        private static void Patch(Harmony h)
        {
            // The coroutines are patched in MoveNext: the methods that create them are so small
            // that the runtime may have inlined them into callers compiled before this point.
            MethodInfo adventure = MoveNextOf(typeof(MuseumTutorial), "<StartAdventure>");
            MethodInfo wakeUp = MoveNextOf(typeof(PlayerRoomTutorial), "<WakeUpPlayers>");
            MethodInfo knight = MoveNextOf(typeof(HubEventHandler), "<LanovaKnightCutScene>");
            _adventureStep = FieldOf(adventure, "$PC");
            _wakeUpStep = FieldOf(wakeUp, "$PC");
            _wakeUpRoom = FieldOf(wakeUp, "$this");

            h.Patch(adventure, prefix: Of(nameof(AdventurePrefix)));
            h.Patch(wakeUp, prefix: Of(nameof(WakeUpPrefix)));
            foreach (MethodInfo step in new[] { wakeUp, knight })
                h.Patch(step, prefix: Of(nameof(OwnScreenPrefix)), finalizer: Of(nameof(OwnScreenFinalizer)));

            h.Patch(Method(typeof(MuseumNpc), nameof(MuseumNpc.AssignSkillToPlayers)), prefix: Of(nameof(AssignSkillPrefix)));
            h.Patch(Method(typeof(Npc), nameof(Npc.OnTriggerEnter2D)), prefix: Of(nameof(TriggerPrefix)));
            h.Patch(Method(typeof(Npc), nameof(Npc.OnTriggerStay2D)), prefix: Of(nameof(TriggerPrefix)));
            h.Patch(Method(typeof(MuseumPlacard), nameof(MuseumPlacard.OnTriggerStay2D)), prefix: Of(nameof(SignPrefix)));
            h.Patch(Method(typeof(MuseumPlacard), nameof(MuseumPlacard.OnTriggerExit2D)), prefix: Of(nameof(SignPrefix)));
        }

        private static HarmonyMethod Of(string name) => new HarmonyMethod(typeof(TutorialSync), name);

        private static MethodInfo Method(Type type, string name) =>
            AccessTools.Method(type, name) ?? throw new MissingMethodException(type.Name, name);

        internal static MethodInfo MoveNextOf(Type owner, string coroutine) =>
            Method(AccessTools.FirstInner(owner, t => t.Name.StartsWith(coroutine))
                   ?? throw new MissingMethodException(owner.Name, coroutine), "MoveNext");

        internal static FieldInfo FieldOf(MethodInfo moveNext, string name) =>
            AccessTools.Field(moveNext.DeclaringType, name)
            ?? throw new MissingFieldException(moveNext.DeclaringType.Name, name);

        private static string Scene => ActiveScene.Name;

        // Our own wizard once it can be paused and spoken to; null before that.
        internal static Player? OwnWizard()
        {
            Player[] all = GameController.playerScripts;
            int slot = SessionLoadout.OwnSlot; // known until the title screen, also when the connection is gone
            Player? own = all != null && slot < all.Length ? all[slot] : null;
            return own != null && own.fsm != null && own.playerData != null ? own : null;
        }

        // -- Messages -------------------------------------------------------------------------

        // The host passes AssignSkill on to the other guests, unless this throws.
        private static void OnEvent(int sender, byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                byte kind = r.ReadByte();
                if (kind == KindAssignSkill)
                {
                    string id = WireRead.Text(r);
                    int slot = r.ReadSByte();
                    bool signature = r.ReadBoolean();
                    if (Array.IndexOf(MuseumSkills, id) < 0 || slot < 0 || slot >= MuseumSkills.Length)
                        throw new InvalidDataException("not a museum arcana");
                    if (Scene == MuseumScene) Grant(id, slot, signature);
                }
                else if (kind == KindAdventureRequest)
                {
#if DEBUG
                    if (Requests++ == 0) _farUntil = Time.unscaledTime + FarForSec;
#endif
                    if (Scene != MuseumScene || _adventureStarted) return;
                    _lastTalk.Asked(sender, Time.unscaledTime);
                    LookForAsker(sender);
                }
                else if (kind == KindAdventureStart)
                {
                    // May arrive while this screen still loads the museum; Tick plays it then.
                    _adventureStarted = true;
                }
                else if (kind == KindWaitForCutscene)
                    GameUI.BroadcastNoticeMessage("Your friends are watching a cutscene. You will join them after it.", 10f);
            }
        }

        // -- Arcana ---------------------------------------------------------------------------

        private static bool AssignSkillPrefix(string givenSkillID, int givenSlot, bool setSig)
        {
            if (!NetManager.SessionActive) return true;
            Grant(givenSkillID, givenSlot, setSig);
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(KindAssignSkill);
                w.Write(givenSkillID);
                w.Write((sbyte)givenSlot);
                w.Write(setSig);
                NetManager.SendMsg(MsgType.TutorialEvent, ms.ToArray());
            }
            return false;
        }

        // MuseumNpc.AssignSkillToPlayers for wizards without a HUD (the game has only two), and
        // with the slot chosen for each wizard separately.
        private static void Grant(string id, int wantedSlot, bool signature)
        {
            int granted = 0;
            foreach (Player p in GameController.activePlayers)
            {
                if (p == null || p.assignedSkills == null || p.HasSkill(id)) continue;
                int slot = p.assignedSkills[wantedSlot] == null ? wantedSlot : p.GetEmptySkillSlot();
                if (slot < 0) continue;
                p.AssignSkillSlot(slot, id, signature, signature);
                granted++;
                if (p.lowerHUD != null) p.lowerHUD.cooldownUI.RefreshEntries();
                if (p.newItemNoticeUI != null && p.inputDevice != null)
                    p.newItemNoticeUI.Display(TextManager.GetSkillName(id), IconManager.GetSkillIcon(id),
                        CooldownUI.GetKeySpriteFromSkillSlot(slot, p.inputDevice), true, false, false, true);
            }
            if (granted > 0) SoundManager.PlayAudio("Powerup", 1f, false, -1f, -1f);
            Plugin.Log.LogInfo($"[Tutorial] {id} given to {granted} wizard(s)");
        }

        // -- Cutscene -------------------------------------------------------------------------

        // The final talk calls StartAdventure on the talker's screen only. Cancel that run and
        // start it everywhere instead.
        private static bool AdventurePrefix(object __instance, ref bool __result)
        {
            if ((int)_adventureStep!.GetValue(__instance) != 0) return true;
            if (!NetManager.SessionActive || _startingCutscene)
            {
#if DEBUG
                CutscenesPlayed++; // here, so that a run nobody asked for counts too
#endif
                return true;
            }
            if (NetManager.IsHost) BeginAdventure();
            else if (!_adventureStarted)
            {
                NetManager.SendMsg(MsgType.TutorialEvent, new[] { KindAdventureRequest });
                if (NetManager.IsConnected) _againAt = Time.unscaledTime + LastTalk.AgainSec; // else nobody was asked
            }
            __result = false; // the coroutine ends here
            return false;
        }

        // Host. A guest who has not come to the end of the museum cannot end it for everybody.
        private static bool AtLastTalk(int slot)
        {
            Player wizard = GameController.playerScripts[slot];
#if DEBUG
            if (Time.unscaledTime < _farUntil) return false;
#endif
            var npc = LastPerson();
            return npc != null && wizard != null && FloorLootSync.IsNear(npc, wizard);
        }

        private static MuseumNpc? LastPerson() =>
            Array.Find(UnityEngine.Object.FindObjectsOfType<MuseumNpc>(), npc => npc.myDialogID == LastTalker);

        // Host. In journey of 2026-12-27 (17-44-12) a busy computer drew the host's game four times a second. The guest had talked
        // before its wizard was there on the host, which refused, and nobody could talk to that person again on the guest's screen.
        private static void LookForAsker(int slot)
        {
            if (!NetManager.IsSlotConnected(slot)) _lastTalk.Clear(slot);
            else if (_lastTalk.Waits(slot, Time.unscaledTime))
            {
                if (AtLastTalk(slot)) BeginAdventure();
            }
            else if (_lastTalk.GivesUp(slot, Time.unscaledTime))
                ThrottledLog.Warn("museum", $"[Tutorial] slot {slot} asked for the cutscene from somewhere else, ignored");
        }

        // Guest. What Npc.Exiting switched off.
        private static void LetTalkAgain()
        {
            _againAt = 0f;
            var npc = LastPerson(); // also finds one whose script is off
            if (npc == null) return;
            if (npc.activationTrigger != null) npc.activationTrigger.enabled = true;
            npc.enabled = true;
            Plugin.Log.LogInfo("[Tutorial] no cutscene came, so this player can talk to the last person again");
        }

        // Host. Two players may finish the talk at the same time; the first one counts.
        private static void BeginAdventure()
        {
            if (_adventureStarted) return;
            _adventureStarted = true;
            _lastTalk.Clear();
            _deadline = Time.time + CutsceneLimitSec;
            NetManager.SendMsg(MsgType.TutorialEvent, new[] { KindAdventureStart });
        }

        private static void Tick()
        {
            if (!_adventureStarted && Scene == MuseumScene && !LoadingScreen.loading && NetManager.SessionActive)
            {
                if (NetManager.IsHost)
                    for (int slot = 1; slot < NetManager.MaxSlots && !_adventureStarted; slot++) LookForAsker(slot);
                else if (_againAt > 0f && Time.unscaledTime > _againAt) LetTalkAgain();
            }
            if (!_adventureStarted || Scene != MuseumScene || LoadingScreen.loading
                || GameController.queuedLevelName != string.Empty) return;

            if (!_cutscenePlayed && OwnWizard() != null) PlayCutscene();

            if (NetManager.IsHost && Time.time > _deadline)
            {
                _deadline = Time.time + CutsceneLimitSec;
                Plugin.Log.LogWarning("[Tutorial] the cutscene did not finish, loading the next scene");
                GameController.LoadLevel(WakeUpScene);
            }
        }

        private static void PlayCutscene()
        {
            _cutscenePlayed = true;
            var museum = UnityEngine.Object.FindObjectOfType<MuseumTutorial>();
            if (museum == null)
            {
                Plugin.Log.LogWarning("[Tutorial] no museum in this scene, waiting for the next one");
                return;
            }
            GameUI.dialogManager.Deactivate(true); // this player may be talking to somebody else
            _startingCutscene = true; // StartCoroutine runs the first step before it returns
            try { museum.StartCoroutine(museum.StartAdventure()); }
            finally { _startingCutscene = false; }
            Plugin.Log.LogInfo("[Tutorial] cutscene started");
        }

        // A guest who joins now would load the museum only to leave it again. The camera flag
        // covers a cutscene the host started before anybody was connected.
        private static bool CutsceneRunning() =>
            Scene == MuseumScene
            && (_adventureStarted
                || (GameController.cameraController != null && GameController.cameraController.disablePlayerTracking));

        // -- Dialogues every player reads on their own screen -----------------------------------

        // The game speaks to the first wizard. A guest may stand further away from the mirror
        // than the talking range, and the dialogue would lose its reader and never close.
        private static void WakeUpPrefix(object __instance)
        {
            if (!NetManager.SessionActive || (int)_wakeUpStep!.GetValue(__instance) != 0) return;
            var room = (PlayerRoomTutorial)_wakeUpRoom!.GetValue(__instance);
            if (room.landingNpc != null) room.landingNpc.maxPlayerRange = float.MaxValue;
        }

        // For one step of the coroutine, our wizard is the only one: it gets the dialogue, is
        // paused and is released, and nobody else has to wait for this screen.
        internal static bool OwnScreenPrefix(ref bool __result, out Player[]? __state)
        {
            __state = null;
            if (!NetManager.SessionActive) return true;
            Player? own = OwnWizard();
            if (own == null)
            {
                __result = true; // not there yet: same step again next frame
                return false;
            }
            __state = GameController.activePlayers;
            GameController.activePlayers = new[] { own };
            return true;
        }

        internal static void OwnScreenFinalizer(Player[]? __state)
        {
            if (__state != null) GameController.activePlayers = __state;
        }

        // -- Triggers -----------------------------------------------------------------------------

        private static bool InTutorial()
        {
            string scene = Scene;
            return scene == MuseumScene || scene == WakeUpScene;
        }

        // Museum workers that speak first react to any wizard on every screen.
        // A dialogue opened by somebody else's wizard cannot be closed here, so only our own counts.
        private static bool TriggerPrefix(Collider2D __0) => !InTutorial() || SignPrefix(__0);

        // Signs, also those at the arena doors: only the one who stands there reads them.
        private static bool SignPrefix(Collider2D __0)
        {
            if (!NetManager.SessionActive || __0.gameObject.name != "AllyFloorContact") return true;
            Player wizard = __0.transform.parent.GetComponent<Player>();
            return wizard == null || wizard == OwnWizard();
        }
    }
}

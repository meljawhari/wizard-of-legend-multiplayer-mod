using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // From the last boss's room to the title screen: ending, credits, summary of the run, epilogue.
    // The host's scene changes take everybody along, as everywhere. In between:
    //  - the talks in the ending and in the epilogue are read by each player on the own screen, and pause only
    //    the own wizard (TutorialSync.OwnScreenPrefix);
    //  - the host may move on while somebody still reads. The talk then closes, and that player gets what
    //    the ending gives before the scene is left;
    //  - each player skips the credits for the own screen only, and waits after them for the host;
    //  - the host names the winner of the run. The game rolls a tie wherever it asks;
    //  - who loses the connection and comes back is in the same run: the ending gives its arcana only once. What the
    //    museum shows of the run comes from the host (MuseumSync.cs).
    // RunEnd (at the end of PvpMode, before every scene) tells the guests the winner and where the credits lead.
    [ModFeature]
    internal static class EndingSync
    {
        internal const string EndingScene = "Ending", CreditsScene = "Credits", EpilogueScene = "Epilogue";

        private static int _winner = RunEnd.Nobody;
        private static bool _given; // this game has got what the ending of this run gives
        private static float _workerRange = -1f; // of the museum worker, while the wake-up talk runs
        private static FieldInfo _wakeUpStep = null!, _wakeUpMuseum = null!;
        private static readonly FieldInfo ArcanaOfEnding = AccessTools.Field(typeof(EndingRoomEventHandler), "currentChaosID");

        internal static RunEnd State => new RunEnd { Winner = _winner, CreditsToTitle = Credits.transitionToTitle };

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void OnSessionEnd() => _winner = RunEnd.Nobody;

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(EndingSync), name);

            MethodInfo bosses = TutorialSync.MoveNextOf(typeof(EndingRoomEventHandler), "<SpawnBosses>");
            MethodInfo wakeUp = TutorialSync.MoveNextOf(typeof(Epilogue), "<WakeUpPlayers>");
            _wakeUpStep = TutorialSync.FieldOf(wakeUp, "$PC");
            _wakeUpMuseum = TutorialSync.FieldOf(wakeUp, "$this");

            h.Patch(bosses, transpiler: Own(nameof(WinnerBySlot)));
            h.Patch(wakeUp, prefix: Own(nameof(WakeUpPrefix)), postfix: Own(nameof(WakeUpPostfix)));
            foreach (MethodInfo step in new[] { bosses, wakeUp })
                h.Patch(step,
                    prefix: new HarmonyMethod(typeof(TutorialSync), nameof(TutorialSync.OwnScreenPrefix)),
                    finalizer: new HarmonyMethod(typeof(TutorialSync), nameof(TutorialSync.OwnScreenFinalizer)));

            h.Patch(AccessTools.DeclaredMethod(typeof(EndingAltar), "Close"), prefix: Own(nameof(EndTalk)));
            h.Patch(AccessTools.Method(typeof(GameController), "LoadLevel"),
                prefix: new HarmonyMethod(typeof(EndingSync), nameof(BeforeLoad)) { priority = Priority.First });
            h.Patch(AccessTools.Method(typeof(LootManager), "GetLockedChaosArcana"), prefix: Own(nameof(OneArcana)));
            h.Patch(AccessTools.Method(typeof(RunData), "GetWinnerData"), prefix: Own(nameof(WinnerPrefix)));
            h.Patch(AccessTools.Method(typeof(Credits), "Update"), transpiler: Own(nameof(WaitAfterCredits)));
        }

        // -- The winner -------------------------------------------------------------------------------

        // Host, before it tells the guests about a scene. The level summary has given its crown by now.
        internal static void HostLoads(string scene)
        {
            if (scene == CreditsScene) return;
            if (scene != EndingScene && scene != EpilogueScene)
            {
                _winner = RunEnd.Nobody;
                return;
            }
            if (_winner != RunEnd.Nobody) return;
            PlayerRunData best = RunData.GetWinnerData();
            if (best != null) _winner = best.playerID;
            Plugin.Log.LogInfo($"[Ending] winner of the run: slot {_winner}");
        }

        // Guest.
        internal static void Follow(RunEnd host)
        {
            if (host.Winner != _winner) Plugin.Log.LogInfo($"[Ending] the host says the winner of the run is slot {host.Winner}");
            _winner = host.Winner;
            Credits.transitionToTitle = host.CreditsToTitle;
        }

        // There may be none: who joined during the run is not in the host's notes. The game copes with that.
        private static bool WinnerPrefix(ref PlayerRunData? __result)
        {
            if (_winner == RunEnd.Nobody) return true;
            RunData.prdDict.TryGetValue(_winner, out __result);
            return false;
        }

        // SpawnBosses shows the relic over activePlayers[winner's slot], but the list has no gaps for those who left.
        private static IEnumerable<CodeInstruction> WinnerBySlot(IEnumerable<CodeInstruction> code)
        {
            FieldInfo slot = AccessTools.Field(typeof(PlayerRunData), "playerID");
            bool next = false;
            int found = 0;
            foreach (var instruction in code)
            {
                if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, slot)) next = true;
                else if (next && instruction.opcode == OpCodes.Ldelem_Ref)
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EndingSync), nameof(WizardOf));
                    next = false;
                    found++;
                }
                yield return instruction;
            }
            if (found != 1) throw new InvalidOperationException($"{found} wizards taken by the winner's slot, not 1");
        }

        private static Player WizardOf(Player[] wizards, int slot)
        {
            foreach (var wizard in wizards)
                if (wizard.playerID == slot) return wizard;
            return wizards[0]; // during a step on the own screen, the own one
        }

        // -- The ending -------------------------------------------------------------------------------

        // Somebody took the altar. Who still reads would be freed again by the end of the talk, while the
        // altar already sends everybody home.
        private static void EndTalk()
        {
            if (!NetManager.SessionActive) return;
            var room = UnityEngine.Object.FindObjectOfType<EndingRoomEventHandler>();
            if (room != null) room.StopAllCoroutines();
            if (GameUI.dialogManager.IsActive) GameUI.dialogManager.Deactivate(true);
        }

        private static void BeforeLoad(string givenLevelName)
        {
            if (GameController.queuedLevelName != string.Empty) return;
            if (!RunEnd.SameRunIn(givenLevelName)) _given = false;
            string scene = SceneManager.GetActiveScene().name;
            if (!NetManager.SessionActive || givenLevelName == scene) return;
            if (scene != EndingScene) return;
            try { GiveWhatTheEndingGives(); }
            catch (Exception e) { Plugin.Log.LogError("[Ending] could not give the unlocks: " + e); }
        }

        // None, as when all are unlocked. The talk can then be skipped.
        private static bool OneArcana(ref string __result)
        {
            if (!_given || SceneManager.GetActiveScene().name != EndingScene) return true;
            __result = "";
            return false;
        }

        // The winner's relic and a chaos arcana, which the last boss hands over between his talks. Nothing
        // happens for a player who has read to the end: both calls do nothing for what is unlocked.
        private static void GiveWhatTheEndingGives()
        {
            if (!Item.IsUnlocked(PlayerWinItem.staticID, false))
            {
                Item.IsUnlocked(PlayerWinItem.staticID, true);
                Plugin.Log.LogInfo("[Ending] left before the relic was handed over; unlocked it now");
            }
            Player? own = TutorialSync.OwnWizard();
            if (own == null)
            {
                Plugin.Log.LogWarning("[Ending] left without a wizard of our own; no arcana");
                return;
            }
            var room = UnityEngine.Object.FindObjectOfType<EndingRoomEventHandler>();
            string? arcana = room != null ? (string)ArcanaOfEnding.GetValue(room) : null;
            if (string.IsNullOrEmpty(arcana)) arcana = LootManager.GetLockedChaosArcana(false); // or all are unlocked
            _given = true;
            if (string.IsNullOrEmpty(arcana)) return;
            Plugin.Log.LogInfo($"[Ending] arcana of this ending: {arcana}");
            own.HandleSkillUnlock(arcana, true);
        }

        // -- The credits ------------------------------------------------------------------------------

        private static IEnumerable<CodeInstruction> WaitAfterCredits(IEnumerable<CodeInstruction> code)
        {
            MethodInfo load = AccessTools.Method(typeof(GameController), "LoadLevel");
            int found = 0;
            foreach (var instruction in code)
            {
                if (instruction.Calls(load))
                {
                    instruction.operand = AccessTools.Method(typeof(EndingSync), nameof(AfterCredits));
                    found++;
                }
                yield return instruction;
            }
            if (found != 1) throw new InvalidOperationException($"{found} calls of LoadLevel, not 1");
        }

        // Credits from the title menu lead back there. For a guest that would mean leaving the session.
        private static void AfterCredits(string scene)
        {
            if (IsGuest) GameUI.BroadcastNoticeMessage(RunOverWait.WaitingText);
            else GameController.LoadLevel(scene);
        }

        // -- The epilogue -----------------------------------------------------------------------------

        // The own wizard may wake up further from the worker than the talking range, and the talk would lose its
        // reader and never close. Afterwards the worker can be talked to like anybody else.
        private static void WakeUpPrefix(object __instance)
        {
            if (!NetManager.SessionActive || (int)_wakeUpStep.GetValue(__instance) != 0) return;
            Npc worker = ((Epilogue)_wakeUpMuseum.GetValue(__instance)).epilogueWorkerNpc;
            if (worker.maxPlayerRange == float.MaxValue) return; // this step runs again until our wizard is there
            _workerRange = worker.maxPlayerRange;
            worker.maxPlayerRange = float.MaxValue;
        }

        private static void WakeUpPostfix(object __instance, bool __result)
        {
            if (__result || _workerRange < 0f) return;
            ((Epilogue)_wakeUpMuseum.GetValue(__instance)).epilogueWorkerNpc.maxPlayerRange = _workerRange;
            _workerRange = -1f;
        }
    }
}

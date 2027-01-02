using System;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A leap counts as done when it takes off, and strikes when it has landed. A player leapt, landed, and cast a signature 80 ms later. A friend's game had just stood still for 0.13 s, so its copy
    // was still in the air when that press came: the signature cut the leap, and that screen never had the landing that struck on the host (moments-random-fight 2026-12-31_02-17-51, 109.4 s).
    // For the host's copy of a guest's wizard it is worse: its player saw the blow, and nobody was hurt.
    // So the press says how many strikes the cast before it had made, and a copy that is behind makes them first, as at the news of a blow (LateStrikes).
    [ModFeature]
    internal static class LandingsOwed
    {
        private static CutStrikes _own = new CutStrikes();
        private static readonly int[] _said = new int[NetManager.MaxSlots];

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), nameof(Player.SkillState.OnExit)), prefix: new HarmonyMethod(typeof(LandingsOwed), nameof(Ends)) { priority = Priority.First });
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), nameof(Player.SkillState.BaseOnEnter)), postfix: new HarmonyMethod(typeof(LandingsOwed), nameof(Begins)));
        }

        private static void OnSessionEnd()
        {
            _own = new CutStrikes();
            Array.Clear(_said, 0, _said.Length);
        }

        private static bool IsOwn(Player.SkillState cast) => NetManager.SessionActive && cast.parent != null && cast.parent.playerID == NetManager.OwnSlot;

        // Of one that works in steps the strike is a step, and StepShots tells it.
        private static bool IsOne(Player.SkillState cast) => LateStrikes.KindOf(cast) != null && !StepShots.WorksInSteps(cast);

        private static int StrikesOf(Player.SkillState cast) => IsOne(cast) ? LateShots.SentBy(cast) : 0;

        private static void Ends(Player.SkillState __instance)
        {
            if (IsOwn(__instance)) _own.Ends(StrikesOf(__instance), Time.frameCount, Time.unscaledTime);
        }

        private static void Begins(Player.SkillState __instance)
        {
            if (IsOwn(__instance)) _own.Begins(Time.frameCount, Time.unscaledTime);
        }

        private static Player.SkillState? RunningOf(int slot)
        {
            var players = GameController.playerScripts;
            var wizard = players != null && slot >= 0 && slot < players.Length ? players[slot] : null;
            return wizard != null && wizard.fsm != null && wizard.fsm.currentState is Player.SkillState cast && IsOne(cast) ? cast : null;
        }

        /// <summary>Own wizard: what the press of this frame says of the strikes of the cast before it. A signature can begin a frame or two after its press: then that cast still runs.</summary>
        internal static int SaidByPress(int slot) =>
            slot != NetManager.OwnSlot ? 0 : RunningOf(slot) is Player.SkillState cast ? CutStrikes.Say(StrikesOf(cast)) : _own.Said(Time.frameCount);

        /// <summary>The cast of another player's wizard has struck less often here than on its player's own screen.</summary>
        internal static bool Owes(int slot, int said)
        {
            if (slot == NetManager.OwnSlot || !(RunningOf(slot) is Player.SkillState cast) || !CutStrikes.IsBehind(said, StrikesOf(cast))) return false;
            _said[slot] = said;
            return true;
        }

        /// <summary>True: it has made them all. The press comes in the same frame: a Wind Slam that went on for one more slammed twice, where its player's had once
        /// (landing-cut 2026-12-31_02-58-06, 38.1 s).</summary>
        internal static bool StrikeNow(int slot)
        {
            if (slot == NetManager.OwnSlot || !(RunningOf(slot) is Player.SkillState cast)) return false;
            LateStrikes.StrikeOwed(cast.parent, Array.IndexOf(cast.parent.assignedSkills, cast), () => CutStrikes.IsBehind(_said[slot], StrikesOf(cast)));
            return !Owes(slot, _said[slot]);
        }
    }
}

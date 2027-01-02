using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The signature of anybody slows the game down for most of a second. A player who casts a charging arcana just then, lets go
    // and presses again does so before the wizard has raised its arm, and only then the arcana looks at the button. In
    // spells-lightning of 2026-12-27 (17-07-29, 193.8 s, and 16-07-33, 192.4 s) one screen looked between the two presses and let
    // the Ball Lightning go at once, the other looked after the second press and charged it for 0.6 s more.
    // Now the input says what the own wizard does, and the copies do the same (HoldRule).
    [ModFeature]
    internal static class HoldTells
    {
        private static readonly bool[] _letGo = new bool[NetManager.MaxSlots]; // the button was up since this cast began here
        private static readonly float[] _waitsSince = new float[NetManager.MaxSlots]; // with its button up, for the arm there (HoldRule.Waits); 0 = it does not
        // The own arcana has looked at its button since its arm is up. The game raises the arm in one frame and looks in the next. A player who had let go and pressed
        // again just in that next frame charged on, but a copy heard "it charges" with the button still up, and let go: a Wind Ball flew 0.6 s early
        // (spells-air 2026-12-29_04-18-39, 223.4 s). So it charges, for the others, from the first look on.
        private static bool _looked;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(118, "casts that are held", SayHeld); // after "remote input"

        // Host: for whoever joins right now (InputStreams.Holds).
        private static void SayHeld()
        {
            if (!NetManager.SessionActive || !NetManager.IsHost) return;
            var wizards = GameController.playerScripts;
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
            {
                var cast = wizards != null && slot < wizards.Length && wizards[slot] != null ? wizards[slot].fsm?.currentState as Player.SkillState : null;
                int skill = cast == null ? -1 : System.Array.IndexOf(cast.parent.assignedSkills, cast);
                bool holds = skill >= 0 && skill < InputState.Skills && LastsWhileHeld(cast!) && (cast!.isBasic || !cast.holdReleased && !cast.skillExecuted)
                    && cast!.parent.inputDevice != null && cast.parent.inputDevice.GetButton(InputCapture.GameplayActions[skill]);
                NetManager.SayHeld(slot, holds ? skill : -1, holds && cast!.isUltimate, holds ? cast!.inputVector : Vector2.zero);
            }
        }

        // One that charges stays in its hand. A basic one ends with its row of swings, a second at most, and waits for the next press: only with the relic for faster swings, or in a
        // Berserk, does it go on for as long as its button is down.
        private static bool LastsWhileHeld(Player.SkillState arcana) =>
            arcana.isHoldSkill || arcana.isBasic && arcana is Player.MeleeAttackState swing && swing.fullAutoStat.CurrentValue;

        /// <summary>Guest: by the last input of this player the button of this arcana is down, and the arcana goes on by it.</summary>
        internal static bool IsHeldThere(Player wizard, int slot, int skill)
        {
            var input = NetManager.RemoteInputs[slot];
            var arcana = skill < wizard.assignedSkills.Length ? wizard.assignedSkills[skill] : null;
            return arcana != null && LastsWhileHeld(arcana) && (arcana.isBasic || HoldRule.IsInHand(input.Options))
                && input.HeldButtons.Contains(InputCapture.GameplayActions[skill]);
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(HoldTells), name);
            var skill = typeof(Player.SkillState);
            h.Patch(AccessTools.DeclaredMethod(skill, nameof(Player.SkillState.BaseOnEnter)), postfix: Own(nameof(Begins)));
            h.Patch(AccessTools.DeclaredMethod(skill, nameof(Player.SkillState.Update)), prefix: Own(nameof(Watch)));
            h.Patch(AccessTools.DeclaredMethod(skill, nameof(Player.SkillState.HandleHoldButton)), postfix: Own(nameof(Looks)));
            // These ask by themselves, without the one above.
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.ThrowIceLance), nameof(Player.ThrowIceLance.HandleHoldButton)), postfix: Own(nameof(Looks)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseShockNova), nameof(Player.UseShockNova.HandleHoldButton)), postfix: Own(nameof(Looks)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseGraspingEarth), nameof(Player.UseGraspingEarth.HandleHoldButton)), postfix: Own(nameof(Looks)));
        }

        private static void OnSessionEnd()
        {
            System.Array.Clear(_letGo, 0, _letGo.Length);
            System.Array.Clear(_waitsSince, 0, _waitsSince.Length);
            _looked = false;
        }

        /// <summary>For the input: what the own wizard's charging arcana does.</summary>
        internal static AimOptions Of(Player own)
        {
            if (own.fsm == null || !(own.fsm.currentState is Player.SkillState skill) || !skill.isHoldSkill || skill.holdReleased || skill.skillExecuted) return 0;
            return skill.holdStarted && _looked ? AimOptions.Holds : AimOptions.WindsUp;
        }

        // The slot of another player's wizard, or -1.
        private static int CopyOf(Player.SkillState skill)
        {
            int slot = skill.parent.playerID;
            return NetManager.SessionActive && slot >= 0 && slot < _letGo.Length && slot != NetManager.OwnSlot ? slot : -1;
        }

        private static bool IsOwn(Player.SkillState skill) => skill.parent.playerID == NetManager.OwnSlot;

        private static void Begins(Player.SkillState __instance)
        {
            int slot = CopyOf(__instance);
            if (slot >= 0)
            {
                _letGo[slot] = false;
                _waitsSince[slot] = 0f;
            }
            else if (IsOwn(__instance)) _looked = false;
        }

        private static void Watch(Player.SkillState __instance)
        {
            if (!__instance.isHoldSkill) return;
            int slot = CopyOf(__instance);
            int button = __instance.skillSlot;
            if (slot >= 0 && button >= 0 && button < InputState.Skills)
                _letGo[slot] |= NetManager.RemoteInputs[slot].ReleasedButtons.Contains(InputCapture.GameplayActions[button]);
        }

        private static void Looks(Player.SkillState __instance)
        {
            int slot = __instance.isHoldSkill ? CopyOf(__instance) : -1;
            if (slot < 0)
            {
                if (IsOwn(__instance)) _looked = true;
                return;
            }
            var there = NetManager.RemoteInputs[slot].Options;
            bool down = !__instance.holdReleased, takesMore = BallNeedles.MayGetMore(__instance, slot);
            if (!HoldRule.Waits(down, there, takesMore)) _waitsSince[slot] = 0f;
            else if (_waitsSince[slot] == 0f) _waitsSince[slot] = Time.time;
            float waited = _waitsSince[slot] == 0f ? 0f : Time.time - _waitsSince[slot];
            __instance.holdReleased = HoldRule.LetsGo(down, _letGo[slot], there, waited, takesMore);
            if (HoldRule.WindsUp(there) && waited >= HoldRule.LongestWaitSec) ThrottledLog.Info("hold-over", $"[Shots] P{slot}: {__instance.skillID} lets go: its button has been up for {waited:F1} s, and its player's screen still says that it winds up");
        }
    }
}

using Chaos.AnimatorExtensions;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The own wizard says out of which cast it ran; the copies of the others run out of the same one (Network/RunOut.cs).
    [ModFeature]
    internal static class RunOuts
    {
        private static readonly AccessTools.FieldRef<Player.SkillState, float> RunAt =
            AccessTools.FieldRefAccess<Player.SkillState, float>("runThreshold");

        // Copies: the frame in which one ran out of the cast that its player's screen told, and the way it ran.
        private static readonly int[] _ranAt = new int[NetManager.MaxSlots];
        private static readonly Vector2[] _way = new Vector2[NetManager.MaxSlots];

        /// <summary>The last time the own wizard ran out of a cast. Goes with every input.</summary>
        internal static RunOut Own { get; private set; }

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.Method(typeof(Player.SkillState), "ExitToSkillOrRunOrIdle"), postfix: new HarmonyMethod(typeof(RunOuts), nameof(Left)));

        private static void OnSessionEnd()
        {
            Own = default(RunOut);
            System.Array.Clear(_ranAt, 0, _ranAt.Length);
            System.Array.Clear(_way, 0, _way.Length);
        }

        private static void Left(Player.SkillState __instance, bool __result)
        {
            if (!__result || !NetManager.SessionActive) return;
            var wizard = __instance.parent;
            if (wizard.fsm.currentStateName != "Run") return;
            int slot = wizard.playerID, skill = System.Array.IndexOf(wizard.assignedSkills, __instance);
            if (skill < 0 || slot < 0 || slot >= NetManager.MaxSlots || wizard.inputDevice == null) return;
            var cast = AttackDice.LastCast(slot, skill);
            if (slot == NetManager.OwnSlot) Own = new RunOut { Cast = cast, Way = wizard.inputDevice.GetMoveVector() };
            else if (NetManager.RemoteInputs[slot].Ran.Cast.Equals(cast))
            {
                _ranAt[slot] = Time.frameCount;
                _way[slot] = NetManager.RemoteInputs[slot].Ran.Way;
            }
        }

        /// <summary>The own wizard ran out of a cast that never was. The others would let their copy run out of the next one, which gets its name.</summary>
        internal static void NamedAgain(int slot, CastId cast)
        {
            if (slot == NetManager.OwnSlot && Own.Cast.Equals(cast)) Own = default(RunOut);
        }

        /// <summary>The stick for the copy of another player's wizard.</summary>
        internal static Vector2 Stick(int slot, Vector2 arrived, RunOut told)
        {
            if (told.Cast.Press == 0 || arrived != Vector2.zero || slot < 0 || slot >= GameController.playerScripts.Length) return arrived;
            var wizard = GameController.playerScripts[slot];
            if (wizard == null || wizard.fsm == null) return arrived;
            // The game's run state looks at the stick only in the frame after it was entered: that one turns the wizard and moves it.
            if (wizard.fsm.currentStateName == "Run") return Time.frameCount <= _ranAt[slot] + 1 ? _way[slot] : arrived;
            if (!(wizard.fsm.currentState is Player.SkillState cast)) return arrived;
            int skill = PlayerStateSync.CastingSlot(wizard);
            return skill < 0 ? arrived : told.Stick(arrived, AttackDice.LastCast(slot, skill), wizard.anim.GetAnimTime(), RunAt(cast));
        }
    }
}

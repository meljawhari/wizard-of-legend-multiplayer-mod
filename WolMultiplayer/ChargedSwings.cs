using Chaos.AnimatorExtensions;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The ice swords, the scythe, the lightning fist and others charge their last swing while the button is down (Player.NegMeleeState), and each screen went by its own clock. A
    // player let go just as the swing was charged: its ice swords burst on its own screen and never on the host's, or the other way round. So it was with 11 of 249 such swings
    // of guests, with no blow in between (playthrough-earth 2026-12-29_20-50-34, 857.9 s). Now the player's own screen says what became of it (ChargeRule), and the copies do the same.
    // The word goes with the name of the swing (SwingWays) and the bits of a held arcana, which no swing uses.
    [ModFeature]
    internal static class ChargedSwings
    {
        private static bool _ownWentOffCharged;
        private static readonly float[] _since = new float[NetManager.MaxSlots]; // the game's time

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(ChargedSwings), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.MeleeAttackState), nameof(Player.MeleeAttackState.OnEnter)), postfix: Own(nameof(Begins)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.NegMeleeState), nameof(Player.NegMeleeState.HandleHoldButton)), prefix: Own(nameof(BeforeItLooks)), postfix: Own(nameof(HasLooked)));
        }

        private static void OnSessionEnd()
        {
            _ownWentOffCharged = false;
            System.Array.Clear(_since, 0, _since.Length);
        }

        private static void Begins(Player.MeleeAttackState __instance)
        {
            if (!NetManager.SessionActive) return;
            int slot = __instance.parent.playerID;
            if (slot == NetManager.OwnSlot) _ownWentOffCharged = false;
            if (slot >= 0 && slot < _since.Length) _since[slot] = Time.time;
        }

        /// <summary>For the input: what the own wizard's swing does that can be charged.</summary>
        internal static AimOptions Of(Player own) =>
            ChargeRule.Word(own.fsm != null && own.fsm.currentState is Player.NegMeleeState swing && !swing.useBaseMAS && !swing.holdReleased, _ownWentOffCharged);

        private static ChargeRule.Verdict VerdictOf(Player.NegMeleeState swing)
        {
            int slot = swing.parent.playerID;
            if (!NetManager.SessionActive || slot < 0 || slot >= _since.Length || slot == NetManager.OwnSlot) return ChargeRule.Verdict.Game;
            ulong name = SwingWays.NameOf(slot, swing);
            if (name == 0) return ChargeRule.Verdict.Game;
            bool isThis = NetManager.IsNewestSwing(slot, name);
            return ChargeRule.Of(isThis, !isThis && NetManager.SwingTold(slot, name, out _), NetManager.HeldWord(slot),
                Time.time - _since[slot] > swing.chargeTimeStat.CurrentValue + HostsWord.PatienceSec);
        }

        // The game looks at its clock and lets go in the next frame, charged; or it lets go as the button is up. Then it shows the arm raised, or the blow.
        private static void BeforeItLooks(Player.NegMeleeState __instance, out ChargeRule.Verdict __state)
        {
            __state = VerdictOf(__instance);
            if (__state != ChargeRule.Verdict.Game) __instance.isCharged = __state == ChargeRule.Verdict.Charged;
        }

        private static void HasLooked(Player.NegMeleeState __instance, ChargeRule.Verdict __state)
        {
            if (NetManager.IsConnected && __instance.parent.playerID == NetManager.OwnSlot && __instance.holdReleased) _ownWentOffCharged = __instance.isCharged;
            if (__state != ChargeRule.Verdict.Wait && __state != ChargeRule.Verdict.Plain) return;
            __instance.isCharged = false;
            bool letsGo = __state == ChargeRule.Verdict.Plain;
            if (__instance.holdReleased == letsGo) return;
            __instance.holdReleased = letsGo;
            AnimationExtension.PlayDirectional(__instance.parent.anim, __instance.OnHoldAnimStr, -1, letsGo ? __instance.animStartTime : __instance.animHoldTime);
        }
    }
}

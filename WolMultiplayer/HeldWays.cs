using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // An arcana that is held asks for the aim in every frame until its button is up. The release carries its aim to the other screens. But whoever only taps has let go before the wizard
    // has raised its arm, and then the first look is the last one: each screen took the aim that was the newest there at that moment. An Ice Lance of a guest flew 24 degrees beside
    // the host's, whose wizard was 0.2 s behind, another threw to another side (playthrough-earth 2026-12-29_20-50-34, 447.3 and 1040.6 s): the player sees a hit that does not count.
    // Now the player's own screen says which way the arcana went as it let go. A copy lets go only by an input that no longer says "it winds up" (HoldRule), and
    // that input or one before it brings the way too, so nothing waits. Those that charge say their beats in the same byte (BallNeedles): they keep it, and only the way beside it changes.
    // Volleys name the way of each shot already (VolleyShots).
    [ModFeature]
    internal static class HeldWays
    {
        private const int FaceArgument = 4; // the game's
        private const int TheRelease = 1;   // it is told as the only step of the cast (StepWays)

        private static void Patch(Harmony h)
        {
            // After HoldTells, which decides whether a copy lets go.
            var after = new HarmonyMethod(typeof(HeldWays), nameof(LetsGo)) { priority = Priority.Last };
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), nameof(Player.SkillState.HandleHoldButton)), postfix: after);
            // These two ask by themselves, without the one above.
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.ThrowIceLance), nameof(Player.ThrowIceLance.HandleHoldButton)), postfix: after);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseCoiledVine), nameof(Player.UseCoiledVine.HandleHoldButton)), postfix: after);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.ProjectileChargeAttackState), nameof(Player.ProjectileChargeAttackState.OnEnter)), postfix: new HarmonyMethod(typeof(HeldWays), nameof(ChargeBegins)));
        }

        // Until it lets go, the way beside the beats is that of the press, not that of an earlier cast.
        private static void ChargeBegins(Player.ProjectileChargeAttackState __instance)
        {
            if (NetManager.SessionActive && __instance.parent.playerID == NetManager.OwnSlot) VolleyShots.TellRelease(TheRelease, __instance.inputVector);
        }

        private static void LetsGo(Player.SkillState __instance)
        {
            if (!__instance.isHoldSkill || !__instance.holdReleased || __instance is Player.ProjectileChainAttackState || !NetManager.SessionActive) return;
            var wizard = __instance.parent;
            int slot = wizard.playerID;
            if (slot < 0 || slot >= NetManager.MaxSlots) return;
            if (slot == NetManager.OwnSlot)
            {
                CopyFacing.ToTell(__instance.inputVector.x, __instance.inputVector.y, (int)wizard.facingDirection, out float x, out float y);
                VolleyShots.TellRelease(TheRelease, new Vector2(x, y));
            }
            else if (WayThere(slot, out var way))
            {
                float length = __instance.inputVector.magnitude;
                __instance.inputVector = way * (length > 0.01f ? length : 1f);
                wizard.FaceTarget((Vector2)wizard.transform.position + way, FaceArgument, false); // before the picture of the throw begins
            }
            else ThrottledLog.Info("release-untold", $"[Shots] P{slot}: {__instance.skillID} lets go without its player's word of its way");
            StepWays.NoteWay(slot, __instance.inputVector);
        }

        private static bool WayThere(int slot, out Vector2 way)
        {
            var input = NetManager.RemoteInputs[slot];
            way = input.ShotWay;
            return HoldRule.WayIsBesideTheBeats(input.Shot, HoldRule.IsInHand(input.Options)) || NetManager.StepTold(slot, TheRelease, out way);
        }
    }
}

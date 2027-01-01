using HarmonyLib;

namespace WolMultiplayer
{
    // The line of lightning that a Lightning Dash sends ahead grows for as long as the dash lasts, 0.15 s, and would be at its full width and strength after 0.22 s. The dash is over in a
    // step of the physics, but the line is told so only in the next frame. In a frame of 170 ms the steps in between let it grow to the end: on the guest's screen it was the strong line of a
    // whole expansion, on the host's not (spells-lightning 2026-12-29_22-27-16, 35.5 s). On the host it would even have hurt more than it should.
    // Now it stops in the step after its dash, on every screen. The second line of the upgraded dash is let go by the game, and grows on.
    [ModFeature]
    internal static class DashLine
    {
        private static readonly AccessTools.FieldRef<Player.BaseDashState, bool> IsOver = AccessTools.FieldRefAccess<Player.BaseDashState, bool>("finishedDashing");
        private static readonly AccessTools.FieldRef<Player.LightningDashState, ShockLine?> LineOf = AccessTools.FieldRefAccess<Player.LightningDashState, ShockLine?>("currentSL");

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(ShockLine), "FixedUpdate"), prefix: new HarmonyMethod(typeof(DashLine), nameof(Grows)));

        private static void Grows(ShockLine __instance)
        {
            if (!Network.NetManager.SessionActive || !(__instance.parentEntity is Player wizard) || wizard.fsm == null
                || !(wizard.fsm.currentState is Player.LightningDashState dash) || !IsOver(dash) || !ReferenceEquals(LineOf(dash), __instance)) return;
            __instance.StopLerp();
        }
    }
}

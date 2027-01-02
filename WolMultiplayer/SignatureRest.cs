using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The arcana of the signature does not rest while the meter is full, whichever came first on this screen, the cast or the full meter (SignatureStart.NeedsNoRest).
    [ModFeature]
    internal static class SignatureRest
    {
        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), nameof(Player.SkillState.StartCooldownTimer)), postfix: new HarmonyMethod(typeof(SignatureRest), nameof(Began)));

        // Arcana with charges are the host's (SkillCharges).
        private static void Began(Player.SkillState __instance)
        {
            var wizard = __instance.parent;
            if (!NetManager.IsConnected || wizard == null || __instance.cooldownRef == null || __instance.isChargeSkill || __instance.cooldownRef.Ready) return;
            if (!SignatureStart.NeedsNoRest(wizard.overdriveReady, ReferenceEquals(wizard.GetSignatureSkill(), __instance), __instance.isUltimate, wizard.overdriveForceInstead.CurrentValue)) return;
            __instance.cooldownRef.Reset(); // as Player.HandleOverdrive
            ThrottledLog.Info("signature-rest", $"[Input] P{wizard.playerID} cast {__instance.skillID} with a full meter, not as the signature: no cooldown.");
        }
    }
}

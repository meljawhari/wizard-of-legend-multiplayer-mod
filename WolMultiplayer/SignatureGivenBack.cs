using System.Collections.Generic;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Guest: a wizard used its signature on this screen, and the host's did not (frozen, stunned or fallen in that very moment). Its meter is full again a quarter of a second later, and the
    // game greeted that like one that has just been earned: sparks and the sound of a signature that is ready (moments-4 2026-12-28_19-35-15,
    // leap-signature.press.freeze.guest, both guests). The host's meter was full all the time. So it comes back without them; the glow says that it is there.
    [ModFeature]
    internal static class SignatureGivenBack
    {
        private static readonly bool[] _quiet = new bool[NetManager.MaxSlots];

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(OverdriveEffects), nameof(OverdriveEffects.Burst)), prefix: new HarmonyMethod(typeof(SignatureGivenBack), nameof(Greets)));

        private static void OnSessionEnd()
        {
            for (int slot = 0; slot < _quiet.Length; slot++) _quiet[slot] = false;
        }

        /// <summary>The host's news about the meter of this wizard. givenBack: it fills one that the host's wizard never used.</summary>
        internal static void Heard(int slot, bool givenBack) => _quiet[slot] = givenBack;

        // The third one: the signature is cast, which always shows.
        private static bool Greets(OverdriveEffects __instance, bool __2)
        {
            if (__2 || !NetManager.IsConnected || NetManager.IsHost || GameController.playerScripts is not IList<Player> wizards) return true;
            for (int slot = 0; slot < _quiet.Length && slot < wizards.Count; slot++)
            {
                if (!_quiet[slot] || wizards[slot] == null || !ReferenceEquals(wizards[slot].overdriveEffects, __instance)) continue;
                _quiet[slot] = false;
                ThrottledLog.Info("signature-back", $"[Sync] P{slot}'s signature is back without a greeting: the host's wizard never used it.");
                return false;
            }
            return true;
        }
    }
}

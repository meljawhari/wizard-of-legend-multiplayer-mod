using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The relic that heals with a full meter instead of a signature (OverdriveToHealth) also works in a stun. A guest's copy of that wizard
    // swallows a press that the host's met in a stun, so its friends saw the health and the number (the host's), but heard and saw nothing
    // of the heal itself. So the host says when its wizard healed itself like that. The stun goes on, as in the game. Out of a stun every
    // screen shows it by itself, with the press.
    [ModFeature]
    internal static class MeterHeal
    {
        private const string Sound = "Powerup";

        private static readonly ShownOnce _shown = new ShownOnce(NetManager.MaxSlots);
        private static Player? _looks; // whose meter the game is looking at

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(MeterHeal), name);
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.HandleOverdrive)), prefix: Own(nameof(Begins)), finalizer: Own(nameof(Ends)));
            yield return () => h.Patch(AccessTools.Method(typeof(Health), nameof(Health.RestoreHealth)), prefix: Own(nameof(Heals)));
        }

        /// <summary>
        /// The game looks whether this wizard's button is down for that heal. It heals in the middle of a cast as well, and no cast begins by it, so there is no word
        /// from its player to wait for (HeldCasts): a tap of under a tenth of a second healed the guest on its own screen alone, and the meter came back full
        /// (relics-3 2026-12-28_22-04-27, 39.8 s).
        /// </summary>
        internal static bool Asks(Player wizard) => ReferenceEquals(_looks, wizard) && wizard.overdriveForceInstead.CurrentValue;

        private static void Begins(Player __instance) => _looks = __instance;
        private static void Ends() => _looks = null;

        // In that look the game heals for this relic only.
        private static void Heals(Health __instance)
        {
            var wizard = _looks;
            if (wizard == null || !NetManager.SessionActive || __instance != wizard.health || wizard.playerID < 0 || wizard.playerID >= NetManager.MaxSlots) return;
            if (!NetManager.IsHost) _shown.Here(wizard.playerID, Time.unscaledTime);
            else if (wizard.fsm != null && wizard.fsm.currentStateName == "Hurt")
                PickupSyncPatch.SendEvent(PickupSyncPatch.KindMeterHeal, (byte)wizard.playerID, _ => { });
        }

        /// <summary>Guest: the host's wizard has healed itself in a stun.</summary>
        internal static void Show(Player? wizard)
        {
            if (wizard == null || NetManager.IsHost || !_shown.Told(wizard.playerID, Time.unscaledTime)) return;
            FriendSounds.Play(Sound, wizard);
            UnityEngine.Object.Instantiate(HealthPowerup.EffectPrefab, wizard.transform.position, Quaternion.identity, wizard.transform);
        }

        private static void OnSessionEnd()
        {
            _looks = null;
            _shown.Forget();
        }
    }
}

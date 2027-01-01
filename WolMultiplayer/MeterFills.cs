using System;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Relics fill or empty the signature meter at an evade, a parry, a heal, a blow taken, a shot that a shield stops, platinum, a crown's rescue or a new floor.
    // All of that happens on the host too, and the host's number of the meter comes many times a second (OwnActionPrediction.ApplyCharge). A guest that
    // counted for itself as well counted twice: the host's number with the parry in it was often there before the parry itself, so 70 became 95 and then 120, and
    // the signature glowed ready for half a second (SpentMeter.OnlyHereSec), did not come with its button and ran out with its sound. A relic that empties the meter
    // could do that to one that was half full on the host. And a shot that met a shield on the guest's screen only gave a charge that never was.
    // So on a guest none of them changes the meter of any wizard; everything else that they do stays. For the player the charge comes with the host's number,
    // as that of its own blows does.
    [ModFeature]
    internal static class MeterFills
    {
        /// <summary>The methods of the game's relics that change the meter. PatchCheck (Meters.cs) names one that is missing here.</summary>
        internal static readonly string[] Relics =
        {
            "BuffOnProjectileNegate: AddSignatureCharge", "DamageUpWithPlatCount: OnPlatDeposit", "DashInvulnerability: OnEvade", "DeathProofCrown: OnTakeDamageEvent",
            "HealOverdriveItem: OnHealEvent", "KeepSigOnDash: OnDashUse", "OverdriveDefense: OnPreShieldEvent", "OverdriveOnTakeDamage: OnTakeDamageActual",
            "OverdriveUpEmptyOnHurt: OnTakeDamageActual", "ParrySidestep: OnParry", "ParryTrio: OnParry", "SignatureOnStageLoad: OnLevelLoaded",
        };

        private const float Nobody = -1f;

        private static void Patch(Harmony h)
        {
            foreach (string relic in Relics)
            {
                string[] parts = relic.Split(new[] { ": " }, StringSplitOptions.None);
                h.Patch(AccessTools.DeclaredMethod(typeof(Item).Assembly.GetType(parts[0], true), parts[1]),
                    prefix: new HarmonyMethod(typeof(MeterFills), nameof(Before)), postfix: new HarmonyMethod(typeof(MeterFills), nameof(After)));
            }
        }

        private static void Before(Item __instance, out float __state) =>
            __state = NetManager.IsConnected && !NetManager.IsHost && __instance.parentPlayer != null ? __instance.parentPlayer.OverdriveProgress : Nobody;

        private static void After(Item __instance, float __state)
        {
            var wizard = __instance.parentPlayer;
            if (__state != Nobody && wizard != null && wizard.OverdriveProgress != __state) OwnActionPrediction.SetMeter(wizard, __state);
        }
    }
}

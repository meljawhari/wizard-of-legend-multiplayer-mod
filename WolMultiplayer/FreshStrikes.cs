using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The box with which many attacks strike is on in the prefab, and their first picture switches it off until they strike (the drill of the earth lancer and of the earth boss,
    // its stone hands, the frost mage's blast, the arrows of the frost archer). In the game an enemy makes them before the pictures of the frame are moved on, so the box never
    // is on. A guest puts its copy into the host's state after that: the box stayed on for the steps of physics at the beginning of the next frame, and the drill struck crates
    // half a second before it turned (rooms-earth-2 2026-12-29_14-25-36, 207.4 s: three sounds that the host had not). So what such an attack touches in those steps waits until
    // its first picture is there, in that same frame, and counts if the box is still on.
    [ModFeature]
    internal static class FreshStrikes
    {
        private static readonly FirstPicture<Attack, Collider2D> _fresh = new FirstPicture<Attack, Collider2D>();
        private static readonly System.Reflection.MethodInfo Touch = AccessTools.DeclaredMethod(typeof(Attack), nameof(Attack.OnTriggerEnter2D));
        private static bool _telling;

        // Before every stage that can make one.
        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(95, "attacks without a picture", () =>
            _fresh.PicturesAreThere(Time.frameCount, TouchNow));

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Attack), nameof(Attack.Awake)), postfix: new HarmonyMethod(typeof(FreshStrikes), nameof(IsMade)));
            h.Patch(Touch, prefix: new HarmonyMethod(typeof(FreshStrikes), nameof(MayTouch)));
        }

        private static void IsMade(Attack __instance)
        {
            // Without a picture nothing will switch it off.
            if (Pump.Running && NetManager.IsConnected && !NetManager.IsHost && __instance.GetComponentInParent<Animator>() != null) _fresh.Made(__instance, Time.frameCount);
        }

        private static bool MayTouch(Attack __instance, Collider2D col) => _telling || !_fresh.Waits(__instance, col);

        private static void TouchNow(Attack attack, Collider2D touched)
        {
            if (attack == null || touched == null || !attack.isActiveAndEnabled || attack.collider == null || !attack.collider.enabled) return;
            _telling = true;
            try { attack.OnTriggerEnter2D(touched); }
            finally { _telling = false; }
        }
    }
}

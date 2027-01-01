using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Blazing Combo carries along whom its first fist meets in the dash, and then throws that fist after them. On the host they are ahead of it by then, and it flies on past them until its time
    // is up. On a guest only the host's word moves them, so they were still close to the wizard: the fist met them right after the throw and burst up to 2.4 units short of the host's, and then
    // the host's burst was shown too (spells-fire 2026-12-30_20-52-59, 271.0 s; the guest's own fist in 2 of 3 runs, the host's in none). A friend's fist stood still there for the host's
    // word (FriendShots).
    // So on a guest a thrown fist passes whom it has carried, unless the host has said that its own ended there. The blow is the host's in any case.
    [ModFeature]
    internal static class CarriedByFists
    {
        private const float ForgetSec = 1f; // a fist is over 0.2 s after its cast began; the game may use it again

        private sealed class Load
        {
            public readonly List<Entity> Who = new List<Entity>();
            public float Until;
        }

        private static readonly AccessTools.FieldRef<BlazingComboProjectile, bool> Grabs = AccessTools.FieldRefAccess<BlazingComboProjectile, bool>("grabTargets");
        private static readonly Dictionary<BlazingComboProjectile, Load> _carried = new Dictionary<BlazingComboProjectile, Load>();

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(BlazingComboProjectile), "OnTargetHit"), postfix: new HarmonyMethod(typeof(CarriedByFists), nameof(Meets)));
            // Before FriendShots, which would let a friend's fist wait there.
            h.Patch(AccessTools.Method(typeof(Attack), "ExecuteAttack"), prefix: new HarmonyMethod(typeof(CarriedByFists), nameof(MayStrike)) { priority = Priority.High });
            GoneThings.Sweep(_carried, (fist, load) => fist == null || Time.time > load.Until);
        }

        private static void OnSceneLoaded(string scene) => _carried.Clear();
        private static void OnSessionEnd() => _carried.Clear();

        internal static bool IsThrown(BlazingComboProjectile fist) => !Grabs(fist);

        internal static bool Carries(BlazingComboProjectile fist, Entity who) => _carried.TryGetValue(fist, out var load) && Time.time <= load.Until && load.Who.Contains(who);

        // The game keeps a list of its own, but takes off it whoever is left behind.
        private static void Meets(BlazingComboProjectile __instance, Entity __0)
        {
            if (!IsGuest || !Grabs(__instance) || __0 == null || __0 is Destructible || __0.health == null || __0.health.ignoreGrab) return;
            if (!_carried.TryGetValue(__instance, out var load)) _carried[__instance] = load = new Load();
            if (Time.time > load.Until) load.Who.Clear();
            load.Until = Time.time + ForgetSec;
            if (!load.Who.Contains(__0)) load.Who.Add(__0);
        }

        private static bool MayStrike(Attack __instance, Collider2D __0, bool __runOriginal)
        {
            if (!__runOriginal || _carried.Count == 0 || !IsGuest || __0 == null) return true;
            var fist = __instance.GetComponentInParent<BlazingComboProjectile>();
            if (fist == null || !IsThrown(fist)) return true;
            var health = __0.GetComponent<Health>();
            if (health == null && __0.transform.parent != null) health = __0.transform.parent.GetComponent<Health>();
            if (health == null || health.entityScript == null || !Carries(fist, health.entityScript)) return true;
            Vector2 at = fist.transform.position;
            bool told = PropSync.IsToEnd(fist, out var end);
            if (FriendTouch.At(told, told ? Vector2.Distance(at, end) : 0f, told && Vector2.Dot(end - at, fist.moveVector) > 0f, passed: true) == FriendTouch.Turn.Strikes) return true;
#if DEBUG
            AutoTest.CoverageProbe.Hit("feature.CarriedByFists");
#endif
            ThrottledLog.Info("carried-by-fists", $"[Shots] a thrown fist passes {health.entityScript.name}, whom it carried here", burst: 3);
            return false;
        }
    }
}

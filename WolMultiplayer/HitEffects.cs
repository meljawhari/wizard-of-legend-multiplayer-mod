using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Guest: a spell that hits an enemy here, or an own one that hits another wizard, shows it at
    // once: sound, spark and red flash. The number waits for the host (HitNumbers), and so does the second sound of a
    // critical hit: each copy of an attack rolls that for itself, so it was heard with other blows than on the host. The same for
    // crates, icicles and the like (PropSync).
    // Health, status effects, stagger and death still come from the host.
    [ModFeature]
    internal static class HitEffects
    {
        internal struct Hit
        {
            public bool Shown;
            public Health? Outer;
            public bool Invulnerable;
            public float Shield;
        }

        private static Health? _showing;

        internal static bool Showing(Health target) => ReferenceEquals(target, _showing);

        /// <summary>A blow is being shown here ahead of the host's word.</summary>
        internal static bool ShowsOne => !ReferenceEquals(_showing, null);

        /// <summary>False: hits on enemies must be suppressed completely (EnemySyncPatch).</summary>
        internal static bool Active { get; private set; }

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(Health), nameof(Health.AnnounceTakeDamageEvent)),
                prefix: new HarmonyMethod(typeof(HitEffects), nameof(EffectsShown)));
            h.Patch(AccessTools.Method(typeof(Health), nameof(Health.TakeDamage)),
                prefix: new HarmonyMethod(typeof(HitEffects), nameof(Begin)),
                finalizer: new HarmonyMethod(typeof(HitEffects), nameof(End)));
            h.Patch(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayWithDistAndSPR)),
                prefix: new HarmonyMethod(typeof(HitEffects), nameof(MayBeHeard)));
            Active = true;
        }

        /// <summary>The second sound of a critical hit.</summary>
        internal const string CriticalSound = "ImpactPhysicalHeavy";

        // The game plays it from within TakeDamage only.
        private static bool MayBeHeard(string __0)
        {
            if (__0 != CriticalSound || !(HitNumbers.BeingHit is Health target)) return true; // no blow of this screen's: the host's word
            PropSync.HeavyHeard(target);
            // The partner's blow is not kept from its health (Begin), but whether it was critical is the host's word all the same.
            if (NetManager.IsConnected && !NetManager.IsHost && HitLooks.BossOf(target) != null) return false;
            if (NetManager.IsConnected && !NetManager.IsHost && ThingHits.Has(target)) return false; // comes with its number
            return !ReferenceEquals(target, _showing) && !PropSync.HostTellsHowHeavy(target);
        }

        private static void Begin(Health __instance, AttackInfo givenAttackInfo, Entity attackEntity,
                                  Player ___playerEntity, out Hit __state)
        {
            __state = new Hit();
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            if (__instance.GetComponent<EnemyNetId>() == null
                && !WizardHitSync.ShowsAtOnce(___playerEntity, givenAttackInfo, attackEntity)) return;
            __state = new Hit
            {
                Shown = true,
                Outer = _showing,
                Invulnerable = __instance.invulnerable,
                Shield = __instance.shieldStat.CurrentValue,
            };
            _showing = __instance;
        }

        // TakeDamage calls this between the effects and the damage, and does nothing more to a
        // target that is invulnerable.
        private static bool EffectsShown(Health __instance, AttackInfo givenAtkInfo, Entity attackEntity, Player ___playerEntity)
        {
            if (!ReferenceEquals(__instance, _showing)) return true;
            __instance.invulnerable = true;
            var puppet = __instance.GetComponent<EnemyNetId>();
            if (puppet != null)
            {
                HitLooks.HitHere(puppet, givenAtkInfo);
                WearDownGrip(__instance, givenAtkInfo, attackEntity);
            }
            else WizardHitSync.WasShown(___playerEntity, givenAtkInfo);
            return false;
        }

        // The rock of Grasping Earth crumbles with each blow that its prisoner takes, and lets go when it is worn down.
        private static void WearDownGrip(Health target, AttackInfo hit, Entity attacker)
        {
            if (target.takeDamageEventHandlers == null) return;
            foreach (var listener in target.takeDamageEventHandlers.GetInvocationList())
                if (listener.Target is GraspingEarth) ((Health.OnTakeDamageHandler)listener)(hit, attacker);
        }

        private static void End(Health __instance, Hit __state, ref bool __result)
        {
            if (!__state.Shown) return;
            _showing = __state.Outer;
            __instance.invulnerable = __state.Invulnerable;
            if (__instance.shieldStat.CurrentValue != __state.Shield) __instance.shieldStat.CurrentValue = __state.Shield;
            __result = false; // it is not dead of it
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // What an enemy throws and is no Projectile: a spat blob, a bomb, a ball of fire, an anchor. It is counted with the projectiles of the
    // same attack (EnemyShots.cs), so a guest's copy that is hit or dies before it has thrown as many throws the rest first, and what it threw
    // beyond the host's goes out. It was not counted at all: a guest's dead blob spitter spat once more, as the
    // news of its death came 5 ms after the next blob was due (rooms-air-2 2026-12-27_22-43-25, 176.2 s).
    // Only attacks that let go of the thing at once and never look at it again.
    // Not here: the bomb of an earth archer and the caltrops of an earth rogue, which a guest can throw after the attack when their place
    // comes late (GroundAims): they would count for the state after it, and a blow in that would take real ones away.
    // The boulder of an earth mage and the water bombs of the ice boss, which are held first; the blocks of the super coffin, which land with it
    // (CoffinJump); the leaps of lancers, which have steps of their own; the bombs that a frost rogue drops, which are no ThrownItem.
    [ModFeature]
    internal static class EnemyThrows
    {
        // Attack and the method in which it makes them, one or more.
        private static readonly Maker[] Makers =
        {
            new Maker(typeof(BlobSpitter.BlobSpitState), nameof(BlobSpitter.BlobSpitState.CreateThrownBlob)),
            new Maker(typeof(FlameZoneEnemy.FlameZoneAttackState), nameof(FlameZoneEnemy.FlameZoneAttackState.CreateThrownFireball)),
            new Maker(typeof(FlameLancer.FlameLancerThrownFireballState), nameof(FlameLancer.FlameLancerThrownFireballState.CreateThrownFireball)),
            new Maker(typeof(FlameArcher.FlameArcherThrowFlameState), nameof(FlameArcher.FlameArcherThrowFlameState.ExecuteSkill)),
            new Maker(typeof(FrostArcher.FrostArcherIceTrapState), nameof(FrostArcher.FrostArcherIceTrapState.ExecuteSkill)),
            new Maker(typeof(ThunderArcher.ThunderArcherThunderAnchorState), nameof(ThunderArcher.ThunderArcherThunderAnchorState.CreateThunderAnchor)),
            new Maker(typeof(EarthBoss.EarthBossPoisonBombState), nameof(EarthBoss.EarthBossPoisonBombState.ThrowBomb)),
        };

        private struct Maker
        {
            public readonly Type Attack;
            public readonly string Method;
            public Maker(Type attack, string method) { Attack = attack; Method = method; }
        }

        private static Entity? _thrower; // while one of these methods runs
        private static readonly List<ThrownItem> _thrown = new List<ThrownItem>(); // in it, so far

        private static void Patch(Harmony harmony)
        {
            foreach (var maker in Makers)
                harmony.Patch(AccessTools.DeclaredMethod(maker.Attack, maker.Method), prefix: Own(nameof(Begins)), finalizer: Own(nameof(Ends)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ThrownItem), nameof(ThrownItem.Awake)), postfix: Own(nameof(Made)));
        }

        private static HarmonyMethod Own(string name) => new HarmonyMethod(typeof(EnemyThrows), name);

        private static void Begins(object __instance, MethodBase __originalMethod)
        {
            if (NetManager.IsHost || NetManager.IsConnected)
                _thrower = AccessTools.Field(__originalMethod.DeclaringType, "parent").GetValue(__instance) as Entity;
        }

        // Counted only now: one too many can go out at once, and by now it has been thrown and recorded.
        private static void Ends()
        {
            var thrower = _thrower;
            _thrower = null;
            if (thrower != null && thrower.fsm != null && !WizardHelpers.IsOne(thrower))
                foreach (var item in _thrown) EnemyStateSync.Shot(thrower, item);
            _thrown.Clear();
        }

        private static void Made(ThrownItem __instance)
        {
            if (_thrower != null) _thrown.Add(__instance);
        }

#if DEBUG
        internal static int TakenBack; // for attack-meets
#endif

        /// <summary>Guest: the host's enemy never threw this one. It goes without landing.</summary>
        internal static void GoOut(ThrownItem item)
        {
#if DEBUG
            TakenBack++;
#endif
            if (SyncRecorder.On) SyncRecorder.ThrownTakenBack(item);
            foreach (var part in item.GetComponents<UnityEngine.MonoBehaviour>()) CastThings.Quiet(part);
            item.gameObject.SetActive(false); // its Start could still come in this frame
            UnityEngine.Object.Destroy(item.gameObject);
#if DEBUG
            AutoTest.GoneLook.At(item, item.name);
#endif
        }
    }
}

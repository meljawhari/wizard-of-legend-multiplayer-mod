using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A guest shows a blow that only the host's copy of an attack landed by the host's word, after 0.15 s in which its own copy may still land it (HitLooks, ThingHits).
    // Those count by the real time, for the number is there at once and the spark belongs to it. In the slow motion of a signature or a death they are over while the game
    // has hardly moved, so the own copy landed the blow after that, with a second spark, sound and flash. The host's word stands for that blow now: it shows nothing more
    // if it comes within the same time by the game's clock. At the usual speed both clocks say the same, and nothing changes.
    [ModFeature]
    internal static class LateBlows
    {
        private static readonly ShownHits _onEnemies = new ShownHits(HitLooks.WaitSec), _onThings = new ShownHits(HitLooks.WaitSec); // in the time of the game
        private static Health? _silent; // the one whose blow shows nothing right now
#if DEBUG
        internal static int Silent; // blows that showed nothing more, for ward-blows
#endif

        private struct Was
        {
            public bool IsSilent;
            public Health? Outer;
        }

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(Health), nameof(Health.TakeDamage)), prefix: new HarmonyMethod(typeof(LateBlows), nameof(Begin)), finalizer: new HarmonyMethod(typeof(LateBlows), nameof(End)));
            h.Patch(AccessTools.Method(typeof(Health), nameof(Health.AnnounceTakeDamageEvent)), prefix: new HarmonyMethod(typeof(LateBlows), nameof(Counts)));
        }

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _onEnemies.Clear();
            _onThings.Clear();
            _silent = null;
        }

        /// <summary>Guest: this blow of the host's is shown now, and the own copy has not landed it. heardAt: when the word of it came, in the time of the game.</summary>
        internal static void ShownByWord(int whom, bool isThing, HitLook look, float heardAt)
        {
            if (Time.time - heardAt < HitLooks.WaitSec) (isThing ? _onThings : _onEnemies).AddOnEnemy(whom, true, look.FromStatus, heardAt, element: HitLooks.ElementOf(look));
        }

        private static ShownHits? ListOf(Health health, out int whom)
        {
            whom = health.GetInstanceID();
            if (ThingHits.Has(health)) return _onThings;
            var boss = HitLooks.BossOf(health);
            var enemy = boss != null ? boss : health.GetComponent<EnemyNetId>();
            if (enemy == null) return null;
            whom = boss != null ? enemy.Id | HitLooks.OnPartner : enemy.Id;
            return _onEnemies;
        }

        // The game goes on to its spark, its sound and its flash only if the attack wants them.
        private static void Begin(Health __instance, AttackInfo givenAttackInfo, out Was __state)
        {
            __state = default(Was);
            if (_onEnemies.Count + _onThings.Count == 0 || !NetManager.IsConnected || NetManager.IsHost || givenAttackInfo == null || !givenAttackInfo.showDamageEffect) return;
            if (ListOf(__instance, out int whom)?.HasOnEnemy(whom, givenAttackInfo.isStatusEffect, Time.time, (int)givenAttackInfo.subElementType) != true) return;
            givenAttackInfo.showDamageEffect = false; // the attack's own again after the blow
            __state = new Was { IsSilent = true, Outer = _silent };
            _silent = __instance;
        }

        // Only a blow that counts stands for the host's: the same attack asks again and again while it touches somebody.
        private static void Counts(Health __instance, AttackInfo givenAtkInfo)
        {
            if (!ReferenceEquals(__instance, _silent)) return;
            if (ListOf(__instance, out int whom)?.TakeOnEnemy(whom, givenAtkInfo.isStatusEffect, Time.time, out _, (int)givenAtkInfo.subElementType) != true) return;
#if DEBUG
            Silent++;
            AutoTest.CoverageProbe.Hit("feature.LateBlows");
#endif
            ThrottledLog.Info("late-blow", $"[Hits] a blow of the own copy came after the host's had been shown ({Time.timeScale:F2} of the usual speed): no second spark", burst: 5);
        }

        private static void End(AttackInfo givenAttackInfo, Was __state)
        {
            if (!__state.IsSilent) return;
            givenAttackInfo.showDamageEffect = true;
            if (NetManager.IsConnected) _silent = __state.Outer; // else Clear has emptied it
        }
    }
}

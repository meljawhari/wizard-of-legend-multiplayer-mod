using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The last boss on a guest's screen. Between his attacks he decides what comes next, whether he can be stunned
    // now (he drops his armor, and evades), and whether he is near enough not to dash. On a guest he
    // must not: his own count of attacks is another one there, most of all for someone who came back during the fight.
    // The host's armor comes with every message about him (EnemyStateEntry.ArmorOff).
    [ModFeature]
    internal static class LastBossPuppet
    {
        private static readonly AccessTools.FieldRef<FinalBoss, Dictionary<string, ElementType>> Elements =
            AccessTools.FieldRefAccess<FinalBoss, Dictionary<string, ElementType>>("skillEleDict");
        private static readonly MethodInfo EmitElement = AccessTools.Method(typeof(FinalBoss), "EmitElement");

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(FinalBoss), "TransitionToNextState"),
                prefix: new HarmonyMethod(typeof(LastBossPuppet), nameof(NextStatePrefix)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FinalBoss.FinalBossHurtState), "ExitTransition"),
                prefix: new HarmonyMethod(typeof(LastBossPuppet), nameof(EvadePrefix)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FinalBoss.FinalBossReadyState), "OnEnter"),
                prefix: new HarmonyMethod(typeof(LastBossPuppet), nameof(TakesHisStance)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FinalBoss.FinalBossDeadState), "OnEnter"),
                prefix: new HarmonyMethod(typeof(LastBossPuppet), nameof(HostsFalls)));
        }

        private const string Outline = "_OutlineColor", OutlineInside = "_OutlineColor2";
        private static readonly AccessTools.FieldRef<Enemy, Coroutine> FadesIn = AccessTools.FieldRefAccess<Enemy, Coroutine>("armorFlashInCoroutine");
        private static bool _glowedBefore; // there is only one of him

        private static void OnSessionEnd() => _glowedBefore = false;

        private static bool Glows(FinalBoss boss) => boss.spriteRenderer.material.GetColor(Outline).a > 0f;

        private static void TakesHisStance(FinalBoss ___parent) => _glowedBefore = ___parent.spriteRenderer != null && Glows(___parent);

        // The host too goes by the time that it tells, so that both always come to the same. The game alone would also let it stay after a shorter one, if he gets up in the very frame of his fall.
        private static void HostsFalls(FinalBoss ___parent)
        {
            if (NetManager.IsHost && EnemyStateSync.IdOf(___parent.fsm) is EnemyNetId its) Falls(___parent, ___parent.fsm.previousStateName, EnemyStateSync.InMs(its.Span.Before));
        }

        /// <summary>He falls: right before that on a guest, and as it begins on the host.</summary>
        /// <param name="stoodMs">How long the host's was in the state before.</param>
        internal static void Falls(FinalBoss boss, string? before, int stoodMs)
        {
            bool formsFollow = boss.chaosMode || boss.superModeAvailable && !boss.superMode;
            if (boss.spriteRenderer == null || !(BossForms.GlowsOn(formsFollow, before, _glowedBefore, stoodMs) is bool glows)) return;
            ref var fadesIn = ref FadesIn(boss);
            if (fadesIn != null) boss.StopCoroutine(fadesIn);
            fadesIn = null!;
            var look = boss.spriteRenderer.material;
            look.SetColor(Outline, glows ? Enemy.armorCastColor : Color.clear);
            look.SetColor(OutlineInside, glows ? Enemy.armorCastColor2 : Color.clear);
            Plugin.Log.LogInfo($"[EnemySync] The last boss falls {stoodMs} ms after he took his stance: {(glows ? "he glows on" : "his glow goes out")}");
        }

        // In his first form a stun ends with two portals and him in the middle. The copy lies stunned until the host's word comes: on its own it went there a few frames earlier or later,
        // and the stream laid it back or had slid it there before, so that both portals were in the middle (playthrough-earth 2026-12-29_20-50-34, 1324.9 and 1329.9 s).
        private static bool EvadePrefix(FinalBoss ___parent)
        {
            var puppet = ___parent.chaosMode ? EnemyStateSync.PuppetOf(___parent) : null;
            if (puppet == null) return true;
            EnemyStateSync.EndState(puppet);
            return false;
        }

        private static bool NextStatePrefix(FinalBoss __instance)
        {
            var puppet = EnemyStateSync.PuppetOf(__instance);
            if (puppet == null) return true;
            EnemyStateSync.EndState(puppet);
            return false;
        }

        private static readonly AccessTools.FieldRef<FinalBoss, ChaosBarrier> Barrier = AccessTools.FieldRefAccess<FinalBoss, ChaosBarrier>("chaosBarrier");
        private static readonly AccessTools.FieldRef<FinalBoss.FinalBossChaosShieldState, NumVarStatMod> ShieldMod =
            AccessTools.FieldRefAccess<FinalBoss.FinalBossChaosShieldState, NumVarStatMod>("shieldMod");

        private static readonly MethodInfo ShowAfterDash = AccessTools.Method(typeof(FinalBoss.FinalBossDashState), "ToggleColliders");

        internal static bool HasBarrier(FinalBoss boss) => Barrier(boss) != null;

        // Before the host's state starts: he takes the armor off or on before he changes state.
        /// <param name="shield">What is left of his shield now, which can be less than when the state began.</param>
        /// <param name="first">This copy was not there before: what he dropped, he dropped earlier.</param>
        internal static void Prepare(FinalBoss boss, EnemyStateEntry entry, int shield, bool first)
        {
            // A dash that is over at once never runs here, and its end is what shows him and makes him airborne.
            if (BossForms.AfterADash(boss.superMode, entry.State)) ShowAfterDash.Invoke(boss.fsm.GetState("Dash"), new object[] { true });
            if (EnemyArmor.IsOff(boss) != entry.ArmorOff) SetArmor(boss, entry.ArmorOff, first);
            // It is off since his last great attack, but the game shows it breaking after each (attack-meets-4 2026-12-30_15-44-35, 436.4 s).
            else if (!first && entry.ArmorOff && BossForms.BreaksAgain(boss.chaosMode, boss.fsm.currentState is Boss.BossUltimateState, entry.State)) SetArmor(boss, true, false);
            else StandFirm(boss, entry.ArmorOff);
            ShowOutline(boss, entry.State);
            // Near enough to a wizard he leaves the dash out, and goes on in the same moment. Whether he was is the host's to say.
            boss.nextSkillRange = BossForms.DashRange(EnemyStateSync.LeftAtOnce(EnemyStateSync.PuppetOf(boss)!));
            if (BossForms.LacksBarrier(boss.chaosMode, entry.State, HasBarrier(boss), entry.Shield, shield)) RaiseBarrier(boss, shield);
        }

        /// <param name="quietly">Without the sight of the armor breaking.</param>
        internal static void SetArmor(FinalBoss boss, bool off, bool quietly)
        {
            // The game shows nothing in his first form, and does not take the outline away then either.
            bool firstForm = boss.chaosMode;
            if (quietly) boss.chaosMode = true;
            try { boss.AllowHurtState(off); }
            finally { boss.chaosMode = firstForm; }
            if (quietly && off && !firstForm && boss.fsm.currentStateName != BossForms.Fall) boss.SetOutlineColor(Color.clear, Color.clear);
            StandFirm(boss, off);
        }

        internal static bool LacksOutline(FinalBoss boss, string? state) =>
            BossForms.HasOutline(boss.superMode, EnemyArmor.IsOff(boss), state) && boss.spriteRenderer.material.GetColor("_OutlineColor").a <= 0f;

        /// <summary>For a guest that came after it was drawn.</summary>
        internal static void ShowOutline(FinalBoss boss, string? state)
        {
            if (LacksOutline(boss, state)) boss.SetOutlineColor(Enemy.armorCastColor, Enemy.armorCastColor2);
        }

        private static void StandFirm(FinalBoss boss, bool armorOff)
        {
            if (BossForms.StandsFirm(boss.chaosMode, armorOff)) boss.AllowKnockback(false);
        }

        // What the state that calls the shield does (OnEnter, ExecuteSkill), for a guest that came after it.
        private static void RaiseBarrier(FinalBoss boss, int shield)
        {
            Plugin.Log.LogInfo($"[EnemySync] The last boss has a shield of {shield} on the host and none here; put right");
            boss.AllowKnockback(false);
            var stat = boss.health.shieldStat;
            stat.AddMod(ShieldMod((FinalBoss.FinalBossChaosShieldState)boss.fsm.GetState(BossForms.Shielding)));
            stat.CurrentValue = shield; // could not be more than its maximum until now
            // Among his things, as in the game: his fall ends it with them. Elsewhere it went on around him in his next form, with a body of its own that no dash
            // takes away, and pushed the guest's own wizard two units along the wall (boss-sync-last1 2026-12-28_21-07-31, 20.5 s).
            var barrier = Globals.ChaosInst<ChaosBarrier>(ChaosBarrier.Prefab, boss.bossObjects, boss.transform.position);
            Barrier(boss) = barrier;
            barrier.Initialize(boss.transform, boss.health, boss);
            boss.ToggleShieldHurtBox(true); // the large one
        }

        /// <summary>The solid body that the last boss's barrier has while it is up. Null: none is.</summary>
        internal static Collider2D? BodyOfBarrier(Entity enemy)
        {
            var barrier = enemy is FinalBoss boss ? Barrier(boss) : null;
            var body = barrier != null ? barrier.GetComponentInChildren<CapsuleCollider2D>() : null;
            return body != null ? body : null;
        }

        // As FinalBossHurtState.ExitTransition does.
        internal static void ShowEvade(FinalBoss boss, Vector2 from)
        {
            Portal(from);
            Portal(boss.stageCenter);
        }

        private static void Portal(Vector2 at) => PoolManager.GetPoolItem<SpawnPortal>().Spawn(at, SpawnPortal.enemyColor, 1f, true);

        // The colours of the element, which the game shows as such an attack starts.
        internal static void ShowElement(FinalBoss boss, string state)
        {
            if (!boss.chaosMode && !boss.superMode && Elements(boss).TryGetValue(state, out var element))
                EmitElement.Invoke(boss, new object[] { element });
        }
    }
}

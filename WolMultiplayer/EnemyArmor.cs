using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The bosses, large and small, have armor: no blow stuns them until they drop it at some point of an attack, and at its end they put it on
    // again. A guest's copy runs the same attack, but two things are missing there. What the host's decides on the way (the
    // super mage ends his quick shots when there is no place to teleport to) and the very end, which the host's next state cuts
    // off. So a super mage never dropped his armor on both guests, and others stood without it for seconds (enemies-super-1 and -2,
    // 2026-12-27). Now the host says with every state message whether the armor is off, and the copy follows.
    // One that dies at that moment tells nothing any more, as a super summoner whose last minions fall with it (lightning 623.5 s). Its death says so.
    [ModFeature]
    internal static class EnemyArmor
    {
        private const string ArmorMod = "BossIgnoreMod"; // the id that Boss and MiniBoss give it

#if DEBUG
        internal static int FallsShown; // for last-moments
#endif

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(MiniBoss), nameof(MiniBoss.AllowHurtState)), prefix: new HarmonyMethod(typeof(EnemyArmor), nameof(FallsAlone)),
                    postfix: new HarmonyMethod(typeof(EnemyArmor), nameof(Falls)));
            h.Patch(AccessTools.DeclaredMethod(typeof(SuperSummoner.SuperSummonerSummonState), nameof(SuperSummoner.SuperSummonerSummonState.RemoveMinion)),
                    prefix: new HarmonyMethod(typeof(EnemyArmor), nameof(MinionLeaves)), postfix: new HarmonyMethod(typeof(EnemyArmor), nameof(LastMinionLeft)));
        }

        // Host. The super summoner's armor breaks as the last of his minions falls, and that stuns him. If it was off just then (after his blast, or stunned already), it breaks once
        // more for all to see. A guest's summoner has no minions of its own (SceneEnemySyncPatch), and off is off there: it saw nothing. The other small bosses put their
        // armor on again after each attack, and what is left of the rogue's hiding the copy does itself (LEFTTHREE).
        private static void MinionLeaves(SuperSummoner ___parent, out bool __state) => __state = NetManager.IsHost && ___parent != null && IsOff(___parent);

        // Under the same conditions the game breaks it.
        private static void LastMinionLeft(SuperSummoner ___parent, List<Entity> ___parentSummonsList, bool __state)
        {
            if (!__state || ___parentSummonsList == null || ___parentSummonsList.Count > 0 || ___parent.health.CurrentHealthValue <= 0) return;
            var netId = ___parent.GetComponent<EnemyNetId>();
            if (netId != null) netId.ArmorFellAgain = true;
        }

        // Guest: the host's is dead, and the copy only finishes its attack. In one long frame that came to where the armor breaks, which the host's
        // never did: this guest alone saw it break (attack-meets 2026-12-28_07-43-09, 261.0 s).
        private static void FallsAlone(MiniBoss __instance, bool __0, ref bool __1)
        {
            if (__0 && !__1 && !NetManager.IsHost && EnemyStateSync.DiedInArmor(__instance)) __1 = true;
        }

        // Under the same conditions the game shows it breaking. off, quietly: its first two parameters.
        private static void Falls(MiniBoss __instance, bool __0, bool __1)
        {
            if (!NetManager.IsHost || !__0 || __1 || __instance.fsm == null || __instance.fsm.currentStateName.Contains("Dead")) return;
            var netId = __instance.GetComponent<EnemyNetId>();
            if (netId != null) netId.ArmorFellAt = Time.unscaledTime;
        }

        /// <summary>Guest: the host's lost its armor just before it died. If this one has it still, it breaks here too.</summary>
        internal static void FallsBeforeDeath(Entity enemy)
        {
            if (!(enemy is MiniBoss) || enemy.health == null || IsOff(enemy)) return;
            Set(enemy, true, false);
#if DEBUG
            FallsShown++;
#endif
        }

        /// <summary>False also for an enemy that has none.</summary>
        internal static bool IsOff(Entity enemy) =>
            (enemy is MiniBoss || enemy is Boss) && enemy.health != null && enemy.health.ignoreHurtVarStat.GetModIndex(ArmorMod) < 0;

        /// <summary>Guest, right before the host's next state begins here. True: AfterState is to follow.</summary>
        internal static bool BeforeState(Entity enemy, EnemyStateEntry next, bool first)
        {
            if (ArmorWatch.GoesOnAfter(EndsOutline(enemy), next.ArmorOff, next.State))
            {
                // Else the game takes this outline for armor that breaks.
                if (!IsOff(enemy)) ((Enemy)enemy).SetOutlineColor(Color.clear, Color.clear);
                return true;
            }
            // A blow only stuns one that has lost its armor. The copy may not have come to where its own breaks, and then it broke 0.2 s into the stun.
            if (!(enemy is FinalBoss) && ArmorWatch.BreaksBefore(IsOff(enemy), next.ArmorOff, next.State)) Set(enemy, true, first);
            else if (!first && enemy is MiniBoss && ArmorWatch.BreaksAgain(IsOff(enemy), next.BreaksArmorAgain, next.State)) Set(enemy, true, false);
            // The last boss's comes with the state (LastBossPuppet.Prepare).
            if (!(enemy is FinalBoss) && ArmorWatch.EndsWith(IsOff(enemy), next.ArmorOff, next.State)) Set(enemy, false, false);
            return false;
        }

        internal static void AfterState(Entity enemy) => Set(enemy, false, false);

        // The only one of the attacks that change the armor. The others draw no outline of their own (usePowerUpEffect, disablePowerUpEffect).
        private static bool EndsOutline(Entity enemy) => enemy is MiniBoss && enemy.fsm.currentState is MiniBoss.MiniBossRegenState;

        /// <summary>Guest, every frame.</summary>
        internal static void Follow(EnemyNetId copy, EnemyStateEntry news, float now)
        {
            var enemy = copy.Entity;
            if (!(enemy is MiniBoss || enemy is Boss) || enemy.health == null || copy.HostDead) return;
            copy.HostArmorOff = news.ArmorOff;
            var fix = copy.Armor.Step(IsOff(enemy), news.ArmorOff, news.StateSeq == copy.AppliedSeq, copy.Late, now);
            if (fix != ArmorFix.None) PutRight(copy, news, fix);
            enemy.health.flashRedOnHit = ArmorWatch.ColoursABlow(IsOff(enemy), news.ArmorOff);
        }

        private static void PutRight(EnemyNetId copy, EnemyStateEntry news, ArmorFix fix)
        {
            var enemy = (Enemy)copy.Entity;
            ThrottledLog.Info("armor", $"[Armor] {enemy.GetType().Name} {copy.Id} in {news.State}: {(news.ArmorOff ? "off" : "on")}, as on the host");
            Set(enemy, news.ArmorOff, fix == ArmorFix.Quietly);
            // The game does both together when his last quick shot is over.
            if (news.ArmorOff && enemy.fsm.currentState is SuperMage.SuperMageQuickShotState) enemy.anim.Play("Idle");
        }

        private static void Set(Entity enemy, bool off, bool quietly)
        {
            if (enemy is MiniBoss small) small.AllowHurtState(off, quietly, false);
            else if (enemy is FinalBoss last) LastBossPuppet.SetArmor(last, off, quietly);
            else ((Boss)enemy).AllowHurtState(off); // shows nothing
        }
    }
}

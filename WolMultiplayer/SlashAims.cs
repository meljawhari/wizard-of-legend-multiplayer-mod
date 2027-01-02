using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // As its attack begins, a rogue, a lancer or one of their super kinds turns its slash towards where the wizard is at this moment, and a poison
    // plant picks its shot so. A guest's begins about a tenth of a second later, and beside the enemy a step of the wizard turns that far:
    // by more than 15 degrees for 122 of 413 slashes of lancers in the kept recordings, reckoned from where the bodies stood.
    // These four look for themselves and do not ask UpdateTargetVector, so OtherTargets never saw them. The host tells its way like any other aim.
    // A chaos minion springs back with each shot, and beside an enemy that a blow had flung its next one went 22 degrees another way
    // (spells-chaos 2026-12-28_07-10-15, 197.2 s). The minions of a summoner aim once too, as their attack begins: the bolt of a lightning minion went 31 and 24
    // degrees another way on two guests and burnt a pillar there (playthrough-loop 2026-12-28_13-56-09, 2020.6 s). So all minions ask that shoot or dash;
    // the earth minion comes down on the wizard later.
    // The orbs of a summoner aim once as well, as they begin to charge up: one flies along its line, the other lets a fireball go that way. A guest whose game
    // had stood still for a moment showed the line 52 degrees off (playthrough-fire 2026-12-28_07-20-45, 967.0 s). A super summoner gives the first
    // sort its way, and only the host does that.
    // A lightning minion, a wizard's or a summoner's, walks up to its target as its attack begins, unless it is near and sees it. The game begins the attack only
    // when both are so. A copy asked anew, about a wizard who stood 0.14 units elsewhere on that screen, and as it stays where the host has it, it never arrived:
    // no mark on the floor and no lightning, only the hurt. It struck 1.2 s later by itself (enemies-thunder 2026-12-28_15-12-02, 111.2 s, guest in slot 2).
    [ModFeature]
    internal static class SlashAims
    {
        private static readonly MethodInfo Normalized = AccessTools.PropertyGetter(typeof(Vector3), nameof(Vector3.normalized));
        private static readonly MethodInfo Normalized2 = AccessTools.PropertyGetter(typeof(Vector2), nameof(Vector2.normalized));

        internal static readonly Type[] States =
        {
            typeof(Enemy.AttackStateRotational), typeof(Rogue.RogueAttackState), typeof(SuperLancer.SuperLancerHundredLanceState), typeof(PoisonPlant.PoisonPlantAttackState)
        };

        private static void Patch(Harmony h)
        {
            var asks = new HarmonyMethod(typeof(SlashAims), nameof(AsksHost));
            foreach (var state in States) h.Patch(AccessTools.DeclaredMethod(state, nameof(PoisonPlant.PoisonPlantAttackState.OnEnter)), transpiler: asks);
            foreach (var state in new[] { typeof(ChaosMinion.ChaosMinionAttackState), typeof(LightningMinion.LightningMinionAttackState), typeof(WindMinion.WindMinionAttackState) })
                h.Patch(AccessTools.DeclaredMethod(state, nameof(WindMinion.WindMinionAttackState.OnEnter)), transpiler: asks);
            // These note only the place.
            foreach (var state in new[] { typeof(FireMinion.FireMinionAttackState), typeof(WaterMinion.WaterMinionAttackState) })
                h.Patch(AccessTools.DeclaredMethod(state, nameof(WaterMinion.WaterMinionAttackState.OnEnter)), postfix: new HarmonyMethod(typeof(SlashAims), nameof(HostsPlaceOfMinion)));
            h.Patch(AccessTools.DeclaredMethod(typeof(BasicMinion), nameof(BasicMinion.MoveToTargetOrFollowPath)), prefix: new HarmonyMethod(typeof(SlashAims), nameof(WalksUp)));
            h.Patch(AccessTools.DeclaredMethod(typeof(OrbShootFamiliar.OrbShootAttackState), nameof(OrbShootFamiliar.OrbShootAttackState.OnEnter)), transpiler: asks);
            h.Patch(AccessTools.DeclaredMethod(typeof(OrbChargeFamiliar.OrbChargeAttackState), nameof(OrbChargeFamiliar.OrbChargeAttackState.OnEnter)),
                prefix: new HarmonyMethod(typeof(SlashAims), nameof(TakesHostsWay)), postfix: new HarmonyMethod(typeof(SlashAims), nameof(TellsItsWay)));
        }

        // Each works out one direction, and only this one.
        private static IEnumerable<CodeInstruction> AsksHost(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            int changed = 0;
            foreach (var instruction in instructions)
            {
                yield return instruction;
                bool flat = Normalized2.Equals(instruction.operand);
                if (!flat && !Normalized.Equals(instruction.operand)) continue;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(SlashAims), flat ? nameof(HostsWayOfMinion) : nameof(HostsWay)));
                changed++;
            }
            if (changed != 1) throw new InvalidOperationException($"{original.DeclaringType.Name}.{original.Name} works out {changed} directions");
        }

        private static BasicMinion? MinionOf(object state) =>
            state is State<ChaosMinion> chaos ? chaos.parent : state is State<LightningMinion> bolt ? bolt.parent : (state as State<WindMinion>)?.parent;

        private static Vector2 HostsWayOfMinion(Vector2 way, object state) => WayOfMinion(way, MinionOf(state)!);

        private static Vector2 WayOfMinion(Vector2 way, BasicMinion minion)
        {
            if (!NetManager.SessionActive || way == Vector2.zero) return way;
            bool wizards = WizardHelpers.IsOne(minion);
            if (NetManager.IsHost)
            {
                if (wizards) EnemyStateSync.HostStrikesTowards(minion, way);
                else EnemyStateSync.HostPoints(minion, way);
            }
            else if (wizards ? EnemyStateSync.HostStruckTowards(minion, out var hosts) : EnemyStateSync.HostPointed(minion, out hosts)) return hosts;
            return way;
        }

        // Of all attacks only a lightning minion's asks this.
        private static bool WalksUp(BasicMinion __instance, ref bool __result)
        {
            if (!(__instance.fsm?.currentState is LightningMinion.LightningMinionAttackState) || EnemyStateSync.PuppetOf(__instance) == null) return true;
            __result = true; // the host's has arrived
            return false;
        }

        // It shoots there from its body, in its first step or after its wind-up.
        private static void HostsPlaceOfMinion(BasicMinion ___parent, ref Vector2 ___targetPosition)
        {
            Vector2 from = ___parent.hurtBoxTransform.position, way = ___targetPosition - from;
            var hosts = WayOfMinion(way.normalized, ___parent);
            if (NetManager.IsConnected && !NetManager.IsHost) ___targetPosition = from + hosts * way.magnitude;
        }

        // The game itself goes by a way that is given before it looks for one.
        private static void TakesHostsWay(OrbChargeFamiliar ___parent)
        {
            if (NetManager.IsConnected && !NetManager.IsHost && EnemyStateSync.HostPointed(___parent, out var aim)) ___parent.attackVector = aim;
        }

        private static void TellsItsWay(OrbChargeFamiliar ___parent, Vector3 ___targetVector)
        {
            if (NetManager.IsHost && ___targetVector != Vector3.zero) EnemyStateSync.HostPoints(___parent, ___targetVector);
        }

        private static Vector3 HostsWay(Vector3 way, object state)
        {
            if (MinionOf(state) is BasicMinion minion) return WayOfMinion((Vector2)way, minion);
            Enemy enemy = state is State<Enemy> usual ? usual.parent : state is State<OrbShootFamiliar> orb ? orb.parent : ((State<PoisonPlant>)state).parent;
            if (NetManager.IsHost)
            {
                // The super lancer's skill has told its aim already, for the lances that follow. A guest's slash goes by the same.
                if (!(state is Enemy.SkillState) && way != Vector3.zero) EnemyStateSync.HostPoints(enemy, way);
                return way;
            }
            if (!NetManager.IsConnected || !EnemyStateSync.HostPointed(enemy, out var aim)) return way;
            if (Vector2.Angle(way, aim) > 10f) ThrottledLog.Info("slash-aim", $"[EnemySync] {enemy.name} strikes the way it does on the host.");
            return aim;
        }
    }
}

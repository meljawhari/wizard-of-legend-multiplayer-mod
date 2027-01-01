using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Some attacks of bosses aim anew at each beat of their clock: the rows of pillars of the earth boss, the balls, beams and coils of the last boss, the drum and the orbs of the
    // lightning boss. The host's word of where it aimed (EnemyStateSync.HostAims) is here some hundredths of a second before the copy's beat. On a line that loses one message in
    // twenty it was not: the copy aimed at a wizard that a blow was just throwing past the boss, 10 degrees beside the host's, and the row ended 2.5 units away
    // (fault-lossy-5 2026-12-30_00-18-43, 77.5 s).
    // So the copy waits a moment for the word, as the air boss does between his dashes (BossAimPlaces.MayAim). The game's clock counts its beats, so none is lost by that.
    // Not for a beat that does not aim: the corners in the strongest attack of the lightning boss.
    // The air boss's slide with three twisters was left out at first: it does not pick, it only looks where the wizard's body is. After a frame of 82 ms on the host the copy threw
    // its third 47 ms before the host did, at where the wizard stood on its own screen and 0.9 units beside (attack-meets-2 2027-01-01_04-38-49, 164.3 s).
    // Two things of the attack went on meanwhile, and both wait now too:
    // - The lightning boss's partner dashes to each orb by a clock of her own and lets it go off where it is. An orb thrown late was still on its way: the strike came up to 9.4 units
    //   beside the host's (attack-meets-2 2026-12-30_08-26-54, 60.3 s). She comes as long after the throw as on the host.
    // - The game holds the last boss's arm back until his windup is over. Then it swung while the first throw still waited (91.0 s).
    [ModFeature]
    internal static class AimsAnew
    {
        private static readonly MethodInfo Beat = AccessTools.Method(typeof(ChaosStopwatch), "CheckInterval");

        // tools/PatchCheck/Aiming.cs asks whether every such attack is here.
        private static readonly Type[] States =
        {
            typeof(AirBoss.AirBossTwisterSlideState), typeof(EarthBoss.EarthBossEarthPillarState), typeof(FinalBoss.FinalBossChaosBallState), typeof(FinalBoss.FinalBossChaosBeamState),
            typeof(FinalBoss.FinalBossChaosGrabState), typeof(LightningBoss.LightningBossThunderDrumState), typeof(LightningBoss.LightningBossTeleStrikeState)
        };

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            foreach (var state in States)
            {
                var one = state;
                yield return () => h.Patch(AccessTools.DeclaredMethod(one, "ExecuteSkill"), transpiler: new HarmonyMethod(typeof(AimsAnew), nameof(AsksForTheWord)));
            }
        }

        // The first clock that each of them asks is the one of its aims.
        private static IEnumerable<CodeInstruction> AsksForTheWord(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            int beats = 0;
            foreach (var instruction in instructions)
            {
                if (Beat.Equals(instruction.operand))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(AimsAnew), beats++ == 0 ? nameof(BeatWithTheWord) : nameof(DashToTheOrb));
                }
                yield return instruction;
            }
            // A second clock goes by what the first one made, so it has to wait with it.
            int known = original.DeclaringType == typeof(LightningBoss.LightningBossTeleStrikeState) ? 2 : 1;
            if (beats != known) throw new InvalidOperationException($"{original.DeclaringType.Name}.{original.Name} asks {beats} clocks, not {known}");
        }

        private static StopwatchState BeatWithTheWord(int clock, bool takes, Boss.BossSkillState state)
        {
            if (IsToWait(clock, state))
            {
                if (state is FinalBoss.FinalBossChaosGrabState || state is FinalBoss.FinalBossChaosBallState) HoldBack(state);
                return StopwatchState.Running;
            }
            var beat = ChaosStopwatch.CheckInterval(clock, takes);
            if (beat == StopwatchState.Ready && PuppetHere(state) is EnemyNetId puppet) puppet.AimedIn = puppet.AppliedSeq;
            return beat;
        }

        // As the game does until the windup is over: only before the first throw of the attack.
        private static void HoldBack(Enemy.SkillState state)
        {
            if (PuppetHere(state) is EnemyNetId puppet && puppet.AimedIn != puppet.AppliedSeq) state.WindupUpdate();
        }

        private static EnemyNetId? PuppetHere(Enemy.SkillState state) =>
            NetManager.IsConnected && !NetManager.IsHost && state.parent is Boss boss ? EnemyStateSync.PuppetOf(boss) : null;

        private const float DashAfterSec = 0.5f, LifeSec = 5f; // the game's: her clock begins so much after that of the orbs; how long an orb lives
        private const float FrameSec = 0.01f;                  // the two clocks are read in whole frames; an orb flies up to half a unit in one

        private static readonly AccessTools.FieldRef<LightningBoss.LightningBossTeleStrikeState, List<ShockBurstOrb>> Orbs =
            AccessTools.FieldRefAccess<LightningBoss.LightningBossTeleStrikeState, List<ShockBurstOrb>>("orbList");
        private static readonly AccessTools.FieldRef<LightningBoss.LightningBossTeleStrikeState, bool> AllThrown =
            AccessTools.FieldRefAccess<LightningBoss.LightningBossTeleStrikeState, bool>("orbCompleted");
        private static readonly AccessTools.FieldRef<ShockBurstOrb, ChaosQuickStopwatch> Life = AccessTools.FieldRefAccess<ShockBurstOrb, ChaosQuickStopwatch>("lifeStopwatch");

        private static StopwatchState DashToTheOrb(int clock, bool takes, Boss.BossSkillState state) =>
            IsOrbLate((LightningBoss.LightningBossTeleStrikeState)state) ? StopwatchState.Running : ChaosStopwatch.CheckInterval(clock, takes);

        private static bool IsOrbLate(LightningBoss.LightningBossTeleStrikeState state)
        {
            if (state.isUltimate || PuppetHere(state) == null) return false;
            var orbs = Orbs(state);
            if (orbs.Count == 0) return !AllThrown(state);
            return orbs[0] != null && LifeSec - ChaosStopwatch.GetRemainingTime(Life(orbs[0]).ID) < DashAfterSec - FrameSec;
        }

        private static bool IsToWait(int clock, Boss.BossSkillState state)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || state is LightningBoss.LightningBossTeleStrikeState { isUltimate: true }) return false;
            if (!(((Enemy.SkillState)state).parent is Boss boss) || !(EnemyStateSync.PuppetOf(boss) is EnemyNetId puppet)) return false;
            return puppet.AimWait.GoesOn(ChaosStopwatch.GetRemainingCharges(clock) > 0, EnemyStateSync.HasNextAim(puppet) || EnemyTarget.NobodyStands(), Time.unscaledTime);
        }
    }
}

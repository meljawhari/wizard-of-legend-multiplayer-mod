using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The last boss and the lightning boss aim up to 4 units ahead of a wizard, the way it moves. The game looks only at
    // the direction, so the last bit of a glide counts like a run. On a guest's screen a wizard follows the
    // host's positions and has no such speed, and the attack went elsewhere. So a guest takes the direction from
    // the host: the one its boss saw when it aimed (EnemyState), because a blow just after that turns it round. Has that
    // not come yet, the last one of PlayerState.
    [ModFeature]
    internal static class AimAhead
    {
        private static void Patch(Harmony h)
        {
            var transpiler = new HarmonyMethod(typeof(AimAhead), nameof(AskHost));
            foreach (var aim in new[]
            {
                AccessTools.DeclaredMethod(typeof(FinalBoss), nameof(FinalBoss.GetTrackingVector)), // coil, beam, spear, eraser
                AccessTools.DeclaredMethod(typeof(FinalBoss.FinalBossSuperClusterState), nameof(FinalBoss.FinalBossSuperClusterState.OnEnter)),
                AccessTools.DeclaredMethod(typeof(LightningBoss), nameof(LightningBoss.GetTrackingPosition))
            })
                h.Patch(aim, transpiler: transpiler);
        }

        private static IEnumerable<CodeInstruction> AskHost(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var speed = AccessTools.PropertyGetter(typeof(Rigidbody2D), "velocity");
            int changed = 0;
            foreach (var instruction in instructions)
            {
                if (speed.Equals(instruction.operand))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(AimAhead), nameof(VelocityOf));
                    changed++;
                }
                yield return instruction;
            }
            if (changed != 1) throw new InvalidOperationException($"{original.DeclaringType.Name}.{original.Name} asks for {changed} speeds");
        }

        // aims: the boss, or his state. The game makes the length 1 afterwards.
        private static Vector2 VelocityOf(Rigidbody2D body, object aims)
        {
            var boss = aims as Boss ?? (Boss)((Enemy.SkillState)aims).parent;
            if (NetManager.IsHost) EnemyStateSync.HostAimsAhead(boss, Heading.Of(body.velocity.x, body.velocity.y));
            var wizard = NetManager.IsConnected && !NetManager.IsHost ? body.GetComponent<Player>() : null;
            if (wizard == null) return body.velocity;
            var puppet = EnemyStateSync.PuppetOf(boss);
            if (puppet == null || !EnemyStateSync.HostAim(puppet, EnemyTarget.NobodyStands(), out _, out byte heading))
            {
                if (!PlayerStateSync.HasStreamPos[wizard.playerID]) return body.velocity;
                heading = PlayerStateSync.LastHeading[wizard.playerID];
            }
            Heading.Read(heading, out float x, out float y);
            return new Vector2(x, y);
        }
    }
}

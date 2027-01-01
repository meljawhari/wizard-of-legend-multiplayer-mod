using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // One attack goes one way or another by how far away a wizard is, late in the attack, and no word of the host reached it (found by reading, package DISTANCEASKS):
    //   a thunder rogue whose stab has met a wizard stabs three times more, 0.15 s apart, each time only if that wizard is within 5 units. It asks the wizard's body, and an own one that
    //     dashes away is up to four units ahead of the host's here: the host's rogue struck and hurt, and the guest saw no lightning.
    // The host says of each stab to which side it looks (EnemyPictures), and of one that it left out that there was none, before the copy comes to it: the copy does the same. Without that word it measures to where the
    // host has the wizard.
    // All others that ask for a distance: coverage/distances.tsv, each with why the screens agree.
    [ModFeature]
    internal static class AsksDistance
    {
        private static readonly byte StabPicture = NameOf("StabUp");

        private static readonly byte LeftOut = (byte)~StabPicture; // the host says it in place of a picture: this stab was none
        private const float Reach = 5f; // the game's

        private static byte NameOf(string picture)
        {
            PictureSides.Split(picture, out _, out byte name);
            return name;
        }

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(ThunderRogue.ThunderRogueTeleStrikeState), "AttackTarget"), transpiler: new HarmonyMethod(typeof(AsksDistance), nameof(StabAsks)));
        }

        private static IEnumerable<CodeInstruction> StabAsks(IEnumerable<CodeInstruction> instructions) =>
            After(instructions, "SqrMagnitude", new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_3), new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(AsksDistance), nameof(ToStab))));

        private static IEnumerable<CodeInstruction> After(IEnumerable<CodeInstruction> instructions, string asked, params CodeInstruction[] then)
        {
            int changed = 0;
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (!(instruction.operand is MethodInfo called) || called.Name != asked || called.DeclaringType != typeof(Vector2)) continue;
                foreach (var one in then) yield return one;
                changed++;
            }
            if (changed != 1) throw new InvalidOperationException($"an attack asks {changed} times for its distance ({asked})");
        }

        private static float ToStab(float here, ThunderRogue.ThunderRogueTeleStrikeState strike, int number)
        {
            int picture = number + 1; // 0 is the one as the move ends
            if (NetManager.IsConnected && NetManager.IsHost && here > Reach * Reach && EnemyStateSync.StateNumber(strike.parent.fsm, out int id, out byte state))
                NetManager.SendMsg(MsgType.PictureSide, PictureSideWire.Write(new PictureSide { Enemy = (ushort)id, State = state, Number = (byte)picture, Name = LeftOut }));
            var copy = EnemyStateSync.PuppetOf(strike.parent);
            if (copy == null) return here;
            bool? told = copy.AppliedSeq < 0 ? null
                : copy.Pictures.Knows(copy.AppliedSeq, picture, StabPicture, Time.unscaledTime) ? true
                : copy.Pictures.Knows(copy.AppliedSeq, picture, LeftOut, Time.unscaledTime) ? false : (bool?)null;
            float? hosts = null;
            if (Struck(strike) is Player wizard && wizard.playerID >= 0 && wizard.playerID < NetManager.MaxSlots && PlayerStateSync.HasStreamPos[wizard.playerID])
                hosts = (PlayerStateSync.LastStreamPos[wizard.playerID] - (Vector2)strike.parent.transform.position).sqrMagnitude;
            return AskedDistance.OfStab(told, here, hosts);
        }

        private static readonly AccessTools.FieldRef<ThunderRogue.ThunderRogueTeleStrikeState, Entity> Struck =
            AccessTools.FieldRefAccess<ThunderRogue.ThunderRogueTeleStrikeState, Entity>("hitEntity");
    }
}

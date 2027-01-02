using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Bursts and sounds that the picture of a death lets off, and not the code of the state "Dead": nothing in the game calls these methods. On a guest they come from where the host's died
    // (Network/DeathPlace.cs). tools/PatchCheck/PictureCalls.cs has every other method of an enemy or helper that only a picture calls, with the reason why it needs nothing here.
    [ModFeature]
    internal static class DeathPictures
    {
        internal static readonly Dictionary<Type, string> Marks = new Dictionary<Type, string>
        {
            { typeof(WaterMinion), "PlayDeadEffects" },
            { typeof(ThunderZoneEnemy), "EmitDestroyEffects" },
        };

        private static void Patch(Harmony h)
        {
            foreach (var mark in Marks)
                h.Patch(AccessTools.DeclaredMethod(mark.Key, mark.Value), prefix: new HarmonyMethod(typeof(DeathPictures), nameof(StandsThere)),
                    finalizer: new HarmonyMethod(typeof(DeathPictures), nameof(StepsBack)));
        }

        private static void StandsThere(Entity __instance, out Vector3? __state)
        {
            __state = null;
            var puppet = NetManager.SessionActive ? EnemyStateSync.PuppetOf(__instance) : null;
            if (puppet == null || !puppet.HostDead || !puppet.DiedThere.Counts(Time.frameCount, out float x, out float y)) return;
            var body = __instance.transform;
            __state = body.position;
            body.position = new Vector3(x, y, body.position.z);
        }

        // The body itself glides to where the host's lies.
        private static void StepsBack(Entity __instance, Vector3? __state)
        {
            if (__state is Vector3 stood) __instance.transform.position = stood;
        }
    }
}

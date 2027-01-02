using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Guest: some sounds and looks of an enemy belong to its picture, and where a blow or a death ends the copy's attack before that, the mod makes them (EnemyStateSync.SoundsOfThePicture,
    // MimicBite). A blow puts another picture on. But a mimic has none for its death: the bite's went on, came to its moment right after, and the mimic bit twice
    // (last-shots-3 2026-12-31_01-38-45, Mimic-bite-killed). So what the mod has made the picture does not make again in the same state.
    [ModFeature]
    internal static class PictureTwice
    {
        private struct Part
        {
            internal Type Type;
            internal string Method;
        }

        /// <summary>The bite says by itself whether it came, so it is not looked for with the others.</summary>
        internal const string Bite = "PlayChompEffect";

        // All that the mod makes in place of a picture: whoever adds one here has it looked for and kept from coming twice.
        private static readonly Part[] Parts =
        {
            new Part { Type = typeof(MecanimEvents), Method = nameof(MecanimEvents.PlayAudioWithDistance) },
            new Part { Type = typeof(SuperCoffin), Method = nameof(SuperCoffin.StompEffect) },
            new Part { Type = typeof(SuperCoffin), Method = nameof(SuperCoffin.CatchBlock) },
            new Part { Type = typeof(LightningBoss), Method = nameof(LightningBoss.DropHammerEffect) },
            new Part { Type = typeof(MimicEnemy), Method = Bite },
        };

        private static bool _making;

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            foreach (var part in Parts)
            {
                var method = AccessTools.DeclaredMethod(part.Type, part.Method);
                yield return () => h.Patch(method, prefix: new HarmonyMethod(typeof(PictureTwice), part.Type == typeof(MecanimEvents) ? nameof(MaySound) : nameof(MayShow)));
            }
        }

        internal static bool IsOne(string method) => method != Bite && Array.Exists(Parts, part => part.Method == method);

        /// <summary>The mod makes this in place of the picture of that copy.</summary>
        internal static void Make(EnemyNetId copy, string what, string sound, Action make)
        {
            copy.OfPicture.Made(copy.AppliedSeq, what + sound);
            _making = true;
            try { make(); }
            finally { _making = false; }
        }

        private static bool MaySound(MecanimEvents __instance, string __0) => May(__instance, "PlayAudioWithDistance", __0);
        private static bool MayShow(Component __instance, MethodBase __originalMethod) => May(__instance, __originalMethod.Name, "");

        private static bool May(Component of, string what, string sound)
        {
            if (_making || !NetManager.IsConnected || NetManager.IsHost) return true;
            var copy = of.GetComponentInParent<EnemyNetId>();
            if (copy == null || !copy.OfPicture.WasMade(copy.AppliedSeq, what + sound)) return true;
            ThrottledLog.Info("picture-twice", $"[EnemySync] {what} {sound} of {of.name} had been made for its picture already");
            return false;
        }
    }
}

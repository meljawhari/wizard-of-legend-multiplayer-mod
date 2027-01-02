using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// For the recorder: an effect that goes with the hand of an enemy is written down one picture after it began, where the hand is then. A guest's copy goes over to the
    /// host's state after all updates of a frame, so what the state hangs on a hand begins at the hand of the picture before, perhaps to the other side: the game turns body and hand
    /// in its next update, and the effect goes with them. The place of its beginning was written down, and the ice of a frost knight's shield stood 1.6 units beside the host's in the
    /// recordings, which nobody saw (clear-view-4p 2027-01-01_19-47-57, 44.4 s). What hangs on the body itself does not change its side and is written at once.
    /// </summary>
    internal static class HandEffects
    {
        private struct One
        {
            internal Component Effect;
            internal string Name;
            internal Transform Hand;
            internal ParticleSystem? Particles;
            internal int Frame;
        }

        private const float AtTheHand = 0.1f; // else it is somewhere of its own
        private static readonly List<One> _waiting = new List<One>();

        // Whom an effect goes with, by the name that the game gives that. PatchCheck (Placing.cs) finds a hooked effect that is missing here.
        private static readonly AccessTools.FieldRef<IcicleFormEffect, Transform> IceGoesWith = AccessTools.FieldRefAccess<IcicleFormEffect, Transform>("parentTrans");
        private static readonly AccessTools.FieldRef<VortexParticleEffect, Transform> VortexGoesWith = AccessTools.FieldRefAccess<VortexParticleEffect, Transform>("parentTrans");
        private static readonly AccessTools.FieldRef<PowerUpEffect, Transform> GlowGoesWith = AccessTools.FieldRefAccess<PowerUpEffect, Transform>("parentTransform");

        private static Transform? GoesWith(Component effect) => effect switch
        {
            ParticleEffect particles => particles.followTransform,
            IcicleFormEffect ice => IceGoesWith(ice),
            VortexParticleEffect vortex => VortexGoesWith(vortex),
            PowerUpEffect glow => GlowGoesWith(glow),
            FollowTransform other => other.followTransform,
            _ => null
        };

        internal static bool Waits(Component effect, string name, Vector3 at, ParticleSystem? particles)
        {
            var hand = GoesWith(effect);
            if (hand == null || (hand.position - at).sqrMagnitude > AtTheHand * AtTheHand) return false;
            var enemy = hand.GetComponentInParent<Enemy>();
            if (enemy == null || hand != enemy.leftHandTrans && hand != enemy.rightHandTrans) return false;
            _waiting.Add(new One { Effect = effect, Name = name, Hand = hand, Particles = particles, Frame = Time.frameCount });
            return true;
        }

        /// <summary>After all updates and animators of a frame.</summary>
        internal static void Tick()
        {
            for (int i = 0; i < _waiting.Count; i++)
            {
                var one = _waiting[i];
                if (one.Frame == Time.frameCount) continue;
                _waiting.RemoveAt(i--);
                if (one.Effect == null) continue; // the scene is gone
                var at = (one.Hand != null ? one.Hand : one.Effect.transform).position;
                SyncRecorder.EffectSeen(one.Effect, one.Name, at, one.Particles);
            }
        }

        internal static void Clear() => _waiting.Clear();
    }
}

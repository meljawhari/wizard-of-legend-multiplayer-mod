using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer
{
    // A lasting effect of the game (a field, an aura, a trail, the glow of health that comes back) is of a pool, and goes on until somebody stops it: the state that began it, as it is left, or
    // the next floor, which stops all. The game itself takes a wizard away only with its floor. The mod takes one away in the middle of a floor or a round, with whoever left, and an enemy
    // that the host's has no more: no state is left then, and what it had lit would lie there until the next floor. So this goes out with them.
    internal static class LeftLit
    {
        private static readonly AccessTools.FieldRef<ParticleEffect, bool> Plays = AccessTools.FieldRefAccess<ParticleEffect, bool>("playing");

        /// <summary>Just before it is destroyed: what follows it, and what its state holds.</summary>
        internal static void GoesOutWith(Entity entity)
        {
            var body = entity.transform;
            foreach (var effect in UnityEngine.Object.FindObjectsOfType<ParticleEffect>())
                if (Plays(effect) && effect.followTransform != null && effect.followTransform.IsChildOf(body)) effect.Stop();

            object? state = entity.fsm?.currentState;
            if (state != null) CastThings.StopHeldBy(state);
        }
    }
}

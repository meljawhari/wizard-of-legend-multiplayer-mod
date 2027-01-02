using System;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The bodies of enemies are solid. A boss that dashes takes the wizards in its way along, five units and more, without
    // a hit. A guest's copy of the boss pushes nobody (EnemyStateSync.RunState), so the own wizard stood still for a quarter
    // of a second and then jumped the whole way (fault-lossy-5, 2026-12-27: 5.8 and 3.5 units). Now the host says in
    // PlayerState that the wizard is being pushed, and the own one goes along (OwnActionPrediction.Follow).
    // The host's own wizard is watched like the others. It was left out, as only guests' own wizards had stood still, but a copy that casts goes by itself: the air boss dashed
    // into the host's wizard in the middle of its Fire Bombard, and on both guests the bombs fell 2.1 units behind (soak-coop-3p 2026-12-30_08-35-52, 1679.3 s).
    // The same for an enemy that comes down on a wizard and throws it out of its body.
    // An enemy that a blow throws was the other way round. The game gives it the speed of the blow as its hurt state begins, also on a
    // guest. There it flew by that until the next frame, in which it was put where the host's is. In a frame of 77 ms the copy of a knight
    // went two units so, and took the guest's own wizard along, which the host's had not touched (spells-water 2026-12-29_17-47-35, 211.7 s).
    [ModFeature]
    internal static class BodyShoves
    {
        private const float KeepSec = 0.05f; // game time after the last step in which it was pushed

        private static readonly Shove[] _shoves = new Shove[NetManager.MaxSlots];
        private static readonly Vector2[] _left = new Vector2[NetManager.MaxSlots]; // the speed after the wizard's own step
        private static readonly float[] _until = new float[NetManager.MaxSlots];    // game time
        private static readonly ContactPoint2D[] _contacts = new ContactPoint2D[16];

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.FixedUpdate)),
                prefix: new HarmonyMethod(typeof(BodyShoves), nameof(BeforeStep)), postfix: new HarmonyMethod(typeof(BodyShoves), nameof(AfterStep)));
            h.Patch(AccessTools.Method(typeof(Entity), nameof(Entity.ApplyKnockback)), postfix: new HarmonyMethod(typeof(BodyShoves), nameof(AfterBlow)));
        }

        // A blow while it is pushed along: the guest hears of it, but follows and so has no speed of its own.
        private static void AfterBlow(Entity __instance, bool __result)
        {
            if (!__result) return;
            if (__instance is Player wizard)
            {
                if (Watches(wizard)) _shoves[wizard.playerID].Struck(Time.time);
                return;
            }
            // Guest: the host's positions move it. Dead, it is not in the stream any more and may slide.
            var puppet = EnemyStateSync.PuppetOf(__instance);
            if (puppet != null && puppet.AppliedSeq >= 0 && !puppet.HostDead) __instance.rigidbody2D.velocity = Vector2.zero;
        }

        private static void OnSessionEnd()
        {
            Array.Clear(_shoves, 0, _shoves.Length);
            Array.Clear(_until, 0, _until.Length);
        }

        /// <summary>Host: this wizard goes where something pushed it.</summary>
        internal static bool IsShoved(int slot) => slot >= 0 && slot < _until.Length && Time.time < _until[slot];

        private static bool Watches(Player wizard) =>
            NetManager.IsHost && wizard.playerID >= 0 && wizard.playerID < _shoves.Length && wizard.rigidbody2D != null;

        private static void BeforeStep(Player __instance)
        {
            if (!Watches(__instance)) return;
            int slot = __instance.playerID;
            var body = __instance.rigidbody2D;
            Vector2 now = body.velocity;
            bool turned = (now - _left[slot]).magnitude >= Shove.LeastGain;
            Vector2 wall = Vector2.zero;
            bool pushed = turned && IsPushed(body, _left[slot], now, out wall);
            bool walks = __instance.fsm != null && __instance.fsm.currentStateName == "Run";
            if (!_shoves[slot].Step(pushed, walks, now, Time.time, wall)) return;
            if (!IsShoved(slot)) ThrottledLog.Info("shoved", $"[Shove] P{slot + 1} is pushed along at {now.magnitude:F0} units a second, from {body.position}");
            _until[slot] = Time.time + KeepSec;
        }

        private static void AfterStep(Player __instance)
        {
            if (Watches(__instance)) _left[__instance.playerID] = __instance.rigidbody2D.velocity;
        }

        private static bool IsPushed(Rigidbody2D body, Vector2 before, Vector2 now, out Vector2 wall)
        {
            wall = Vector2.zero;
            int count = body.GetContacts(_contacts);
            for (int i = 0; i < count; i++)
            {
                var other = _contacts[i].rigidbody == body ? _contacts[i].otherRigidbody : _contacts[i].rigidbody;
                if (other == null || other.bodyType == RigidbodyType2D.Static) wall = _contacts[i].normal;
                else if (other != body && Shove.Pushes(before, now, body.position - other.position, other.velocity, -_contacts[i].separation)) return true;
            }
            return false;
        }
    }
}

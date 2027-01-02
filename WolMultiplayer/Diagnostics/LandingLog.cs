#if DEBUG
using System.Text;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Diagnostics
{
    // A wizard that came down with a Wind Slam where nobody stood slid on for two units, on each of three screens another way, as if pushed out of something
    // (soak-coop-3p 2026-12-30_08-35-52, 1109.2 s). No recording names what a wizard touches. So for half a second after each leap: the first step in which the wizard is moved fast
    // writes down everything solid around it, its own speed, and whether the place changed without any speed, as it does when the engine pushes two things apart.
    [ModFeature]
    internal static class LandingLog
    {
        private const float WatchSec = 0.5f, FastPerSec = 5f, Around = 1.5f;

        private static readonly float[] _until = new float[NetManager.MaxSlots];
        private static readonly Vector2[] _was = new Vector2[NetManager.MaxSlots];
        private static readonly Collider2D[] _near = new Collider2D[32];

        private static void Patch(HarmonyLib.Harmony h)
        {
            var landed = new HarmonyMethod(typeof(LandingLog), nameof(Landed));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.BaseJumpState), nameof(Player.BaseJumpState.OnLanding)), postfix: landed);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseHeroicLeap), nameof(Player.UseHeroicLeap.OnLanding)), postfix: landed);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.FixedUpdate)), postfix: new HarmonyMethod(typeof(LandingLog), nameof(Stepped)));
        }

        private static void OnSessionEnd() => System.Array.Clear(_until, 0, _until.Length);

        private static void Landed(Player.SkillState __instance)
        {
            var wizard = __instance.parent;
            if (wizard == null || wizard.rigidbody2D == null || wizard.playerID < 0 || wizard.playerID >= _until.Length) return;
            _until[wizard.playerID] = Time.time + WatchSec;
            _was[wizard.playerID] = wizard.rigidbody2D.position;
        }

        private static void Stepped(Player __instance)
        {
            int slot = __instance.playerID;
            if (slot < 0 || slot >= _until.Length || Time.time >= _until[slot] || __instance.rigidbody2D == null) return;
            var body = __instance.rigidbody2D;
            Vector2 step = body.position - _was[slot];
            _was[slot] = body.position;
            if (step.magnitude < FastPerSec * Time.fixedDeltaTime) return;
            _until[slot] = 0f; // once for each leap
            int count = Physics2D.OverlapCircleNonAlloc(body.position, Around, _near);
            var text = new StringBuilder();
            for (int i = 0; i < count; i++)
            {
                var other = _near[i];
                if (other == null || other.isTrigger || other.attachedRigidbody == body) continue;
                var its = other.attachedRigidbody;
                text.Append("; ").Append(its != null ? its.name : other.transform.root.name).Append('/').Append(other.name).Append(" layer ").Append(other.gameObject.layer)
                    .Append(" at ").Append((Vector2)other.bounds.center).Append(" size ").Append((Vector2)other.bounds.size)
                    .Append(its == null ? " fixed" : " " + its.bodyType + " speed " + its.velocity)
                    .Append(__instance.floorContact != null && Physics2D.GetIgnoreLayerCollision(__instance.floorContact.layer, other.gameObject.layer) ? " passes" : "");
            }
            string state = __instance.fsm != null ? __instance.fsm.currentStateName : "-";
            ThrottledLog.Info("landing-slide", $"[Landing] P{slot + 1} slides after {state}: from {body.position - step} by {step}, speed {body.velocity}; solid around it{(text.Length == 0 ? ": nothing" : text.ToString())}", 5);
        }
    }
}
#endif

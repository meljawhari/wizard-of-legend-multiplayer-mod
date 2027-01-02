using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // In a session every wizard runs as far in long pictures as in short ones, on every screen (Network/EvenRun.cs).
    [ModFeature]
    internal static class EvenRuns
    {
        private static readonly EvenRun[] _runs = new EvenRun[NetManager.MaxSlots];

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Movement), nameof(Movement.MoveOnInput)), postfix: new HarmonyMethod(typeof(EvenRuns), nameof(Given)));
            // Before all others that look at a runner's speed in the step or take it away.
            h.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.FixedUpdate)), postfix: new HarmonyMethod(typeof(EvenRuns), nameof(Steps)) { priority = Priority.First });
        }

        private static void OnSessionEnd()
        {
            for (int slot = 0; slot < _runs.Length; slot++) _runs[slot].Clear();
        }

        private static void Given(Movement __instance)
        {
            var wizards = GameController.playerScripts;
            if (!NetManager.SessionActive || wizards == null) return;
            for (int slot = 0; slot < wizards.Length && slot < _runs.Length; slot++)
            {
                var wizard = wizards[slot];
                if (wizard == null || !ReferenceEquals(wizard.movement, __instance)) continue;
                if (__instance.moveVector == Vector2.zero || wizard.rigidbody2D == null) _runs[slot].Clear();
                else _runs[slot].Begin(wizard.rigidbody2D.velocity);
                return;
            }
        }

        private static void Steps(Player __instance)
        {
            int slot = __instance.playerID;
            if (slot < 0 || slot >= _runs.Length || !NetManager.SessionActive) return;
            var body = __instance.rigidbody2D;
            if (body == null || __instance.fsm == null || __instance.fsm.currentStateName != "Run") _runs[slot].Clear();
            else if (_runs[slot].Step(body.velocity, body.drag, Time.fixedDeltaTime, out Vector2 keeps)) body.velocity = keeps;
        }
    }
}

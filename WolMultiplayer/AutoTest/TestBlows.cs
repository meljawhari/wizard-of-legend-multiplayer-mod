#if DEBUG
using System.Collections.Generic;
using System.Diagnostics;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// A blow of the game says where the struck one stands (Attack.ExecuteAttack). Some hundred blows of the tests are made by hand and left it out, so a parry on the host
    /// drew its spark at the middle of nowhere, and on the guest at the wizard: parry-versus 2026-12-29_09-23-07, (0.13, -0.15) and (19.07, -19.34).
    /// Here every blow that a test deals gets it. One of the game or of the mod stays as it is: there the lack would be a fault that has to show.
    /// </summary>
    internal static class TestBlows
    {
        private static bool _applied;
        internal static int Completed { get; private set; }

        internal static void Install()
        {
            if (_applied) return;
            _applied = true;
            // Not through F4Patches: a scenario that ends takes those away, and another may follow.
            new Harmony("dev.wol.multiplayer.autotest.blows").Patch(AccessTools.Method(typeof(Health), nameof(Health.TakeDamage)),
                prefix: new HarmonyMethod(typeof(TestBlows), nameof(Complete)) { priority = Priority.First });
        }

        private static void Complete(Health __instance, AttackInfo __0)
        {
            if (__0 == null || __0.targetPosition != Vector2.zero) return;
            string dealer = TestBlowRules.Dealer(Callers());
            if (dealer == "") return;
            // Unity's own exception named nobody (leap-strike 2026-12-30_09-31-43).
            if (__instance == null) throw new System.InvalidOperationException("a test struck something that is no longer there: " + dealer);
            __0.targetPosition = __instance.transform.position;
            Completed++;
        }

        private static IEnumerable<string?> Callers()
        {
            foreach (var frame in new StackTrace(1, false).GetFrames() ?? new StackFrame[0]) yield return frame.GetMethod()?.DeclaringType?.FullName;
        }
    }
}
#endif

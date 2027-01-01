#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // One more case of LastShotsProof.cs:
    //   MimicEnemyLarge-shakes-as-it-shuts   the host's mimic strikes, shuts and shakes in one frame, as when it sees nobody any more: the guest's shakes too, though it hears of the shake while
    //                           it still strikes. Without the fix: in MimicShake.cs, Show, leave out the line that begins with "else": Shake on the host, Idle on the guest
    internal sealed partial class LastShotsProof
    {
        private const string MimicShuts = "MimicEnemyLarge-shakes-as-it-shuts", Chest = "MimicEnemyLarge";
        private const float StrikesSec = 0.16f; // an attack of it is over after 0.25 s (atkTime, and a picture of 0.2 s); the guest's begins some 65 ms later

        private static readonly System.Reflection.MethodInfo Looks = AccessTools.DeclaredMethod(typeof(MimicEnemy.MimicIdleState), "HandleTargetAcquisition");
        private static readonly AccessTools.FieldRef<MimicEnemy, int> ShakeClock = AccessTools.FieldRefAccess<MimicEnemy, int>("shakeStopwatchID");

        private static bool _mimicSeesNobody; // host
        private readonly List<string> _mimicTries = new List<string>();
        private bool _mimicWrong;

        private static void PatchMimic()
        {
            _mimicSeesNobody = false;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Enemy.IdleState), "HandleTargetAcquisition"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(MimicSees)));
        }

        private static void MimicSees(Enemy.IdleState __instance, ref bool __result) => __result &= !(_mimicSeesNobody && __instance is MimicEnemy.MimicIdleState);

        private static string MimicShows() => LivingEnemies().OfType<MimicEnemy>().FirstOrDefault(m => m.fsm != null && m.fsm.currentState != null && m.anim != null) is { } mimic
            ? !(mimic.fsm.currentState is MimicEnemy.MimicIdleState) ? mimic.fsm.currentStateName : mimic.anim.GetCurrentAnimatorStateInfo(0).IsName("Shake") ? "Shake" : "Idle" : "gone";

        private IEnumerator TryMimic(int before)
        {
            yield return TakePlaces();
            var mimic = Wake(Chest, LeapFrom) as MimicEnemy;
            if (mimic != null) HarmlessEnemy.Make(mimic);
            yield return Wait(AwakeSec);
            _mimicSeesNobody = true;
            // It lies there and has seen nobody yet, and the game's attack asks where its target is (Enemy.AttackStateRotational.OnEnter): the first trial ended there. From so far that
            // its own short sight does not matter.
            bool begun = Lives(mimic) && mimic!.UpdateTargetInfo(LeapFrom * 2f, false) != null;
            if (begun) mimic!.fsm.ChangeState("Attack", true);
            yield return Wait(StrikesSec);
            string was = !begun ? "it saw nobody" : Lives(mimic) ? mimic!.fsm.currentStateName : "gone";
            begun &= Lives(mimic) && mimic!.fsm.currentState is MimicEnemy.MimicAttackState;
            if (begun)
            {
                mimic!.fsm.ChangeState("Idle", true);
                ShakeClock(mimic) = -1; // no stopwatch has this number: it is due
                begun = mimic.fsm.currentState is MimicEnemy.MimicIdleState;
                if (begun) Looks.Invoke(mimic.fsm.currentState, null);
            }
            yield return Wait(ShownSec);
            string here = MimicShows();
            Order("mimic-shows");
            yield return Until("guest-looked-at-it", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            _mimicSeesNobody = false;
            if (mimic != null) Blow(mimic);
            yield return Wait(ShownSec);
            bool tried = begun && here == "Shake";
            if (!tried && Repeats(MimicShuts, before))
            {
                yield return TryMimic(before + 1);
                yield break;
            }
            _mimicTries.Add($"{here} / {there}" + (tried ? "" : $" (no try: {was} after {StrikesSec} s)"));
            _mimicWrong |= !tried || there != "Shake";
        }
    }
}
#endif

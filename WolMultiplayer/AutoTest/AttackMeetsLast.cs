#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // attack-meets: from where the last boss sets off. Each screen notes where his body is as he begins, which is where his portals, his gust and their sounds are.
    //   FinalBoss-dash-place   he dashes four times, twice in a row each time, as in a game when he is still far away. Each dash begins at the same place on both screens. Without the fix (EnemyStateSync.ReckonsFromHere: leave out his dash)
    //                          the guest's begin up to a unit or more on their way
    //   FinalBoss-rise-place   he falls six units beside the middle and gets up there in his next form. He leaves from the place of his fall on both screens. Without the fix
    //                          (EnemyStateSync.Teleports: leave out his intro) the guest's leaves from the middle. The room is loaded anew for it: he may have no form left
    //   FinalBoss-armor-again  in his second form he ends his great attack, evades, and near a wizard makes another one at once, without getting ready in between. Each time his
    //                          armor breaks for all to see, on both screens. Without the fix (LastBossPuppet.Prepare: leave out BreaksAgain) the guest sees it once
    internal sealed partial class AttackMeetsProof
    {
        private const string DashPlace = "FinalBoss-dash-place", RisePlace = "FinalBoss-rise-place", Begun = "begun", LastRoom = "FinalBossLevel";
        private const int DashesNoted = 4, InARow = 2, EvadesAtMost = 5, MostNoted = 40; // a row goes on by itself, up to eight in the runs of 2026-12-29. 256: without end
        private static readonly Vector2 FallsBeside = new Vector2(-6f, 0f);
        private static Dictionary<int, Vector2>? _begun; // by the number of his state: where he began it on this screen. Null: not noted

        // On the host: not what he dashes by himself while the step waits for him to come to rest. That took 92 s once, in which he dashed 46 times as in any fight, and the step said that he
        // did not stop (attack-meets-4 2026-12-30_11-24-05). One of those that has the number of an ordered one takes it away: a number is one byte, and the guest has only the later one.
        private static bool _byHimself;

        private static void NoteBeginnings()
        {
            _begun = null;
            _byHimself = false;
            _armorBroke = 0;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FinalBoss), nameof(FinalBoss.AllowHurtState)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(ArmorBreaks)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(LastDash, nameof(FinalBoss.FinalBossDashState.PlayDashEffects)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(SetsOff)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FinalBoss.FinalBossIntroState), nameof(FinalBoss.FinalBossIntroState.OnEnter)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(GetsUp)));
        }

        private static void SetsOff(FinalBoss ___parent) => NoteBeginning(___parent);

        private static void GetsUp(FinalBoss ___parent)
        {
            if (___parent.fsm.previousStateName == DeadState) NoteBeginning(___parent);
        }

        private static void NoteBeginning(FinalBoss boss)
        {
            if (_begun == null || !EnemyStateSync.StateNumber(boss.fsm, out _, out byte state)) return;
            if (_byHimself) _begun.Remove(state);
            else _begun[state] = boss.transform.position;
        }

        private static string BegunNow() => _begun == null || _begun.Count == 0 ? "none"
            : string.Join("/", _begun.Select(one => $"{one.Key}:{Exact(one.Value.x)}:{Exact(one.Value.y)}").ToArray());

        private IEnumerator TryBegins(string name, int least, Func<Boss, IEnumerator> begin, Func<Boss, bool> proves)
        {
            var boss = _boss!;
            bool ready = false;
            Order(LeaveArm, Begun);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            _begun = new Dictionary<int, Vector2>();
            if (ready) yield return begin(boss);
            var here = _begun; // what he does by himself after that the guest may not have shown yet
            _begun = null;
            bool counts = proves(boss);
            yield return Wait(ShownSec);
            Order(LeaveSay, Begun);
            yield return Until(LimitSec, () => GuestSays() != "");
            var there = GuestSays().Split('/').Select(p => p.Split(':')).Where(p => p.Length == 3).ToDictionary(p => int.Parse(p[0]), p => new Vector2(Number(p[1]), Number(p[2])));
            var apart = here.Where(one => there.ContainsKey(one.Key)).Select(one => Vector2.Distance(one.Value, there[one.Key])).ToList();
            var missing = new List<string>();
            if (!ready) missing.Add("the guest was not ready");
            if (!counts) missing.Add("it proves nothing");
            if (here.Count < least) missing.Add($"at least {least} were to be noted on the host");
            if (here.Count > MostNoted) missing.Add($"more than {MostNoted}: he did not stop");
            if (apart.Count < here.Count) missing.Add($"{here.Count - apart.Count} never noted on the guest");
            if (apart.Any(far => far > SameSpot)) missing.Add($"more than {Text(SameSpot)} units apart");
            if (_fault != "") missing.Add(_fault);
            Tell(name, missing.Count == 0, (missing.Count == 0 ? "" : $"missing: {string.Join("; ", missing.ToArray())}. ")
                + $"He began {here.Count} times on the host, {apart.Count} of them on the guest, units apart: {string.Join(", ", apart.Select(far => Text(far)).ToArray())}");
        }

        private IEnumerator TryDashPlace()
        {
            // In his later forms he goes from attack to attack and only gets ready in between: he never comes to rest there, and the step waited seven times in vain
            // (attack-meets-4 2026-12-30_15-44-35, 406 to 502 s: FinalBoss-slash-fell had let him fall just before).
            if (EverybodyIn(LastRoom) && FightingBoss() is FinalBoss { chaosMode: false }) yield return Load("AirBossLevel");
            yield return MeetBoss(DashPlace, LastRoom);
            if (_boss != null) yield return TryBegins(DashPlace, DashesNoted * InARow, DashOften, boss => true);
        }

        private IEnumerator DashOften(Boss boss)
        {
            var his = (FinalBoss)boss;
            for (int rows = 0, evades = 0; rows < DashesNoted && evades < EvadesAtMost;)
            {
                _byHimself = true;
                yield return Until(DrumSec, () => MayBegin(boss, LastDash));
                _byHimself = false;
                int before = _begun!.Count;
                // In his chaos form he evades from the start until he is ready again, and after such a dash he gets ready instead of dashing on. The step waited 20 s for the second one
                // and had 7 of 8 in all three rounds (2026-12-30_06-35-52, 59.4 s). It is noted, but it is no row.
                bool evading = his.evadeMode;
                his.nextSkillRange = 0f; // else he leaves the dash out when he is near
                if (boss.UpdateTargetInfo(-1f, false) != null) boss.fsm.ChangeState(DashState, true);
                yield return Until(LimitSec, () => _begun.Count >= before + (evading ? 1 : InARow));
                // With 0 the game lets him dash again after each dash, without end: 427 in 90 s in the first trial (2026-12-30_00-13-16), and the later ones wrote over what was noted.
                his.nextSkillRange = NearEnough;
                yield return Until(LimitSec, () => boss.fsm.currentState.GetType() != LastDash);
                if (evading) evades++;
                else rows++;
            }
        }

        private const string ArmorAgain = "FinalBoss-armor-again";
        private const int BreaksInARow = 2;
        private static int _armorBroke; // on this screen, for all to see

        // Under the same conditions the game shows it (FinalBoss.AllowHurtState).
        private static void ArmorBreaks(FinalBoss __instance, bool __0)
        {
            if (__0 && !__instance.chaosMode && __instance.fsm != null && !__instance.fsm.currentStateName.Contains(DeadState)) _armorBroke++;
        }

        private IEnumerator TryArmorAgain()
        {
            yield return MeetBoss(ArmorAgain, LastRoom);
            if (!(_boss is FinalBoss his)) yield break;
            if (his.chaosMode)
            {
                yield return Until(RestSec, () => AtRest(his));
                his.fsm.ChangeState(DeadState, false);
            }
            bool isReady = false, ready = false, evades = false, attacks = false, again = false;
            // He puts it on as he gets ready.
            yield return Until(RestSec, () => isReady = !his.chaosMode && his.fsm.currentState is FinalBoss.FinalBossReadyState);
            Order(LeaveArm, ArmorAgain);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            _armorBroke = 0;
            yield return Until(RestSec, () => evades = _armorBroke == 1 && his.fsm.currentState.GetType() == LastDash);
            his.nextSkillRange = NearEnough; // a wizard is near: he goes on with an attack in place of another dash
            yield return Until(LimitSec, () => attacks = his.fsm.currentState is Boss.BossUltimateState);
            yield return Until(LimitSec, () => again = _armorBroke >= BreaksInARow);
            yield return Wait(ShownSec);
            string here = _armorBroke.ToString();
            Order(LeaveSay, ArmorAgain);
            yield return Until(LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            Tell(ArmorAgain, isReady && ready && evades && attacks && again && here == there && _fault == "",
                (isReady && ready && evades && attacks && again ? "" : $"nothing was tested (he got ready {isReady}, the guest {ready}, he evaded {evades}, attacked at once {attacks}, his armor broke again {again}): ")
                + $"his armor broke for all to see: on the host {here} times, on the guest {(there == "" ? "not told" : there)} {_fault}");
        }

        private IEnumerator TryRisePlace()
        {
            if (EverybodyIn(LastRoom)) yield return Load("AirBossLevel");
            yield return MeetBoss(RisePlace, LastRoom);
            if (_boss == null) yield break;
            var boss = _boss;
            yield return Until(RestSec, () => AtRest(boss));
            KeepStill(boss, true);
            StandAt(boss, boss.stageCenter + FallsBeside);
            yield return Wait(ShownSec);
            Vector2 fell = boss.transform.position;
            yield return TryBegins(RisePlace, 1, FallAndRise, his => Vector2.Distance(fell, his.transform.position) > -FallsBeside.x / 2f);
        }

        private IEnumerator FallAndRise(Boss boss)
        {
            KeepStill(boss, false);
            boss.fsm.ChangeState(DeadState, false);
            yield return Until(FallSec, () => _begun!.Count > 0 && boss.fsm.currentStateName != DeadState);
        }
    }
}
#endif

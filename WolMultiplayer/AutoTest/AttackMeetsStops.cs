#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // attack-meets: a boss that is stopped in the middle of a dash. Each screen notes where his body is as he is stunned or dies, which is where the stars and the last effects are.
    //   FinalBoss-dash-stunned   a blow stuns the last boss on his way. He stops in the same place on both screens, and does not go back from there. Without the fix
    //                            (EnemyStateSync.BeginsOnTheWay: return false at once) the guest's stops 1 to 2 units before that.
    //                            The host's frame in which it comes is a long one. Without that fix (EnemyTrack.FromTheStop: ago / SendInterval in place of ago / (ago + left), x and y in
    //                            place of first) he goes back by more than half a unit: attack-meets-4 2026-12-30_09-47-40, one lap of six
    //   FireBoss-dash-killed     the fire boss dies on his way: in the same place on both screens. Without the fix (EnemyStateSync.DiedWhere: return false at once) over a unit apart
    //   FinalBoss-evade-place    the last boss is stunned 4 units beside the middle and evades: the first of his two portals is where he lay, on both screens. Without the fix
    //                            (BossForms.Evaded: return false) the guest's is in the middle, like the second
    internal sealed partial class AttackMeetsProof
    {
        private const string StunnedCase = "FinalBoss-dash-stunned", KilledCase = "FireBoss-dash-killed", EvadeCase = "FinalBoss-evade-place", Stops = "stops";
        // So far within 50 ms: then the last two messages lie behind him by more than SentPlaces.Far, and no walk is as fast.
        private const float WayUnits = 1f, WaySec = 0.05f, BackSec = 0.15f;
        private const int StopTries = 4;
        private const int HostsFrameMs = 80; // longer than the 50 ms between two messages, so that the next one comes late

        private static bool _notesStops;
        private static float _stoppedAt, _wentBack;
        private static Vector2? _stoppedIn;
        private static Entity? _stopped;
        private static Vector2? _firstPortal; // since he was stopped

        private static void NoteStops()
        {
            NoteStop(false);
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SpawnPortal), nameof(SpawnPortal.Spawn)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(PortalOpens)));
            foreach (var state in new[] { typeof(Boss.BossHurtState), typeof(Boss.BossDeadState) })
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(state, nameof(Boss.BossDeadState.OnEnter)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(IsStopped)));
        }

        private static void NoteStop(bool on)
        {
            _notesStops = on;
            _stoppedIn = null;
            _stopped = null;
            _firstPortal = null;
            _wentBack = 0f;
        }

        private static void PortalOpens(Vector3 __0)
        {
            if (_notesStops && _stoppedIn != null) _firstPortal ??= __0;
        }

        private static void IsStopped(Boss ___parent)
        {
            if (!_notesStops || _stoppedIn != null) return;
            _stopped = ___parent;
            _stoppedIn = ___parent.transform.position;
            _stoppedAt = Time.unscaledTime;
        }

        // Guest, in each frame: how far the stunned one goes from there right after that.
        private static void WatchStop()
        {
            if (_stoppedIn is Vector2 at && _stopped != null && Time.unscaledTime - _stoppedAt < BackSec) _wentBack = Mathf.Max(_wentBack, Vector2.Distance(at, _stopped.transform.position));
        }

        private static string StopNow() => _stoppedIn is Vector2 at ? $"{Exact(at.x)}/{Exact(at.y)}/{Exact(_wentBack)}" + (_firstPortal is Vector2 portal ? $"/{Exact(portal.x)}/{Exact(portal.y)}" : "") : "none";

        private IEnumerator TryStop(string name, string room, Type dash, bool stuns)
        {
            yield return MeetBoss(name, room);
            if (_boss == null) yield break;
            var boss = _boss;
            string state = StateOf(boss, dash);
            bool ready = false, stopped = false;
            Order(LeaveArm, Stops);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            NoteStop(false);
            for (int i = 0; ready && state != "" && !stopped && i < StopTries; i++)
            {
                yield return Until(DrumSec, () => MayBegin(boss, dash));
                if (boss is FinalBoss last) last.nextSkillRange = 0f; // else he leaves the dash out when he is near
                if (boss.UpdateTargetInfo(-1f, false) == null) break;
                boss.fsm.ChangeState(state, true);
                var way = new Queue<Vector3>(); // x, y, when
                yield return Until(AttackSec, () => // over: the next try, and "never on a fast way" after the last
                {
                    if (boss.fsm.currentState.GetType() != dash) return true;
                    Vector2 at = boss.transform.position;
                    way.Enqueue(new Vector3(at.x, at.y, Time.unscaledTime));
                    while (Time.unscaledTime - way.Peek().z > WaySec) way.Dequeue();
                    if (Vector2.Distance(at, way.Peek()) < WayUnits) return false;
                    NoteStop(true);
                    if (stuns) boss.hitStunDurationModifier = LongStun;
                    boss.fsm.ChangeState(stuns ? "Hurt" : DeadState, stuns);
                    if (stuns) LaneLink.Nap(HostsFrameMs);
                    return stopped = true;
                });
            }
            string[] here = StopNow().Split('/');
            NoteStop(false);
            yield return Wait(ShownSec);
            Order(LeaveSay, Stops);
            yield return Until(LimitSec, () => GuestSays() != "");
            string[] there = GuestSays().Split('/');
            bool both = here.Length >= 3 && there.Length >= 3;
            float apart = both ? Vector2.Distance(new Vector2(Number(here[0]), Number(here[1])), new Vector2(Number(there[0]), Number(there[1]))) : -1f;
            float back = both ? Number(there[2]) : -1f;
            // A blow pushes him a little, and he is as far on the host by then.
            Tell(name, ready && stopped && both && apart <= SameSpot && (!stuns || back <= PushedAtMost) && _fault == "",
                !stopped ? $"he was never on a fast way: ready {ready}, state {state} {_fault}"
                    : both ? $"stopped {Text(apart)} units apart; the guest's went {Text(back)} units from there {_fault}" : $"on the host {here.Length >= 3}, on the guest {there.Length >= 3} {_fault}");
            if (!stuns) yield return Load("AirBossLevel"); // whoever comes next in this room needs a boss who lives
        }

        private const float PushedAtMost = 0.5f, SamePortal = 0.3f, LiesBeside = 4f;

        private IEnumerator TryEvade()
        {
            yield return MeetBoss(EvadeCase, "FinalBossLevel");
            if (_boss == null) yield break;
            var boss = _boss;
            bool ready = false, evaded = false, first = boss is FinalBoss { chaosMode: true };
            yield return Until(RestSec, () => AtRest(boss));
            KeepStill(boss, true);
            StandAt(boss, boss.stageCenter + LiesBeside * Vector2.left);
            Order(LeaveArm, Stops);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            yield return Wait(ShownSec);
            KeepStill(boss, false);
            NoteStop(true);
            boss.fsm.ChangeState("Hurt", true);
            yield return Until(LimitSec, () => evaded = boss.fsm.currentState is FinalBoss.FinalBossChaosShieldState);
            string[] here = StopNow().Split('/');
            NoteStop(false);
            yield return Wait(ShownSec);
            Order(LeaveSay, Stops);
            yield return Until(LimitSec, () => GuestSays() != "");
            string[] there = GuestSays().Split('/');
            Vector2 middle = boss.stageCenter;
            Vector2? own = here.Length == 5 ? new Vector2(Number(here[3]), Number(here[4])) : (Vector2?)null, his = there.Length == 5 ? new Vector2(Number(there[3]), Number(there[4])) : (Vector2?)null;
            float apart = own != null && his != null ? Vector2.Distance(own.Value, his.Value) : -1f, beside = own != null ? Vector2.Distance(own.Value, middle) : -1f;
            Tell(EvadeCase, ready && first && evaded && apart >= 0f && apart <= SamePortal && beside > LiesBeside / 2f && _fault == "",
                !evaded || beside <= LiesBeside / 2f ? $"he did not evade from beside the middle: ready {ready}, first form {first}, evaded {evaded}, first portal {Text(beside)} units from the middle {_fault}"
                    : $"the first portals lie {Text(apart)} units apart, the host's {Text(beside)} from the middle {_fault}");
        }
    }
}
#endif

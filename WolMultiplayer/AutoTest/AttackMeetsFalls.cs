#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // FinalBoss-falls-at-once, EarthBoss-falls-at-once   a boss falls in an attack of which the guest's copy, held 0.1 s late, lacks nothing. The copy falls when the word is there, and not as late
    //                          as its attack began: with a boss's fall the game slows down, and until then the wizards run on (playthrough-earth 2026-12-30_17-08-13, 1159.4 s: 0.16 s, 5 units).
    //                          The last boss lies there once and gets up in his next form, and shows nothing in between. Without the fix (LateAttack.ComesFirst, without "(!falls || lacksNote) &&"): as late as it began.
    // Each has a new room. Both screens note the time of the one computer's clock.
    internal sealed partial class AttackMeetsProof
    {
        private const string FallsArm = "falls", FallsSay = "falls-say";
        private const float QuietSec = 0.35f;   // longer than a copy is ever behind (EnemyStateSync.MaxLate): so long ago the host's attack came to its last part
        private const float BehindAtLeast = 0.15f, WithTheWord = 0.125f, RisesWithin = 0.25f; // the next message, its way and a frame on each side: 0.1 s
        private static readonly FallCase[] Falling =
        {
            new FallCase { Name = "FinalBoss-falls-at-once", Room = LastRoom, State = typeof(FinalBoss.FinalBossChaosBeamState), Rises = true },
            new FallCase { Name = "EarthBoss-falls-at-once", Room = "EarthBossLevel", State = typeof(EarthBoss.EarthBossRockThrowState) },
        };

        private struct FallCase
        {
            public string Name, Room;
            public Type State;
            public bool Rises;
        }

        // On each screen, in every frame.
        private sealed class FallWatch
        {
            private const string Rising = "Intro";
            private readonly Type _attack;
            private Boss? _boss;
            private string _state = "";
            internal double Began = -1d, Fell = -1d, Rose = -1d;
            internal readonly List<string> After = new List<string>(); // the states after that attack

            internal FallWatch(Type attack) { _attack = attack; }

            internal void Look(Boss? boss)
            {
                if (Began < 0d)
                {
                    if (boss == null || boss.fsm?.currentState == null || boss.fsm.currentState.GetType() != _attack) return;
                    _boss = boss;
                    _state = boss.fsm.currentStateName;
                    Began = Now;
                    return;
                }
                if (_boss == null || _boss.fsm == null || _boss.fsm.currentStateName == _state) return;
                _state = _boss.fsm.currentStateName;
                After.Add(_state);
                if (_state == DeadState && Fell < 0d) Fell = Now;
                if (_state == Rising && Rose < 0d) Rose = Now;
            }

            private static double Now => DateTime.UtcNow.TimeOfDay.TotalSeconds;

            internal string Says() => string.Format(CultureInfo.InvariantCulture, "{0:F3} {1:F3} {2:F3} {3}", Began, Fell, Rose, After.Count == 0 ? "-" : string.Join(",", After.ToArray()));
        }

        private FallWatch? _fallWatch;

        // Guest. True: the order is one of these.
        private bool ObeyFalls(string[] order, bool isNew)
        {
            if (order[1] != FallsArm && order[1] != FallsSay) return false;
            if (order[1] == FallsSay)
            {
                if (isNew)
                {
                    _partOf = null;
                    EnemyStateSync.HoldsStates = false;
                    EnemyStateSync.HoldsFor = EnemyStateSync.UsualHold;
                }
                Answer(order, _fallWatch == null ? "- - - -" : _fallWatch.Says());
                return true;
            }
            var one = Falling[int.Parse(order[2])];
            if (isNew)
            {
                _fallWatch = new FallWatch(one.State);
                _hearsLate = _hearsAfterFirst = _minionLate = _addsUp = false; // of a step before: it hears of everything
                _hearsAfter = 0;
                _partOf = one.State; // PartsBegin: from then on nothing is held, so the fall is not
                EnemyStateSync.HoldsFor = HeldSec;
                EnemyStateSync.HoldsStates = true;
                Diagnostics.SyncRecorder.StepApart("the copy of the boss begins its attack 0.1 s later");
            }
            _fallWatch?.Look(FightingBoss());
            if (FightingBoss() != null) Answer(order, Ready);
            return true;
        }

        private IEnumerator TryFalls(int index)
        {
            var one = Falling[index];
            yield return UntilMet(one.Name, attempt => TryFall(one, index, attempt));
        }

        private IEnumerator TryFall(FallCase one, int index, Attempt attempt)
        {
            if (EverybodyIn(one.Room)) yield return Load("AirBossLevel");
            yield return MeetBoss(one.Name, one.Room);
            if (_boss == null) yield break;
            var boss = _boss;
            string state = StateOf(boss, one.State);
            bool ready = false, free = false, killed = false;
            yield return Until(AttackSec, () => MayBegin(boss, one.State));
            KeepStill(boss, true);
            Order(FallsArm, index.ToString());
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            yield return Until(LimitSec, () => free = MayBegin(boss, one.State) && boss.UpdateTargetInfo(-1f, false) != null);
            KeepStill(boss, false);
            var watch = new FallWatch(one.State);
            if (ready && free && state != "") boss.fsm.ChangeState(state, true);
            int steps = -1, notes = -1;
            float since = Time.time;
            yield return Until(AttackSec, () =>
            {
                watch.Look(boss);
                if (boss.fsm.currentState.GetType() != one.State || !(EnemyStateSync.IdOf(boss.fsm) is EnemyNetId its)) return true;
                int now = AttackBeats.StepsOf(its, boss.fsm.currentState, out byte noted);
                if (now != steps || noted != notes)
                {
                    steps = now;
                    notes = noted;
                    since = Time.time;
                }
                if (now == 0 || Time.time - since < QuietSec || !its.Span.IsTold) return false;
                boss.fsm.ChangeState(DeadState, false);
                watch.Look(boss);
                return killed = true;
            });
            yield return Until(FallSec, () =>
            {
                watch.Look(boss);
                return !killed || !one.Rises || watch.Rose >= 0d;
            });
            yield return Wait(ShownSec);
            Order(FallsSay);
            yield return Until(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(' ');
            _partOf = null;
            if (!killed || said.Length < 4 || said[0] == "-")
            {
                attempt.Miss(!ready ? "the guest was not ready" : !free ? "he was never free to begin it" : !killed ? "his attack was over before nothing came of it for so long" : "the guest told nothing");
                yield break;
            }
            double began = Clock(said[0]) - watch.Began, fell = Clock(said[1]) - watch.Fell, rose = Clock(said[2]) - watch.Rose;
            string numbers = string.Format(CultureInfo.InvariantCulture, "the guest's copy began the attack {0:F0} ms late, fell {1:F0} ms late{2}; planned: at least {3:F0} and at most {4:F0}{5}. After the attack: {6} / {7}",
                began * 1000d, fell * 1000d, one.Rises ? string.Format(CultureInfo.InvariantCulture, " and got up {0:F0} ms late", rose * 1000d) : "", BehindAtLeast * 1000f, WithTheWord * 1000f,
                one.Rises ? string.Format(CultureInfo.InvariantCulture, " and {0:F0}", RisesWithin * 1000f) : "", string.Join(",", watch.After.ToArray()), said[3]);
            if (Clock(said[0]) < 0d || began < BehindAtLeast)
            {
                attempt.Miss("the guest's copy was not behind: " + numbers);
                yield break;
            }
            string[] shown = said[3].Split(',');
            bool alike = shown[0] == DeadState && shown.Count(name => name == DeadState) == 1 && (!one.Rises || shown.Length > 1 && shown[1] == "Intro");
            Tell(one.Name, Clock(said[1]) >= 0d && fell <= WithTheWord && (!one.Rises || Clock(said[2]) >= 0d && rose <= RisesWithin) && alike && _fault == "", $"{numbers} {_fault}");
        }

        private static double Clock(string said) => double.Parse(said, CultureInfo.InvariantCulture);
    }
}
#endif

#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // boss-entrance (2 instances, co-op: versus has no bosses): the air boss's entrance ends in his second laugh, which goes at 1.25 times the pace (EntrancePace)
    //   pace   the second laugh begins early on both screens, so that the entrance ends in it on each. As he gets ready his pictures go at their own pace on both
    // Without the fix: EntrancePace.cs, "return;" at the top of Ends. Expected then: it fails, he is at 1.25 on both.
    [Scenario("boss-entrance")]
    internal sealed class BossEntranceProof : SweepSession, IAutoTestScenario
    {
        private const string Pace = "pace", RoomName = "AirBossLevel", Watch = "watch", Ready = "ready";
        private const float LimitSec = 20f, EntranceSec = 30f, ShownSec = 1.5f, OwnPace = 1f, AnyDifference = 0.01f;
        private static readonly AccessTools.FieldRef<AirBoss.AirBossIntroState, ChaosQuickStopwatch> Pause = AccessTools.FieldRefAccess<AirBoss.AirBossIntroState, ChaosQuickStopwatch>("idleStopwatch");

        private bool _came, _over; // he was seen in his entrance, and after it
        private float _laughed, _after;      // the pace in the last picture of the entrance, and of the first after it

        public BossEntranceProof(IScenarioHost test) : base(test, false) { }

        public override Func<IEnumerable<string>> StepNames => () => new[] { Pace };

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Only(Pace, () => UntilMet(Pace, Enters));
        }

        private IEnumerator Enters(Attempt attempt)
        {
            yield return Load(RoomName);
            yield return Until("free", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            Order(Watch);
            yield return Within(LimitSec, () => HostSays(Ready) && GuestSays() == Ready);
            // Beside the middle: something round stands there. The game calls the guest's wizard in.
            HostPlaces.PutQuietly(Wizard(0), (Vector2)SceneThings.One<BossRoomEventHandler>()!.GetComponent<Collider2D>().bounds.center + 2f * Vector2.right);
            yield return Until("fights", EntranceSec, () => _over);
            yield return Within(LimitSec, () => GuestSays().Contains(" "));
            yield return Wait(ShownSec); // for the recordings
            string[] there = GuestSays().Split(' ');
            if (there.Length != 2) { attempt.Miss($"the guest says \"{GuestSays()}\""); yield break; }
            float laughed = Mathf.Min(_laughed, Number(there[0])), guests = Number(there[1]);
            if (laughed <= OwnPace + AnyDifference)
            {
                attempt.Miss($"the entrance did not end in the second laugh on both: its last picture went at {Text(_laughed)} on the host, at {there[0]} on the guest");
                yield break;
            }
            bool right = Mathf.Abs(_after - OwnPace) < AnyDifference && Mathf.Abs(guests - OwnPace) < AnyDifference;
            string detail = $"the entrance ended in a laugh at {Text(laughed)}; the pace after it: {Text(_after)} on the host, {Text(guests)} on the guest";
            if (right) Test.Pass(Pace, detail);
            else Test.Fail(Pace, detail);
        }

        private static string Text(float value) => value.ToString("F2", CultureInfo.InvariantCulture);
        private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);

        // -- Every screen ------------------------------------------------------------------------

        private void Look()
        {
            if (_over || !(SceneThings.One<AirBoss>() is AirBoss boss) || boss.fsm?.currentState == null) return;
            if (boss.fsm.currentState is AirBoss.AirBossIntroState intro)
            {
                _came = true;
                _laughed = boss.anim.speed;
                if (Pause(intro) is ChaosQuickStopwatch pause && pause.IsRunning) pause.IsRunning = false;
            }
            else if (_came)
            {
                _after = boss.anim.speed;
                _over = true;
            }
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (order[1] != Watch) return;
            if (isNew)
            {
                _came = _over = false;
                _laughed = _after = 0f;
            }
            Look();
            Answer(order, _over && !Test.IsHostRole ? $"{Text(_laughed)} {Text(_after)}" : Ready);
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif

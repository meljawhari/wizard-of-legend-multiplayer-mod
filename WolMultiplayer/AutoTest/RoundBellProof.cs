#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // round-bell (2 games, also at 200 ms)
    // The bell of a versus round rings on the guest when it really rings on the host: both write down when they hear it, by the clock of the host's world. One game stands still for 0.9 s in the
    // picture in which "ready" comes, as happens right after loading.
    //   first-round-host-long         the host's, in the first round
    //   later-round-host-long         and in the one after it
    //   first-round-guest-long        the guest's: its bell still comes at the host's moment
    //   later-round-guest-over-bell   the guest's stands still while the bell is due: it rings as soon as that is over
    //   later-round-nobody-long       a round as it usually is
    //
    // Without the fix: in VersusRound.cs, BeforeCount, step 0, "_counting = Following ? __instance : null;", and in AfterCount, for the host, TellBegun() at step 0.
    // Expected then: the two of the host fail, by more than half a second.
    [Scenario("round-bell")]
    internal sealed class RoundBellProof : SweepSession, IAutoTestScenario
    {
        private const string Nobody = "nobody", TheHost = "host", TheGuest = "guest", AtReady = "ready", OverTheBell = "bell";
        private const int StandsMs = 900, LimitMs = 100, OverFromMs = 2700; // after "ready"; the bell is due 3.25 s after it
        private const float LimitSec = 30f;

        private static RoundBellProof? _present;
        private static readonly Type Countdown = AccessTools.Inner(typeof(PvpController), "<StartBattle>c__Iterator0");
        private static readonly System.Reflection.FieldInfo CountStep = AccessTools.Field(Countdown, "$PC");

        private bool _stands;       // this game is the one that will stand still
        private string _when = "";
        private long _readyAt, _awakeAt, _bellAt; // 0: not yet

        public RoundBellProof(IScenarioHost test) : base(test, true)
        {
            _present = this;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(Countdown, "MoveNext"), prefix: new HarmonyMethod(typeof(RoundBellProof), nameof(BeforeCountStep)),
                                    postfix: new HarmonyMethod(typeof(RoundBellProof), nameof(AfterCountStep)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayAudio)), postfix: new HarmonyMethod(typeof(RoundBellProof), nameof(Heard)));
        }

        private static void BeforeCountStep(object __instance, out int __state) => __state = (int)CountStep.GetValue(__instance);

        private static void AfterCountStep(int __state)
        {
            if (__state != 0 || _present == null) return;
            _present._readyAt = PauseSync.WorldMs;
            if (_present._when == AtReady) _present.StandStill();
        }

        private static void Heard(string __0)
        {
            if (__0 == "MetalBell" && _present != null && _present._bellAt == 0) _present._bellAt = PauseSync.WorldMs;
        }

        private void StandStill()
        {
            if (!_stands || _awakeAt != 0) return;
            LaneLink.Nap(StandsMs);
            _awakeAt = PauseSync.WorldMs;
        }

        private static readonly string[][] Steps = // name, who stands still, when
        {
            new[] { "first-round-host-long", TheHost, AtReady },
            new[] { "later-round-host-long", TheHost, AtReady },
            new[] { "first-round-guest-long", TheGuest, AtReady },
            new[] { "later-round-guest-over-bell", TheGuest, OverTheBell },
            new[] { "later-round-nobody-long", Nobody, "" }
        };

        public override Func<IEnumerable<string>> StepNames => Names;

        private static IEnumerable<string> Names()
        {
            foreach (string[] step in Steps) yield return step[0];
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            foreach (string[] step in Steps)
            {
                string[] one = step;
                yield return Only(one[0], () => Round(one[0], one[1], one[2]));
            }
        }

        private IEnumerator Round(string name, string who, string when)
        {
            bool first = name.StartsWith("first", StringComparison.Ordinal);
            if (!first)
            {
                yield return Load(Arena.Scene);
                yield return Bell();
            }
            Order("arm", who, when);
            yield return Until("armed", LimitSec, () => HostSays("armed") && GuestSays() == "armed");
            if (first) yield return Load(Arena.Scene);
            else
            {
                Wizard(0).health.CurrentHealthValue = 0;
                Wizard(0).fsm.ChangeState("Dead");
            }
            yield return Until("bell-on-the-host", LimitSec, () => _bellAt != 0);
            Order("heard");
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(';');
            if (said.Length != 2)
            {
                Test.Fail(name, "the guest heard no bell");
                yield break;
            }
            long guest = long.Parse(said[0], CultureInfo.InvariantCulture), awake = long.Parse(said[1], CultureInfo.InvariantCulture);
            long due = when == OverTheBell ? Math.Max(_bellAt, awake) : _bellAt, late = guest - due;
            // Without this the step says nothing: the game that was to stand still did not, or not over the bell.
            bool tested = who == Nobody || (who == TheHost ? _awakeAt : awake) != 0 && (when != OverTheBell || awake > _bellAt);
            string what = $"the guest's bell {late} ms after {(due == _bellAt ? "the host's" : "its game went on, which stood still over the host's")}, at most {LimitMs}; "
                + $"the host's rang {_bellAt - _readyAt} ms after its \"ready\"{(tested ? "" : "; nothing was tested: no game stood still as it should")}";
            if (tested && Math.Abs(late) <= LimitMs) Test.Pass(name, what);
            else Test.Fail(name, what);
        }

        protected override void Judge(bool isHost) { }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            switch (order[1])
            {
                case "arm":
                    if (isNew)
                    {
                        _stands = order[2] == (Test.IsHostRole ? TheHost : TheGuest);
                        _when = order[3];
                        _readyAt = _awakeAt = _bellAt = 0;
                    }
                    Answer(order, "armed");
                    break;
                case "heard":
                    if (!Test.IsHostRole && _bellAt != 0) Answer(order, _bellAt.ToString(CultureInfo.InvariantCulture) + ";" + _awakeAt.ToString(CultureInfo.InvariantCulture));
                    break;
            }
            if (_when == OverTheBell && _readyAt != 0 && PauseSync.WorldMs - _readyAt >= OverFromMs) StandStill();
        }
    }
}
#endif

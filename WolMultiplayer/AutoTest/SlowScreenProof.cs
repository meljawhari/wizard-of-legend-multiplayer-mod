#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // slow-guest   the guest's game has 15 pictures a second (fps=120,15 in the suite)
    // slow-host    the host's has (fps=15,120)
    // Below 20 a second each news of the host comes more than 0.05 s after the one before, and two rules took that for lost messages (package SLOWNEWS).
    //   slow-cast-ends   the guest casts an Earth Jump that still has to rest on the host. Its wizard must leave the cast before it lands: the landing strikes, on that screen alone.
    //                    Without the fix: in Network/CopiedCast.cs, EndsWithoutABlow, "> SteadySec". Expected then: it lands.
    //                    slow-guest alone, without LatestNews: let PlayerStateSync.LooksThrough return false for any passed news. Expected then: both steps fail.
    //   slow-charges     the host's own volley is empty, and the clock of the guest's copy of it runs half a second behind (as friends-charges in volley-edge). Each charge must
    //                    come back there with the host's. Without the fix: in Network/SkillCharges.cs, Hear, "<= SteadySec". Expected then: each comes 0.2 s late, as the copy only
    //                    takes the host's count when it has differed for 0.15 s, and it looks 15 times a second.
    // The guest's screen shows a cast that the host never had, so the recordings are not compared (nocompare in the suite), as in refused-cold.
    [Scenario("slow-guest")]
    [Scenario("slow-host")]
    internal sealed class SlowScreenProof : SweepSession, IAutoTestScenario
    {
        private const string Leap = "UseEarthJump", Volley = "ShootFireArc", CastEnds = "slow-cast-ends", Charges = "slow-charges";
        private const int Slot = 2; // of the leap, and of the volley in the loadout of the test
        private const float LimitSec = 15f, ChargesSec = 25f, SettleSec = 2.5f /* longer than the leap */, RestSec = 12f, TapSec = 0.1f, BehindSec = 0.5f;
        // The latest that a charge may come back here, seen from the frame in which the host has it and can send it: the host sends 60 times a second, and with more pictures than that it can miss its turn
        // by one of them (2 x 17 ms); the way, and by how much the two clocks may differ (15, a round trip took 2 to 14 ms); and the picture of this screen that the news waits for, by its own length.
        // Without the fix the copy waits 0.15 s more, and another picture.
        private const long SendsMs = 2 * 1000 / 60, WayMs = 15;
        private const float SlowSec = 0.055f;           // a picture longer than CopiedCast's limit, or nothing is proven
        private const float StallSec = 0.1f;            // a longer one is the computer's own, not the rate of this test: on such a try a red verdict does not count

        private static SlowScreenProof? _running;
        private Player? _watched;
        private int _casts, _landed;
        private float _castAt, _castSec;
        private bool _press, _down;
        private float _releaseAt;
        private readonly List<long> _back = new List<long>(); // when each charge of the host's wizard came back here, by the host's clock
        private readonly List<int> _waited = new List<int>(); // ms of the picture that ended then
        private bool _watches;
        private int _had = -1, _clock = -1;
        private float _longest; // picture of this screen since the order

        public SlowScreenProof(IScenarioHost test) : base(test, false)
        {
            _running = this;
            GuestClaims.BelieveAll = true; // the guest gives itself the leap
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthJump), nameof(Player.UseEarthJump.OnLanding)), prefix: new HarmonyMethod(typeof(SlowScreenProof), nameof(Lands)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthJump), nameof(Player.UseEarthJump.OnExit)), prefix: new HarmonyMethod(typeof(SlowScreenProof), nameof(Leaves)), postfix: new HarmonyMethod(typeof(SlowScreenProof), nameof(HasLeft)));
            if (!test.IsHostRole) InputCapture.SetScriptedProvider(Poll);
            // After the host's news (605). A scenario has its turn at the beginning of a frame: there each charge was seen a whole picture after it was back, and 20 to 75 ms were 84 to 170 (2026-12-30_13-55-56).
            Pump.Add(607, "slow screen", () =>
            {
                if (ReferenceEquals(_running, this) && _watches) WatchFriend();
            });
        }

        // The game calls OnLanding also as a leap is left before it lands (BaseJumpState.OnExit). Nothing strikes then: the first rehearsal counted that as a landing (2026-12-30_13-20-35).
        private static bool _leaves;
        private static void Leaves() => _leaves = true;
        private static void HasLeft() => _leaves = false;

        private static void Lands(Player.UseEarthJump __instance)
        {
            if (_running != null && !_leaves && ReferenceEquals(__instance.parent, Wizard(Guest))) _running._landed++;
        }

        public override Func<IEnumerable<string>> StepNames => () => new[] { CastEnds, Charges };

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            if (Test.Wants(CastEnds)) yield return EachTime(() => UntilMet(CastEnds, CastEndsInTime));
            if (Test.Wants(Charges)) yield return EachTime(() => UntilMet(Charges, ChargesComeBack));
        }

        private IEnumerator CastEndsInTime(Attempt attempt)
        {
            Order("arm");
            yield return Within(LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            Order("press");
            var cooldown = Wizard(Guest).assignedSkills[Slot].cooldownRef;
            cooldown.Reset();
            cooldown.remainingTimeStopwatchID = ChaosStopwatch.Begin(RestSec, false, 0f, 0, 0); // as CooldownManager.StartCooldownTimer
            cooldown.IsCharging = true;
            yield return Within(LimitSec, () => Number(0) > 0f);
            yield return Wait(SettleSec);
            float picture = SlowPicture(Number(3));
            string detail = $"casts: {Number(0)} on the guest's screen, {_casts} on the host's, whose wizard refuses it as it must; there it lasted {Number(1):F2} s and landed {Number(2)} times, a picture of the slow game {picture * 1000f:F0} ms";
            bool isProof = Number(0) == 1f && _casts == 0 && picture > SlowSec;
            bool good = isProof && Number(2) == 0f && GuestSays().EndsWith(" free", StringComparison.Ordinal);
            if (!good && Mathf.Max(Number(4), _longest) > StallSec && attempt.Again($"a picture of {Mathf.Max(Number(4), _longest) * 1000f:F0} ms; {detail}")) yield break;
            Check(CastEnds, good, (isProof ? "" : "proves nothing, no refused cast on a slow screen; ") + detail);
        }

        private IEnumerator ChargesComeBack(Attempt attempt)
        {
            var wizard = Wizard(0);
            yield return Within(LimitSec, () => IsFree(wizard) && wizard.assignedSkills[Slot]?.skillID == Volley && !wizard.assignedSkills[Slot].cooldownRef.OnChargeDelay);
            var volley = wizard.assignedSkills[Slot];
            volley.cooldownRef.Reset();
            int most = volley.cooldownRef.MaxChargeCount;
            yield return Wait(1f);
            Order("watch");
            yield return Within(LimitSec, () => GuestSays() == "ready");
            volley.cooldownRef.chargeCount = 0;
            PlayerStateSync.CountMissing(wizard, volley);
            yield return Within(ChargesSec, () => volley.cooldownRef.chargeCount >= most);
            yield return Wait(1f);
            Order("say");
            yield return Within(LimitSec, () => GuestSays().StartsWith("at ", StringComparison.Ordinal));
            string[] said = GuestSays().Split(' ');
            float picture = SlowPicture(said.Length > 1 && float.TryParse(said[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float there) ? there : 0f);
            var back = said.Skip(3).Select(s => long.Parse(s.Split(':')[0])).ToList();
            var limits = said.Skip(3).Select(s => SendsMs + WayMs + long.Parse(s.Split(':')[1])).ToList();
            string detail = $"charges came back on the guest's screen after the host's by {string.Join(", ", back.Take(_back.Count).Select((t, i) => $"{t - _back[i]} of {limits[i]} ms").ToArray())} (at most {SendsMs} until it is sent, {WayMs} for the way, the rest for the picture there that was still to end); "
                + $"{_back.Count} of {most} on the host's, {back.Count} on the guest's; a picture of the slow game {picture * 1000f:F0} ms";
            bool isProof = most > 1 && _back.Count == most && picture > SlowSec;
            float longest = Mathf.Max(_longest, said.Length > 2 && float.TryParse(said[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float stood) ? stood : 0f);
            bool good = isProof && back.Count == most && !back.Where((t, i) => Math.Abs(t - _back[i]) > limits[i]).Any();
            if (!good && longest > StallSec && attempt.Again($"a picture of {longest * 1000f:F0} ms; {detail}")) yield break;
            Check(Charges, good, (isProof ? "" : "proves nothing; ") + detail);
        }

        private static float SlowPicture(float there) => Mathf.Max(there, Time.smoothDeltaTime);

        private void Check(string name, bool good, string detail)
        {
            if (good) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        // "<casts> <s in the cast> <landings> <s of a picture> <s of the longest one> <free or the state>"
        private float Number(int which)
        {
            string[] said = GuestSays().Split(' ');
            return said.Length > 5 && float.TryParse(said[which], NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ? number : 0f;
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            var wizard = Wizard(Guest);
            if (wizard == null) return;
            if (_watched != wizard)
            {
                _watched = wizard;
                wizard.skillEnterEventHandlers += skill =>
                {
                    if (!(skill is Player.UseEarthJump)) return;
                    _casts++;
                    _castAt = Time.unscaledTime;
                };
            }
            _longest = isNew && order[1] != "say" ? 0f : Mathf.Max(_longest, Time.unscaledDeltaTime);
            string picture = Time.smoothDeltaTime.ToString("F4", CultureInfo.InvariantCulture);
            if (order[1] == "watch" || order[1] == "say")
            {
                if (isNew && order[1] == "watch")
                {
                    _back.Clear();
                    _waited.Clear();
                    _had = _clock = -1;
                }
                _watches = order[1] == "watch";
                if (!Test.IsHostRole) Answer(order, order[1] == "watch" ? "ready" : string.Join(" ", new[] { "at", picture, _longest.ToString("F3", CultureInfo.InvariantCulture) }.Concat(_back.Select((t, i) => $"{t}:{_waited[i]}")).ToArray()));
                return;
            }
            if (order[1] == "arm")
            {
                if (isNew && !Test.IsHostRole) CaughtProof.Equip(Leap);
                if (!IsFree(wizard) || wizard.assignedSkills[Slot]?.skillID != Leap) return;
                if (PlayerStateSync.ColdRest(wizard, Slot) > 0f) wizard.assignedSkills[Slot].cooldownRef.Reset();
                Answer(order, "ready");
                return;
            }
            if (isNew)
            {
                _casts = _landed = 0;
                _castSec = 0f;
                _press = !Test.IsHostRole;
            }
            if (wizard.fsm.currentState is Player.UseEarthJump) _castSec = Time.unscaledTime - _castAt;
            if (!Test.IsHostRole)
                Answer(order, string.Format(CultureInfo.InvariantCulture, "{0} {1:F2} {2} {3} {4:F3} {5}", _casts, _castSec, _landed, picture, _longest, IsFree(wizard) ? "free" : "busy"));
        }

        // Both screens. The guest's clock is put back each time it begins.
        private void WatchFriend()
        {
            var cooldown = Wizard(0)?.assignedSkills[Slot]?.cooldownRef;
            if (cooldown == null) return;
            if (_had >= 0 && cooldown.chargeCount > _had)
            {
                _back.Add(NetManager.LocalClockMs + (Test.IsHostRole ? 0 : NetManager.HostClockOffsetMs));
                _waited.Add(Mathf.CeilToInt(Time.unscaledDeltaTime * 1000f));
            }
            _had = cooldown.chargeCount;
            if (Test.IsHostRole || cooldown.chargeCount >= cooldown.MaxChargeCount || cooldown.remainingTimeStopwatchID == _clock) return;
            _clock = cooldown.remainingTimeStopwatchID;
            Diagnostics.SyncRecorder.StepApart("a charge comes back later");
            ChaosStopwatch.ReduceTimeRemaining(_clock, -BehindSec);
        }

        private InputState Poll()
        {
            var state = new InputState();
            const string button = "Skill2";
            if (_down)
            {
                _down = Time.unscaledTime < _releaseAt;
                (_down ? state.HeldButtons : state.ReleasedButtons).Add(button);
                return state;
            }
            if (!_press || Wizard(0) == null || Own == null || !IsFree(Own)) return state;
            _press = false;
            state.AimVector = Own.transform.position.x < Wizard(0).transform.position.x ? Vector2.left : Vector2.right; // not at the host
            state.PressedButtons.Add(button);
            state.HeldButtons.Add(button);
            _down = true;
            _releaseAt = Time.unscaledTime + TapSec;
            return state;
        }

        protected override void Judge(bool isHost) { } // each step says so itself
    }
}
#endif

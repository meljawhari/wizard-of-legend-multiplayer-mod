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
    // charge-rests          in the hub
    // charge-rests-versus   in the arena
    // Many relics shorten the rest of the arcana (KillsLowerCDs, WaterArcanaCountItem, ReduceCDWithBasicFinalHit). The guest's volley waits for its charges, and the same time is taken off its clock
    // on both screens, on the guest's first, as with everything its own wizard does. After the host's news of a charge the next one must come at the same time on both.
    //   carried-over   it takes off more than the charge still lacked: the game takes the rest off the next charge
    //   just-begun     it comes in the picture in which the charge came back on the guest's screen, before the host's news of it
    // The line takes 100 ms for a round trip (latency= in the suite): by so much the guest's own wizard is ahead of the host's news, and its charge is back before them.
    // Without the fix: in Network/SkillCharges.cs let TakenOffNext begin with "return 0f;". Expected then: both steps fail, the guest's clock runs longer by about what was taken off the next charge.
    [Scenario("charge-rests")]
    [Scenario("charge-rests-versus")]
    internal sealed class ChargeRestsProof : SweepSession, IAutoTestScenario
    {
        private const string Volley = "ShootFireArc", CarriedOver = "carried-over", JustBegun = "just-begun";
        private const int Slot = 2; // as in the loadout of the test
        private const float LimitSec = 20f;
        private const float Part = 0.4f;      // of a whole rest: at least so much goes off the next charge
        private const float RestSec = 3f;     // instead of the 0.63 s of this volley: the third charge was due while the clocks were read (2026-12-31_20-26-46)
        private const float HeardSec = 0.3f;  // the news of the charge has come by then
        private const float StallSec = 0.1f;

        private float _longest;      // picture of this screen since the order
        private int _had;
        private float _tookAt = -1f; // unscaled time
        private float _took;         // s
        private int _hostHad;        // by its last news
        private string _says = "";

        public ChargeRestsProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal)) { }

        public override Func<IEnumerable<string>> StepNames => () => new[] { CarriedOver, JustBegun };

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            if (Versus)
            {
                yield return Load(Arena.Scene);
                yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            }
            if (Test.Wants(CarriedOver)) yield return EachTime(() => UntilMet(CarriedOver, attempt => Rests(CarriedOver, attempt)));
            if (Test.Wants(JustBegun)) yield return EachTime(() => UntilMet(JustBegun, attempt => Rests(JustBegun, attempt)));
        }

        private static Cooldown? Clock => Wizard(Guest)?.assignedSkills?[Slot] is { skillID: Volley } volley ? volley.cooldownRef : null;

        // Cooldown.MaxTime goes by the numbers of the arcana, if it has them.
        private static void Lengthen(Cooldown cooldown)
        {
            cooldown.statData = null;
            cooldown.MaxTime = RestSec;
        }

        // When the next charge comes back, ms of the host's clock.
        private static float NextAt(Cooldown cooldown) =>
            NetManager.LocalClockMs + (NetManager.IsHost ? 0 : NetManager.HostClockOffsetMs) + ChaosStopwatch.GetRemainingTime(cooldown.remainingTimeStopwatchID) * 1000f;

        // "<what> <number> <number>", the guest's answer.
        private float Number(string what, int which)
        {
            string[] said = GuestSays().Split(' ');
            return said[0] == what && said.Length > which && float.TryParse(said[which], NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ? number : -1f;
        }

        private IEnumerator Rests(string step, Attempt attempt)
        {
            Order("full");
            yield return Within(LimitSec, () => Clock != null && IsFree(Wizard(Guest)) && GuestSays() == "full");
            yield return Wait(0.5f);
            var cooldown = Clock!;
            Lengthen(cooldown);
            cooldown.chargeCount = 0;
            PlayerStateSync.CountMissing(Wizard(Guest), Wizard(Guest).assignedSkills[Slot]);
            Order(step);
            // The guest takes it off as the second charge is coming or has just come, and says how much.
            yield return Within(LimitSec, () => (Number("took", 1) > 0f || Number("at", 1) > 0f) && (step == CarriedOver || cooldown.chargeCount >= 2));
            float took = Mathf.Max(Number("took", 1), Number("at", 1)), rest = cooldown.RemainingTime, whole = cooldown.MaxTime;
            int had = cooldown.chargeCount, most = cooldown.MaxChargeCount;
            if (took <= 0f) yield break; // Within has said so
            cooldown.ReduceRemainingTime(took);
            float carried = had == 1 ? took - rest : took;
            yield return Within(LimitSec, () => Number("at", 2) > 0f);
            float here = NextAt(cooldown), late = Number("at", 2) - here;
            // The clock of the guest is set in the picture in which the news comes; it leaves out the way back, which it takes for as long as the way there.
            var limit = TimeLimit.OfTheStream().And("for a picture on each screen", 2000f / 60f).And("that the guest is ahead", Mathf.Max(NetManager.LastRttMs, 0));
            string missed = most <= 2 ? "the volley holds too few charges"
                : Number("at", 4) != 1f ? "the host's news of the second charge was there first"
                : had != (step == CarriedOver ? 1 : 2) ? "the host had another count as it took the time off"
                : cooldown.chargeCount != 2 ? "the second charge did not come on the host"
                : carried * 1000f <= 2f * limit.Ms ? "too little of it went off the next charge" : "";
            bool isProof = missed == "";
            string detail = $"the next charge comes {late:F0} ms later on the guest's screen than on the host's ({limit}); {took:F2} s of a rest of {whole:F2} s taken off, {carried:F2} s of it off that charge; "
                + $"{cooldown.chargeCount} of {most} charges";
            bool good = isProof && limit.Holds(late);
            float longest = Mathf.Max(_longest, Number("at", 3));
            if (!good && (!isProof || longest > StallSec) && attempt.Again($"{missed}; a picture of {longest * 1000f:F0} ms; {detail}")) yield break;
            detail = (isProof ? "" : $"proves nothing, {missed}; ") + detail;
            if (good) Test.Pass(step, detail);
            else Test.Fail(step, detail);
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (isNew)
            {
                _longest = 0f;
                _had = 0;
                _tookAt = -1f;
                _says = "";
            }
            else _longest = Mathf.Max(_longest, Time.unscaledDeltaTime);
            var cooldown = Clock;
            if (cooldown == null || Test.IsHostRole) return;
            if (order[1] == "full")
            {
                if (isNew)
                {
                    Lengthen(cooldown);
                    Diagnostics.SyncRecorder.StepApart("the guest's arcana with charges is made full on each screen by itself");
                    cooldown.Reset();
                }
                if (cooldown.chargeCount >= cooldown.MaxChargeCount) Answer(order, "full");
                return;
            }
            Take(cooldown, order[1] == JustBegun);
            if (_says != "") Answer(order, _says);
            _had = cooldown.chargeCount;
        }

        protected override void Judge(bool isHost) { } // each step says its own

        // Guest: once in each step. The first charge has set its clock by the host's.
        private void Take(Cooldown cooldown, bool justBegun)
        {
            string Text(float number) => number.ToString("F3", CultureInfo.InvariantCulture);
            float whole = cooldown.MaxTime, rest = cooldown.RemainingTime;
            if (_tookAt >= 0f)
            {
                if (Time.unscaledTime - _tookAt >= HeardSec && !_says.StartsWith("at", StringComparison.Ordinal))
                    _says = string.Join(" ", new[] { "at", Text(_took), Text(NextAt(cooldown)), Text(_longest), _hostHad.ToString(CultureInfo.InvariantCulture) });
                return;
            }
            bool isTime = justBegun ? _had == 1 && cooldown.chargeCount == 2 : cooldown.chargeCount == 1 && rest > 0f && rest < whole * Part;
            if (!isTime) return;
            _took = justBegun ? whole * Part : whole * 2f * Part;
            _tookAt = Time.unscaledTime;
            _hostHad = PlayerStateSync.HostCharges(Own, Slot);
            Diagnostics.SyncRecorder.StepApart("the guest takes time off its rest before the host does");
            cooldown.ReduceRemainingTime(_took);
            _says = "took " + Text(_took);
        }
    }
}
#endif

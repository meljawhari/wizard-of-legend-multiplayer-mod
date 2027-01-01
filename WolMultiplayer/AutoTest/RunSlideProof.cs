#if DEBUG
using System;
using System.Collections;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // The guest runs up and down and lets go right after its wizard got fast, or right before. The host's clock for that is made
    // to run behind or ahead, as a long frame does it by chance.
    //   same-slides   the wizard slid as often on the host's screen as on the guest's, and in both ways of letting go as it should
    //   (comparison)  the burst of getting fast is on both screens or on neither
    //   slides-as-the-host    at the end the host's wizard slides, and the guest's copy looks another way as that begins. It must look and lie as the host's
    //                 before the slide is over. Without the fix (WizardFacing.PictureOf: without "PlayerSlide"): it does not
    //   was-apart     the host's clock alone would have decided otherwise, counted when the guest's word changes that
    //
    // Without the fix: in Network/SlideRule.cs, Slides, return here. Expected then: both fail; the host has the other three slides.
    // Without the fix: in Network/SlideRule.cs, FastIn, return null. Expected then: the comparison finds DashAirBurst on the host only.
    [Scenario("run-slide")]
    [Scenario("run-slide-versus")]
    internal sealed class RunSlideProof : SweepSession, IAutoTestScenario
    {
        private const int Runs = 6;             // even ones: let go when fast
        private const float ApartSec = 0.1f;    // the host's clock
        private const float BeforeSec = 0.05f;  // let go so long before the wizard gets fast
        private const float LimitSec = 60f, SettleSec = 1f, RestSec = 0.6f;
        private const string Slide = "PlayerSlide";

        private int _slides, _runs, _corrected;
        private int _run; // host: runs begun
        private bool _go, _slid, _running, _moved;
        private float _restUntil;
        private string _said = "", _looks = "not told";
        private const string Looks = "looks", AsHost = "as the host's", Other = "another way";
        private const float LooksSec = 5f;
        private FacingDirection _way;    // guest: the host's
        private bool _copySlid, _sameWay; // guest

        public RunSlideProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            if (!test.IsHostRole) InputCapture.SetScriptedProvider(Poll);
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            if (Versus)
            {
                yield return Load(Arena.Scene);
                yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            }
            Order("arm");
            yield return Until("guest-stands", 30f, () => GuestSays() == "ready");
            _slides = 0;
            _corrected = RunSlide.Corrected[Guest];
            Order("go");
            yield return Within(LimitSec, () => GuestSays().StartsWith(Runs + ",", StringComparison.Ordinal));
            yield return Wait(SettleSec);
            _said = GuestSays();
            _corrected = RunSlide.Corrected[Guest] - _corrected;
            yield return Within(LooksSec, () => IsFree(Wizard(0)));
            Order(Looks);
            Wizard(0).fsm.ChangeState(Slide, false);
            yield return Within(LooksSec, () => GuestSays() != "");
            _looks = GuestSays();
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            var wizard = Wizard(Guest);
            if (wizard == null || wizard.fsm == null) return;
            bool slides = wizard.fsm.currentStateName == Slide;
            if (slides && !_slid) _slides++;
            _slid = slides;
            if (Test.IsHostRole) PutApart(wizard);
            else if (order[1] == Looks) CopySlides(order, isNew);
            else if (order[1] == "arm")
            {
                _slides = 0;
                if (IsFree(wizard)) Answer(order, "ready");
            }
            else
            {
                _go = true;
                Answer(order, _runs + "," + _slides);
            }
        }

        private void CopySlides(string[] order, bool isNew)
        {
            var copy = Wizard(0);
            if (copy == null || copy.fsm == null) return;
            if (isNew)
            {
                Diagnostics.SyncRecorder.StepApart("the host's wizard slides another way");
                _way = copy.facingDirection;
                _copySlid = _sameWay = false;
                copy.facingDirection = _way == FacingDirection.Up ? FacingDirection.Right : FacingDirection.Up;
                copy.fsm.ChangeState(Slide, false);
            }
            if (copy.fsm.currentStateName == Slide)
            {
                _copySlid = true;
                string side = (_way == FacingDirection.Left ? FacingDirection.Right : _way).ToString();
                _sameWay = copy.facingDirection == _way && copy.anim.GetCurrentAnimatorStateInfo(0).IsName("Slide" + side);
            }
            else if (_copySlid) Answer(order, _sameWay ? AsHost : Other);
        }

        // Host: once in each run.
        private void PutApart(Player wizard)
        {
            if (!(wizard.fsm.currentState is Player.RunState run)) _moved = false;
            else if (!_moved)
            {
                _moved = true;
                if (_run++ % 2 == 0) ChaosStopwatch.ReduceTimeRemaining(RunSlide.ClockOf(run), -ApartSec);
                else ChaosStopwatch.ReduceTimeRemaining(RunSlide.ClockOf(run), ApartSec);
            }
        }

        private InputState Poll()
        {
            var state = new InputState();
            float now = Time.unscaledTime;
            if (!_go || Own == null || _runs >= Runs || now < _restUntil) return state;
            if (Own.fsm.currentState is Player.RunState run)
            {
                _running = true;
                if (_runs % 2 == 0 ? RunSlide.IsFast(run) : ChaosStopwatch.GetRemainingTime(RunSlide.ClockOf(run)) <= BeforeSec)
                {
                    _running = false;
                    _runs++;
                    _restUntil = now + RestSec;
                    return state;
                }
            }
            else if (_running)
            {
                _running = false; // something stopped it: the same run again
                return state;
            }
            state.MoveVector = _runs % 2 == 0 ? Vector2.up : Vector2.down;
            return state;
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            string what = $"{_slides} on the host, guest {_said} (runs, slides), expected {Runs / 2}";
            if (_slides == Runs / 2 && _said == $"{Runs},{Runs / 2}") Test.Pass("same-slides", what);
            else Test.Fail("same-slides", what);
            if (_looks == AsHost) Test.Pass("slides-as-the-host", _looks);
            else Test.Fail("slides-as-the-host", _looks == "" ? "the guest does not say" : _looks);
            // Counted when the answers differ, so without the fix there is none.
            if (_corrected >= Runs - 1) Test.Pass("was-apart", $"{_corrected} of {Runs} times");
            else Test.Fail("was-apart", $"{_corrected} of {Runs} times the host's clock alone would have decided otherwise");
        }
    }
}
#endif

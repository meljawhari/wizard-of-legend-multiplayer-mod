#if DEBUG
using System.Collections;
using System.Linq;
using System.Threading;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // freeze-guest, freeze-host                   in a boss's empty room, also with a second guest
    // freeze-guest-versus, freeze-host-versus     in the arena
    // One game stands still for 8 s while its wizard walks, as when its window is dragged. Its line is up all the time.
    //   told-<who>             everybody else reads whom they wait for, 2 to 4 s after it, and later that it goes on
    //   stops-<who>            the wizard of the frozen game ran, and does not run on. By its state: something may stand in its way
    //   cannot-be-hurt         guest frozen, co-op: a blow does nothing meanwhile
    //   can-be-hurt            guest frozen, versus: it does, or holding the window would save anyone
    //   old-presses            host frozen: what the guest pressed meanwhile does not come afterwards, one dash after the other
    //   first-dash             guest frozen: its first press, a moment after its game goes on, is a dash on both screens
    //   nobody-dropped         all are still in the session, and nobody was told otherwise
    //   plays-on               later one press of the guest is one dash on both screens
    //   in-sync-*              all screens show the same again
    //
    // Without the fix: in StandingStill.cs, Tick, begin with "return;". Expected then: told-*, stops-* and cannot-be-hurt fail.
    // Without the fix: in Network/NetManager.cs, FlushRemoteInput, leave out the line with AllAreOld. Expected then: old-presses fails.
    [Scenario("freeze-guest")]
    [Scenario("freeze-host")]
    [Scenario("freeze-guest-versus")]
    [Scenario("freeze-host-versus")]
    internal sealed class FreezeProof : SweepSession, IAutoTestScenario
    {
        private const string Scene = "IceBossLevel";
        private const int DashSlot = 1, FreezeMs = 8000, Damage = 10, FewestPresses = 5;
        private const float WalkSec = 0.4f, LimitSec = 30f;
        private const float StoppedAt = 3.5f, HitAt = 5f; // seconds after the order; the game stands still from 0.4 to 8.4 s
        private const float TellFrom = 2f, TellTo = 4.5f;
        private const float DashEverySec = 0.8f, DashUntil = 6f, TapSec = 0.1f;
        private const float RanAt = 1f, FirstPressAfter = 0.2f;
        private const float AfterSec = 5f; // longer than the dash needs to be ready again (4 s)

        private readonly int _frozen; // slot
        private float _orderAt, _toldAt, _backAt, _awakeAt;
        private bool _ran, _runsOn;               // the frozen wizard on this screen, before and after it had to stop
        private bool _slept, _hit, _walk, _tap, _down;
        private int _presses;
        private int _healthBefore, _healthAfter;
        private int _dashes;                      // of the first guest on this screen, since the count began
        private bool _dashing;

        public FreezeProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus"))
        {
            _frozen = test.ScenarioName.StartsWith("freeze-guest") ? Guest : 0;
            F4Notices.Apply();
            InputCapture.SetScriptedProvider(Poll);
        }

        protected override string? CannotRun => null;

        private InputState Poll()
        {
            var state = new InputState();
            if (_walk) state.MoveVector = new Vector2(1f, 0f);
            string dash = "Skill" + DashSlot;
            // Like a real button: one that is only held was never pressed, and no dash comes of it.
            if (_tap) state.HeldButtons.Add(dash);
            if (_tap && !_down) { state.PressedButtons.Add(dash); _presses++; }
            if (!_tap && _down) state.ReleasedButtons.Add(dash);
            _down = _tap;
            return state;
        }

        protected override IEnumerator Play()
        {
            yield return Load(Versus ? Arena.Scene : Scene);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            else yield return Until("wizards-free", 30f, () => Party().All(slot => IsFree(Wizard(slot))));
            yield return Wait(1f);

            Order("freeze");
            yield return Until("frozen-game-goes-on", LimitSec, () => _frozen == 0 ? _slept : GuestSays() != "");
            yield return Wait(AfterSec);
            int came = _dashes;
            if (_frozen != 0) CheckOneDash("first-dash", came);
            foreach (int slot in Party())
            {
                if (slot == 0 || slot == _frozen) continue;
                int guest = slot;
                yield return Until("guest-told-" + guest, LimitSec, () => GuestSays(guest) != "");
                Judge(NameOf(guest), GuestSays(guest));
            }
            if (_frozen != 0)
            {
                Judge("host", Seen);
                bool hurt = _healthAfter < _healthBefore;
                Check(Versus ? "can-be-hurt" : "cannot-be-hurt", _hit && hurt == Versus, $"health {_healthBefore} -> {_healthAfter}");
            }
            else
            {
                string[] pressed = GuestSays().Split(';'); // see Seen
                int dashed = int.Parse(pressed[4]), presses = int.Parse(pressed[5]);
                Check("old-presses", dashed > 0 && presses >= FewestPresses && came == 0,
                      $"while the host stood still the guest pressed {presses} times and dashed {dashed} times on its screen; afterwards {came} dashes on the host's");
            }
            Check("nobody-dropped", Party().All(slot => slot == 0 || NetManager.IsSlotConnected(slot)) && !F4Notices.ContainsSub("lost the connection"),
                  F4Notices.Describe());

            _dashes = 0;
            Order("dash");
            yield return Within(5f, () => _dashes > 0);
            yield return Wait(1f); // for a second one
            CheckOneDash("plays-on", _dashes);
            Order("rest");
            yield return CheckSync();
        }

        private void CheckOneDash(string name, int onHost)
        {
            string guest = GuestSays();
            Check(name, onHost == 1 && guest == "1;1", $"one press: {onHost} dashes on the host's screen; the guest says '{guest}' (dashes;presses)");
        }

        // When it was told, when that it is over, whether the frozen wizard ran and runs on, the first guest's dashes and presses.
        private string Seen => string.Join(";", new[] { Sec(_toldAt), Sec(_backAt), _ran ? "1" : "0", _runsOn ? "1" : "0", _dashes.ToString(), _presses.ToString() });
        private string Sec(float at) => (at == 0f ? -1f : at - _orderAt).ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

        private void Judge(string who, string seen)
        {
            string[] parts = seen.Split(';');
            float told = float.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture), back = float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
            Check("told-" + who, told >= TellFrom && told <= TellTo && back > told,
                  $"after {told:F1} s that it stands still, after {back:F1} s that it goes on (-1 = never)");
            bool ran = parts[2] == "1", runsOn = parts[3] == "1";
            Check("stops-" + who, ran && !runsOn, $"ran in the frozen game's first seconds: {ran}, still from {StoppedAt:F1} to {HitAt:F0} s: {runsOn}");
        }

        private void Check(string name, bool ok, string detail)
        {
            if (ok) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        protected override void EachFrame()
        {
            if (Wizard(Guest) == null) return;
            var wizard = Wizard(Guest);
            bool dashing = wizard.assignedSkills[DashSlot] != null && wizard.fsm.currentStateName == wizard.assignedSkills[DashSlot].skillID;
            if (dashing && !_dashing) _dashes++;
            _dashing = dashing;
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            now = Time.unscaledTime;
            if (isNew)
            {
                _orderAt = now;
                if (!Test.IsHostRole) _dashes = _presses = 0;
            }
            float since = now - _orderAt;
            switch (order[1])
            {
                case "freeze":
                    if (InputCapture.LocalSlot == _frozen) Freeze(order, since);
                    else Watch(order, now, since);
                    break;
                case "dash":
                    _walk = false;
                    _tap = InputCapture.LocalSlot == Guest && since < TapSec;
                    if (InputCapture.LocalSlot == Guest) Answer(order, $"{_dashes};{_presses}");
                    break;
                default:
                    _walk = _tap = false;
                    break;
            }
        }

        private void Freeze(string[] order, float since)
        {
            if (_slept)
            {
                if (Test.IsHostRole) return;
                if (_awakeAt < 0f) _awakeAt = Time.unscaledTime;
                float awake = Time.unscaledTime - _awakeAt;
                _tap = awake >= FirstPressAfter && awake < FirstPressAfter + TapSec;
                Answer(order, $"{_dashes};{_presses}");
                return;
            }
            _walk = since < WalkSec;
            if (_walk) return;
            _slept = true;
            Test.Note("stands-still", $"{FreezeMs} ms");
            LaneLink.Nap(FreezeMs); // this frame's input is already gone: the others last heard that it walks
            _dashes = 0;
            _awakeAt = -1f; // this frame's time is that from before
        }

        private void Watch(string[] order, float now, float since)
        {
            _tap = _frozen == 0 && InputCapture.LocalSlot == Guest && since > 1f && since < DashUntil && since % DashEverySec < TapSec;
            if (_toldAt == 0f && F4Notices.ContainsSub("Waiting for ")) _toldAt = now;
            if (_backAt == 0f && F4Notices.ContainsSub(" is back.")) _backAt = now;
            var wizard = Wizard(_frozen);
            if (wizard == null) return;
            bool runs = wizard.fsm.currentStateName == "Run";
            if (since >= RanAt && since < TellFrom) _ran |= runs;
            if (since >= StoppedAt && since < HitAt) _runsOn |= runs;
            if (Test.IsHostRole && !_hit && since >= HitAt)
            {
                _hit = true;
                _healthBefore = wizard.health.CurrentHealthValue;
                wizard.health.TakeDamage(new AttackInfo { skillID = "FreezeTest", damage = Damage });
                _healthAfter = wizard.health.CurrentHealthValue;
            }
            if (!Test.IsHostRole && _backAt != 0f) Answer(order, Seen);
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) Test.Pass("followed", F4Notices.Describe()); // the host has judged what this copy answered
        }
    }
}
#endif

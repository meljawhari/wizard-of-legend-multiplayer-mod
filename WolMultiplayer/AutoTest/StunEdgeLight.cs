#if DEBUG
using System.Collections;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // A step of stun-edge and stun-edge-versus: as refused-cast, but the blow is a light one, and its stun is over on the host before the press has its turn there. The guest made that
    // cast before it saw the blow, which cuts it short on its own screen, so the host must not cast it alone (versus-match 2027-01-01_06-46-59, 195.1 s: a stun of 34 ms).
    //   light-blow-came    the host's wizard was stunned and free again while the press waited, or the case did not come about.
    //   light-blow-host    the host's wizard makes no cast of that press; light-blow-own, light-blow-friend: nobody keeps its cooldown, and its ball goes without a blast.
    //   light-blow-swing   the same with the basic arcana: its player's screen showed one swing more than the host made.
    //   light-blow-next    the next cast, made after the blow was shown, is made by the host as ever.
    // Without the fix: in Network/PressQueue.cs, WasCutByBlow, begin with "return false;". Expected then: light-blow-host fails with one cast, and light-blow-swing with as many swings.
    internal sealed partial class StunEdgeProof
    {
        private const string LightSwing = "light-swing", LightSwingOver = "light-swing-over";
        private const int LightHeldFrames = 2; // fewer than HeldFrames: the stun comes on top, and a friend's copy cast for 82 ms, which no game does by itself (2027-01-01_07-11-24)
        private const float LightStun = 0.14f; // of the game's 0.25 s: about 35 ms

        private bool _light, _lightStunned, _lightFree; // host: the blow is a light one; it stunned the wizard; that was over before the press had its turn
        private int _lightSwings;                       // the count as the lap began

        // Host, in place of the input's turn. True: the press may come.
        private bool LightBlowIsOver()
        {
            var wizard = Wizard(Guest);
            if (!_lightStunned)
            {
                Strike(stun: LightStun);
                _lightStunned = wizard.fsm.currentStateName == "Hurt";
                return !_lightStunned; // without a stun there is nothing to wait for, and light-blow-came says so
            }
            _lightFree = IsFree(wizard);
            return _lightFree;
        }

        private IEnumerator PlayLight()
        {
            _light = true;
            bool came = true;
            _refusedSkill = Fireball;
            yield return CastAndBlow();
            came &= _lightFree;
            Check("light-blow-host", _lightFree && _own.StartsWith("1") && _ballsOnHost == 0, $"casts of that press on the host, and waits for it: {_ballsOnHost}");
            Check("light-blow-own", _own == Refunded, $"on its player's screen: {_own}");
            Check("light-blow-friend", _friend == Refunded || _friend == "0, ready again" /* the blow was there first */, $"on the other guest's: {_friend}");

            yield return ReadyToCast();
            _balls = 0;
            Order("cast");
            yield return Wait(LookSec);
            Order("cast-over");
            yield return Within(LimitSec, () => GuestSays() != "" && GuestSays(Friend) != "");
            bool Cast(string says) => says.StartsWith("1, still waits");
            Check("light-blow-next", _balls == 1 && Cast(GuestSays()) && Cast(GuestSays(Friend)),
                $"the next cast: {_balls} on the host; on its player's screen {GuestSays()}; on the other guest's {GuestSays(Friend)}");

            yield return ReadyToCast();
            _refusedSkill = Swing;
            int before = _swings;
            _lightStunned = _lightFree = false;
            _blowFrames = 0;
            SyncRecorder.PressHeld(Guest, true);
            Order(LightSwing);
            yield return Within(LimitSec, () => _blowFrames < 0);
            yield return Wait(LookSec);
            int made = _swings - before;
            Order(LightSwingOver);
            yield return Within(LimitSec, () => GuestSays() != "" && GuestSays(Friend) != "");
            came &= _lightFree;
            Check("light-blow-swing", int.TryParse(GuestSays(), out int shown) && shown == made + 1, $"swings: {made} on the host, {GuestSays()} on its player's screen, {GuestSays(Friend)} on the other guest's");
            Check("light-blow-came", came, came ? "both times the stun was over before the press had its turn" : "nothing was tested: a press had its turn in the stun, or there was none");
            _light = false;
            _refusedSkill = Fireball;
            yield return Wait(SettleSec);
        }

        // True: the order was one of this step.
        private bool ObeyLight(string[] order, bool isNew)
        {
            if (order[1] != LightSwing && order[1] != LightSwingOver) return false;
            if (Test.IsHostRole || !isNew) return true;
            if (order[1] == LightSwingOver) Answer(order, (_swings - _lightSwings).ToString());
            else
            {
                _lightSwings = _swings;
                _swing = InputCapture.LocalSlot == Guest;
                _button = Swing;
            }
            return true;
        }
    }
}
#endif

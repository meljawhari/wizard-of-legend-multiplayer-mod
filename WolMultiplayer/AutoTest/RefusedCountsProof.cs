#if DEBUG
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // refused-counts / -versus: the first guest strikes with its basic arcana. The host's wizard is hit before it meets that press, so it never begins that strike (playthrough-earth
    // 2026-12-30_17-08-13, 774.7 s). The host says that it holds the press, then the guest strikes, and the word from inside that strike calls the blow. Twice:
    //   held-*   The button stays down, and the guest casts another arcana after the stun. As that ends, the button strikes once more on all three screens: a wizard that stands asks for new
    //            presses only (IdleState.Update); one that comes out of a cast, a slide or a parry for buttons that are down. The guest lets go in that strike, once it has heard of the blow, and dashes as soon
    //            as the strike is over on its own screen: in the run that found this the host was in a strike too many then, and the dash was lost in it (774.98 s). A strike lets a dash through only near its end, and only for a button that is down then (SkillState.ExitToSkillOrRunOrIdle).
    //   let-go-* The guest lets go in the strike that never was, before the host hits its wizard, so before the word of the blow. After the stun it dashes.
    // Of each: one name for the strike that is real, on all three screens; no strike on the host that its player's screen does not have; and the dash, there too.
    // Without the fix (in PressCasts let NeverWas return at once): held-one-name and held-no-more fail on the host.
    [Scenario("refused-counts", -1)]
    [Scenario("refused-counts-versus", 2)]
    internal sealed class RefusedCountsProof : HubScenario
    {
        private const int Striker = 1, Rounds = 2;
        private const float SettleSec = 1f, HoldMostSec = 3f, InStrikeSec = 0.1f, AfterStunSec = 0.2f, LooksAfter = 1.2f, LimitSec = 12f, TapSec = 0.05f;
        private static readonly string[] Names = { "held", "let-go" };

        private static RefusedCountsProof? _running;
        private readonly StageFile _hostSays = new StageFile("refused-counts-host"), _guestSays = new StageFile("refused-counts-guest"), _friendSays = new StageFile("refused-counts-friend");
        private float _from, _strikeAt, _freeAt, _dashAt, _doneAt;
        private int _round, _strikes, _dashes, _strikesAtTheDash, _blows, _number, _real;
        private bool _holds, _hit, _wasStriking, _wasDashing, _wasHurt, _down, _letGo, _dashDown, _told, _between;
        private float _betweenAt;

        public RefusedCountsProof(IScenarioHost host, int menuIndex) : base(host, 2, menuIndex == 2)
        {
            if (!host.IsHostRole) return;
            _hostSays.Clear();
            _guestSays.Clear();
            _friendSays.Clear();
        }

        private static Player Wizard => GameController.playerScripts[Striker];
        private bool IsStriker => InputCapture.LocalSlot == Striker;
        private bool Held => _round == 0;

        protected override void Begin(float now)
        {
            _running = this;
            Wizard.AssignSkillSlot(0, "EarthSpikeBasic", false, false);
            if (IsHost) F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), nameof(NetManager.FlushRemoteInput)), prefix: new HarmonyMethod(typeof(RefusedCountsProof), nameof(MeetsNoPress)));
            StartRound(now);
        }

        // Host: the press waits until the blow has come.
        private static bool MeetsNoPress() => _running == null || !_running._holds;

        private void StartRound(float now)
        {
            _from = now;
            _strikeAt = _freeAt = _dashAt = _doneAt = 0f;
            _strikes = _dashes = _strikesAtTheDash = _blows = _number = _real = 0;
            _betweenAt = 0f;
            _hit = _down = _letGo = _dashDown = _told = _between = false;
        }

        private string Of(string word) => _round + " " + word;

        protected override void Drive(InputState state)
        {
            if (!IsStriker) return;
            float now = Time.unscaledTime;
            if (!_down && !_letGo && _hostSays.Read() == Of("holds"))
            {
                _down = true;
                state.PressedButtons.Add("Skill0");
                state.HeldButtons.Add("Skill0");
                return;
            }
            // Held: in the strike after the stun. The other: in the first, before the host has hit it.
            if (_down && _strikes == (Held ? 2 : 1) && now - _strikeAt >= (Held ? InStrikeSec : 0f) && (Held || !_wasHurt))
            {
                _down = false;
                _letGo = true;
                state.ReleasedButtons.Add("Skill0");
                return;
            }
            if (_down)
            {
                state.HeldButtons.Add("Skill0");
                if (Held) CastBetween(state, now);
            }
            if (!_letGo || _dashAt > 0f && !_dashDown) return;
            if (_dashDown)
            {
                if (now - _dashAt < TapSec) state.HeldButtons.Add("Skill1");
                else
                {
                    _dashDown = false;
                    state.ReleasedButtons.Add("Skill1");
                }
                return;
            }
            if (Held ? _wasStriking : _blows == 0 || _freeAt == 0f || now - _freeAt < AfterStunSec) return;
            _dashAt = now;
            _dashDown = true;
            state.MoveVector = Vector2.right;
            state.PressedButtons.Add("Skill1");
            state.HeldButtons.Add("Skill1");
        }

        // Its end finds the strike's button down.
        private void CastBetween(InputState state, float now)
        {
            if (_betweenAt == 0f)
            {
                if (_blows == 0 || _freeAt == 0f || now - _freeAt < AfterStunSec) return;
                _betweenAt = now;
                _between = true;
                state.AimVector = Vector2.right;
                state.PressedButtons.Add("Skill2");
                state.HeldButtons.Add("Skill2");
            }
            else if (_between && now - _betweenAt < TapSec) state.HeldButtons.Add("Skill2");
            else if (_between)
            {
                _between = false;
                state.ReleasedButtons.Add("Skill2");
            }
        }

        protected override bool Act(float now)
        {
            bool striking = Wizard.fsm.currentState is Player.EarthSpikeBasic, hurt = Wizard.fsm.currentStateName == "Hurt", dashing = Wizard.fsm.currentState is Player.BaseDashState;
            if (striking && !_wasStriking)
            {
                _strikes++;
                _strikeAt = now;
                if (_blows > 0) // the real one
                {
                    _real++;
                    if (_number == 0) _number = AttackDice.LastCast(Striker, 0).Number;
                }
            }
            if (hurt && !_wasHurt) _blows++;
            if (!hurt && _wasHurt) _freeAt = now;
            if (dashing && !_wasDashing)
            {
                _dashes++;
                _strikesAtTheDash = _real;
            }
            _wasStriking = striking;
            _wasHurt = hurt;
            _wasDashing = dashing;
            if (IsStriker && _blows == 0 && _strikes == 1 && (Held || _letGo)) _guestSays.Write(Of("struck"));
            if (IsHost) HoldAndHit(now);

            // The dash is over long after, or never came.
            if (_doneAt == 0f && (IsStriker ? _dashAt > 0f && now - _dashAt > LooksAfter : IsHost ? _guestSays.Read().StartsWith(Of("over"), System.StringComparison.Ordinal) : _hostSays.Read() == Of("over"))) _doneAt = now;
            if (_doneAt == 0f && now - _from < LimitSec) return false;
            if (!_told)
            {
                _told = true;
                string says = $"over;{_blows};{_strikes};{_real};{_number};{_dashes};{_strikesAtTheDash}";
                if (IsHost) _hostSays.Write(Of("over"));
                else (IsStriker ? _guestSays : _friendSays).Write(Of(says));
            }
            if (IsHost)
            {
                int[]? own = Numbers(_guestSays), friend = Numbers(_friendSays);
                if ((own == null || friend == null) && now - _from < 2f * LimitSec) return false;
                Judge(own, friend);
                _hostSays.Write(Of("judged"));
            }
            else if (_hostSays.Read() != Of("judged") && now - _from < 3f * LimitSec) return false;
            if (++_round == Rounds)
            {
                _running = null;
                return true;
            }
            StartRound(now);
            return false;
        }

        private int[]? Numbers(StageFile file)
        {
            string[] says = file.Read().Split(';');
            return says[0] != Of("over") || says.Length != 7 ? null : says.Skip(1).Select(n => int.Parse(n, CultureInfo.InvariantCulture)).ToArray();
        }

        private void HoldAndHit(float now)
        {
            if (_hit || now - _from < SettleSec) return;
            if (!_holds)
            {
                if (!PlayerStateSync.IsFree(Wizard)) return;
                SyncRecorder.PressHeld(Striker, _holds = true);
                _hostSays.Write(Of("holds"));
            }
            bool struck = _guestSays.Read() == Of("struck");
            if (!struck && now - _from < SettleSec + HoldMostSec) return;
            _hit = true;
            if (struck)
            {
                var by = GameController.playerScripts[0];
                Wizard.health.invulnerable = false;
                Wizard.health.TakeDamage(new AttackInfo
                {
                    entity = by, skillID = "RefusedCounts", damage = 1, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = by.transform.position,
                }, by);
            }
            _holds = false;
            SyncRecorder.PressHeld(Striker, false);
        }

        // Host. Of a screen: blows, strikes, those after the blow, the number of the first of these, dashes, and the strikes after the blow when it dashed.
        private void Judge(int[]? own, int[]? friend)
        {
            string name = Names[_round];
            int real = Held ? 1 : 0;
            // The moment: one blow, the player's screen one refused strike ahead of the host, as many real ones after it as its button asks for, and its dash.
            bool played = own != null && friend != null && _blows == 1 && own[0] == 1 && own[1] == 1 + real && own[2] == real && own[4] == 1 && _strikes == _real;
            string says = $"on the host {_blows} blows, {_strikes} strikes, {_real} after the blow, the first of them number {_number}, {_dashes} dashes; on its player's screen {Told(own)}; on the friend's {Told(friend)}";
            says += $"; planned: on the host 1 blow and no strike before it; on its player's screen 1 blow, {1 + real} strikes, {real} after the blow, 1 dash";
            Check(name + "-never-was", played, (played ? "" : "nothing was tested: ") + says);
            if (!played) return;
            if (Held) Check(name + "-one-name", _number == 1 && own![3] == 1 && friend![3] == 1, $"the number of the strike after the stun: {_number} on the host, {own![3]} on its player's screen, {friend![3]} on the friend's");
            Check(name + "-no-more", _real == real && friend![2] == real, $"strikes after the blow: {_real} on the host, {friend![2]} on the friend's screen, {real} on its player's");
            Check(name + "-dash", _dashes == 1 && friend[4] == 1 && _strikesAtTheDash == real, $"dashes: {_dashes} on the host, after {_strikesAtTheDash} strikes, {friend[4]} on the friend's screen");
        }

        private static string Told(int[]? screen) => screen == null ? "no word" : $"{screen[0]}, {screen[1]}, {screen[2]}, number {screen[3]}, {screen[4]}";
    }
}
#endif

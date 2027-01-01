#if DEBUG
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // speed-per-rest / -versus: a guest wears the relic that makes it faster for 2.5 s with each cast, by 12 % for each arcana that rests, and one rests all the time. It strikes four times. The
    // host's wizard is hit before it meets the second and the third press, so it never begins those strikes: the second while the speed of the first still runs, the third while there is none.
    // The host says that it holds the press, then the guest strikes, and the word from inside that strike calls the blow.
    // The speed is read once the wizard stands: a strike has a speed of its own while it lasts (MeleeAttackState.SetMoveSpeedAndCancelThreshold).
    // Without the fix (let SpeedPerRest.NeverWas return at once): "as-before" and "none-left" fail on the guest.
    [Scenario("speed-per-rest", -1)]
    [Scenario("speed-per-rest-versus", 2)]
    internal sealed class SpeedPerRestProof : HubScenario
    {
        private const int Striker = 1, RestingSlot = 2;
        private const float RestsFor = 60f, Bonus = 0.12f, LooksAfter = 0.3f, Alike = 0.15f, DoneAt = 9f, Hair = 0.005f;
        private static readonly float[] StrikeAt = { 2f, 3.2f, 5.8f, 7.6f };
        private static readonly float[] HoldFrom = { 0f, 2.8f, 5.4f, 0f }; // 0: the host's wizard strikes too

        private static SpeedPerRestProof? _running;
        private readonly StageFile _guestSays = new StageFile("speed-per-rest-guest"), _hostSays = new StageFile("speed-per-rest-host");
        private readonly int[] _taps = new int[4]; // 0 to come, 1 down, 2 over
        private readonly bool[] _hit = new bool[4], _looked = new bool[4];
        private readonly float[] _value = new float[4], _speed = new float[4], _until = new float[4];
        private float _from, _plain, _hurtAt;
        private int _strikes, _putBackBefore, _blows, _resting;
        private bool _holds, _wasStriking, _wasHurt;

        public SpeedPerRestProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 2)
        {
            if (!host.IsHostRole) return;
            _guestSays.Clear();
            _hostSays.Clear();
        }

        private static Player Wizard => GameController.playerScripts[Striker];

        protected override void Begin(float now)
        {
            _from = now;
            _running = this;
            Wizard.AssignSkillSlot(0, "EarthSpikeBasic", false, false);
            Wizard.AssignSkillSlot(RestingSlot, "SummonTornado", false, false); // without charges: one that has a charge left is ready, whatever its clock says (Cooldown.Ready)
            Wizard.inventory.AddItem(MoveSpeedUpPerCD.staticID, false, true);
            RefusedColdProof.Rest(Wizard.assignedSkills[RestingSlot], RestsFor);
            _plain = Wizard.movement.moveSpeedStat.CurrentValue;
            _putBackBefore = SpeedPerRest.PutBack;
            if (IsHost) F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), nameof(NetManager.FlushRemoteInput)), prefix: new HarmonyMethod(typeof(SpeedPerRestProof), nameof(MeetsNoPress)));
        }

        // Host: the press waits until the blow has come.
        private static bool MeetsNoPress() => _running == null || !_running._holds;

        protected override void Drive(InputState state)
        {
            if (IsHost) return;
            for (int i = 0; i < StrikeAt.Length; i++)
            {
                if (_taps[i] == 2 || Time.unscaledTime - _from < StrikeAt[i]) continue;
                if (_taps[i] == 0 && HoldFrom[i] > 0f && _hostSays.Read() != "holds " + i) continue; // the host holds the press first
                if (_taps[i]++ == 0)
                {
                    state.PressedButtons.Add("Skill0");
                    state.HeldButtons.Add("Skill0");
                }
                else state.ReleasedButtons.Add("Skill0");
            }
        }

        protected override bool Act(float now)
        {
            float since = now - _from;
            bool striking = Wizard.fsm.currentState is Player.EarthSpikeBasic, hurt = Wizard.fsm.currentStateName == "Hurt";
            if (striking && !_wasStriking)
            {
                _strikes++;
                if (!IsHost) _guestSays.Write(_strikes.ToString());
            }
            if (hurt && !_wasHurt)
            {
                _hurtAt = now;
                _blows++;
            }
            _wasStriking = striking;
            _wasHurt = hurt;
            if (IsHost) for (int i = 1; i <= 2; i++) HoldAndHit(i, since);

            // After the blow for the two that never were, after the strike for the others.
            for (int i = 0; i < StrikeAt.Length; i++)
                if (!_looked[i] && (HoldFrom[i] > 0f ? _blows == i && now - _hurtAt >= LooksAfter : since >= StrikeAt[i] + LooksAfter) && PlayerStateSync.IsFree(Wizard))
                {
                    _looked[i] = true;
                    _resting += Wizard.assignedSkills.Count(arcana => arcana != null && !arcana.cooldownRef.Ready);
                    var relic = SpeedPerRest.Of(Wizard)!;
                    float left = SpeedPerRest.Left(relic);
                    _value[i] = left > 0f ? SpeedPerRest.Value(relic) : 0f;
                    _speed[i] = Wizard.movement.moveSpeedStat.CurrentValue;
                    _until[i] = Time.time + left; // the relic goes by the clock of the game
                }
            if (since < DoneAt) return false;

            _running = null;
            bool wasThere = _blows == 2 && _strikes == (IsHost ? 2 : 4) && _looked.All(looked => looked) && _resting == StrikeAt.Length;
            string says = $"{_blows} blows of 2, {_strikes} strikes on this screen of {(IsHost ? 2 : 4)}, looked {_looked.Count(looked => looked)} times of 4, and {_resting} arcana rested in all, 4 wanted";
            Check("two-never-were", wasThere, wasThere ? says : "nothing was tested: " + says);
            if (!wasThere) return true;
            Check("faster-with-a-strike", Is(0, Bonus) && Is(3, Bonus), $"{_value[0]:F2} after the first, {_value[3]:F2} after the last, {Bonus:F2} wanted; speed {_plain:F2}, {_speed[0]:F2}, {_speed[3]:F2}");
            Check("as-before", Is(1, Bonus) && Mathf.Abs(_until[1] - _until[0]) <= Alike, $"{_value[1]:F2} after the strike that never was, speed {_speed[1]:F2}; it ends {_until[1] - _until[0]:F2} s after that of the first, {Alike} at most");
            Check("none-left", Is(2, 0f), $"{_value[2]:F2} after the strike that never was, speed {_speed[2]:F2}, {_plain:F2} without the relic's");
            if (!IsHost) Check("put-back", SpeedPerRest.PutBack - _putBackBefore == 2, $"{SpeedPerRest.PutBack - _putBackBefore} times put back, 2 wanted");
            return true;
        }

        private bool Is(int strike, float bonus) => _looked[strike] && Mathf.Abs(_value[strike] - bonus) < Hair && (bonus > 0f ? _speed[strike] > _plain + Hair : Mathf.Abs(_speed[strike] - _plain) < Hair);

        private void HoldAndHit(int strike, float since)
        {
            if (_hit[strike] || since < HoldFrom[strike]) return;
            if (!_holds)
            {
                SyncRecorder.PressHeld(Striker, _holds = true);
                _hostSays.Write("holds " + strike);
            }
            if (_guestSays.Read() != (strike + 1).ToString()) return;
            _hit[strike] = true;
            var by = GameController.playerScripts[0];
            Wizard.health.invulnerable = false;
            Wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "SpeedPerRest", damage = 1, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = by.transform.position,
            }, by);
            _holds = false;
            SyncRecorder.PressHeld(Striker, false);
        }
    }
}
#endif

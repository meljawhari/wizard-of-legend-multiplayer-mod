#if DEBUG
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // refused-box / -versus: the guest casts an arcana, and the host's wizard is hit before it meets that press. What the cast strikes with on the guest's screen is a box out of the game's pool, and the word of
    // the refusal takes it back while it strikes. Then its turn in the pool comes again: it has to strike once and go. One that had been put away with its box on stayed for good, where its last use had
    // been (moments-1 2027-01-02_01-33-23, a stroke of Whirlpool that lay on both guests). The box of the cast is there for two steps of the physics only, so the test lets one strike in the name of
    // the same cast for as long as the word needs.
    // Without the fix (RefusedAttacks.End: area.Reset()): put-away and strikes-once fail on the guest.
    [Scenario("refused-box", -1)]
    [Scenario("refused-box-versus", 2)]
    internal sealed class RefusedBoxProof : HubScenario
    {
        private const int Caster = 1, Skill = 2;
        private const string Arcana = "UseWhirlwind";
        private const float SettleSec = 1f, LimitSec = 12f, TapSec = 0.05f, StrikesSec = 8f, AfterSec = 0.3f, OnceSec = 0.5f;

        private static RefusedBoxProof? _running;
        private readonly StageFile _hostSays = new StageFile("refused-box-host"), _guestSays = new StageFile("refused-box-guest");
        private float _from, _pressedAt, _goneAt, _againAt;
        private bool _holds, _hit, _wasCasting, _wasHurt, _down, _up;
        private int _casts, _blows;
        private AttackGeneric? _box;

        public RefusedBoxProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 2)
        {
            if (!host.IsHostRole) return;
            _hostSays.Clear();
            _guestSays.Clear();
        }

        private static Player Wizard => GameController.playerScripts[Caster];

        protected override void Begin(float now)
        {
            _running = this;
            _from = now;
            Wizard.AssignSkillSlot(Skill, Arcana, false, false);
            if (IsHost) F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), nameof(NetManager.FlushRemoteInput)), prefix: new HarmonyMethod(typeof(RefusedBoxProof), nameof(MeetsNoPress)));
        }

        // Host: the press waits until the blow has come.
        private static bool MeetsNoPress() => _running == null || !_running._holds;

        protected override void Drive(InputState state)
        {
            if (IsHost || _up) return;
            float now = Time.unscaledTime;
            if (!_down)
            {
                if (_hostSays.Read() != "holds") return;
                _down = true;
                _pressedAt = now;
                state.AimVector = Vector2.right;
                state.PressedButtons.Add("Skill" + Skill);
            }
            else if (now - _pressedAt >= TapSec)
            {
                _up = true;
                state.ReleasedButtons.Add("Skill" + Skill);
                return;
            }
            state.HeldButtons.Add("Skill" + Skill);
        }

        protected override bool Act(float now)
        {
            bool casting = Wizard.fsm.currentState is Player.UseWhirlwind;
            if (casting && !_wasCasting) _casts++;
            _wasCasting = casting;
            bool hurt = Wizard.fsm.currentStateName == "Hurt";
            if (hurt && !_wasHurt) _blows++;
            _wasHurt = hurt;
            bool over = IsHost ? HoldAndHit(now) : TakenBackAndAgain(now);
            if (!over && now - _from < LimitSec) return false;
            if (!over) Check(IsHost ? "never-was" : "put-away", false, (IsHost ? !_hit : _box == null) ? $"nothing was tested: {_casts} casts here, hit {_hit}"
                : IsHost ? "the guest was not done" : "the word of the refusal took nothing of the cast back");
            _holds = false;
            _running = null;
            if (IsHost) SyncRecorder.PressHeld(Caster, false);
            return true;
        }

        private bool HoldAndHit(float now)
        {
            if (_hit)
            {
                if (_guestSays.Read() != "over") return false;
                Check("never-was", _blows > 0 && _casts == 0, (_blows > 0 ? "" : "nothing was tested: ") + $"the host's wizard was hit {_blows} times before it met the press, and cast {_casts} times");
                return true;
            }
            if (now - _from < SettleSec) return false;
            if (!_holds)
            {
                if (!PlayerStateSync.IsFree(Wizard)) return false;
                SyncRecorder.PressHeld(Caster, _holds = true);
                _hostSays.Write("holds");
            }
            if (_guestSays.Read() != "struck") return false;
            _hit = true;
            var by = GameController.playerScripts[0];
            Wizard.health.invulnerable = false;
            Wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "RefusedBox", damage = 1, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = by.transform.position,
            }, by);
            _holds = false;
            SyncRecorder.PressHeld(Caster, false);
            return false;
        }

        private bool TakenBackAndAgain(float now)
        {
            if (_box == null)
            {
                if (_casts == 0) return false;
                SyncRecorder.StepApart("the guest lets a box of the pool strike in the name of its cast, and once more after the refusal");
                _box = PoolManager.GetPoolItem<AttackGeneric>();
                _box.CircleAttack(Wizard.transform.position, Wizard.skillCategory, Arcana, 1, false, 1f, StrikesSec);
                _guestSays.Write("struck");
                return false;
            }
            if (_goneAt == 0f)
            {
                if (_box.gameObject.activeSelf) return false;
                _goneAt = now;
                bool taken = _box.GetComponentsInChildren<Attack>(true).Any(RefusedAttacks.Gone.Contains);
                string wrong = StoredBoxes.Wrong();
                Check("put-away", taken && StoredBoxes.Looked > 0 && !StoredBoxes.IsOn(_box) && wrong == "", !taken ? "the word of the refusal did not take the box"
                    : $"taken back while it struck; its box is {(StoredBoxes.IsOn(_box) ? "still on" : "off")}; {StoredBoxes.Looked} used ones looked at. {wrong}");
                return false;
            }
            if (_againAt == 0f)
            {
                if (now - _goneAt < AfterSec) return false;
                // Its turn comes again: whoever strikes next takes the next one of the ring.
                for (int i = 0; i < 1000 && !ReferenceEquals(PoolManager.GetPoolItem<AttackGeneric>(), _box); i++) { }
                _box.CircleAttack(Wizard.transform.position, Wizard.skillCategory, Arcana, 1, false, 1f, 0f);
                _againAt = now;
                return false;
            }
            if (now - _againAt < OnceSec) return false;
            bool gone = !_box.gameObject.activeSelf && !StoredBoxes.IsOn(_box);
            Check("strikes-once", gone, $"{OnceSec} s after its next use, which strikes for two steps of the physics, the box is {(gone ? "gone" : "still there")}");
            if (!gone) _box.Reset();
            _guestSays.Write("over");
            return true;
        }
    }
}
#endif

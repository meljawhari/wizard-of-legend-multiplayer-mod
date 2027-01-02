#if DEBUG
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // As cast-cut and cast-back, with a swing of Shock Touch, whose lightning comes a while after the swing.
    // swing-cut / swing-cut-versus     the host's wizard strikes and is hit in the next moment. On the guest the copy moves at a fifth of
    //                                  the speed and has not struck when the news comes: it must strike all the same.
    //   Without the fix: in WizardHitSync.cs, FinishCast, begin with "return;". Expected then: cut-swing-still-strikes fails.
    // swing-cut-next / swing-cut-next-versus   the button stays down, and the host's wizard is hit in its second swing before that one strikes. The guest's copy is still in the
    //                                  first and has not struck: it must strike that one, and no more.
    //   Without the fix: in WizardHitSync.cs, FinishSwingBefore, begin with "return;". Expected then: swing-before-the-cut-strikes fails.
    // swing-cut-third / swing-cut-third-versus   the blow comes in the host's third swing before that one strikes, and the guest's copy has struck its first and stays in it, as in a
    //                                  game that stood still: it must make the second one all the same, and not the third.
    //   Without the fix: in WizardHitSync.cs, SwingOn, begin with "return;". Expected then: swings-behind-are-made-up fails.
    // swing-cut-struck / swing-cut-struck-versus   the same with the blow right after the host's second swing has struck.
    //   Without the fix: as above.
    // swing-unsaid / swing-unsaid-versus   nobody is hit. In the host's second swing its button is gone without a release, as when a menu opens, and the guest's copy has struck its first
    //                                  and stays in it until it knows that: it must make the second one all the same, and no third.
    //   Without the fix: in NetManager.cs, SendInput, without the line with LetGoUnsaid. Expected then: swing-before-the-menu-strikes fails.
    // swing-back / swing-back-versus   a guest strikes, and on the host its wizard is hit before it has. The swing goes out on the
    //                                  guest, with the lightning that would have followed.
    //   Without the fix: in CastThings.cs leave out the line "MeleeAttackState ExecuteAttack". Expected then: swing-taken-back fails.
    //                                  The guest's wizard carries a relic that adds two fire arcs to every strike: they go out with it.
    //   Without the fix: in LateShots.cs, RelicMade, begin with "return;". Expected then: relic-shots-taken-back fails.
    [Scenario("swing-cut", 0)]
    [Scenario("swing-cut-versus", 1)]
    [Scenario("swing-back", 2)]
    [Scenario("swing-back-versus", 3)]
    [Scenario("swing-cut-next", 4)]
    [Scenario("swing-cut-next-versus", 5)]
    [Scenario("swing-cut-third", 6)]
    [Scenario("swing-cut-third-versus", 7)]
    [Scenario("swing-cut-struck", 8)]
    [Scenario("swing-cut-struck-versus", 9)]
    [Scenario("swing-unsaid", 10)]
    [Scenario("swing-unsaid-versus", 11)]
    internal sealed class SwingCutProof : HubScenario
    {
        private const string Button = "Skill0", Arcana = "ShockTouchBasic", Lightning = "LightningBurstBasic";
        private const float CastAt = 2f, HitAfter = 0.06f, DoneAt = 6f;

        private readonly bool _back; // the guest swings, and the host's copy is the slow one
        private readonly bool _next; // the blow comes in the second swing, or later
        private readonly bool _behind; // the copy has struck its first swing and stays in it
        private readonly bool _second; // the blow comes after the strike of the second swing, else before that of the third
        private readonly bool _unsaid; // no blow: the button is gone in the second swing, and no release says so
        private int _madeAsItWentUp = -1;
        private float _from, _enteredAt;
        private bool _pressed, _released, _hit, _swung, _slowed, _hurt, _struck, _struckHere, _goesOn, _lightning;
        private int _madeAsItCame, _madeBefore, _backBefore, _shotsBackBefore, _stillFlyingBefore;
        private ShockTouchObject? _swing;

        public SwingCutProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex % 2 == 1)
        {
            _back = menuIndex == 2 || menuIndex == 3;
            _next = menuIndex >= 4;
            _behind = menuIndex >= 6;
            _second = menuIndex == 8 || menuIndex == 9;
            _unsaid = menuIndex >= 10;
        }

        private int Swinger => _back ? 1 : 0;
        private bool IsSlow => IsHost == _back;

        protected override void Begin(float now)
        {
            _from = now;
            GameController.playerScripts[Swinger].AssignSkillSlot(0, Arcana, false, false);
            _madeBefore = LateShots.ThingsMade[Swinger];
            _backBefore = LateShots.ThingsTakenBack[Swinger];
            if (!_back) return;
            _shotsBackBefore = LateShots.TakenBack[Swinger];
            _stillFlyingBefore = LateShots.StillFlying;
            GuestClaims.BelieveAll = true; // the host did not give it
            var relics = GameController.playerScripts[Swinger].inventory;
            if (!relics.ContainsItem(OnBasicFireArcItem.staticID)) relics.AddItem(OnBasicFireArcItem.staticID, false, true);
            AccessTools.Field(typeof(OnBasicUseItem), "activationChance").SetValue(relics.GetItem(OnBasicFireArcItem.staticID), 1000f); // else by chance
        }

        protected override void Drive(InputState state)
        {
            state.AimVector = Vector2.up;
            if (IsHost == _back || Time.unscaledTime - _from < CastAt || _released) return;
            if (_unsaid && _pressed)
            {
                _released = LateShots.ThingsMade[Swinger] - _madeBefore == 1 && GameController.playerScripts[Swinger].fsm.currentState is Player.ShockTouchBasic second && !second.attackExecuted;
                if (!_released) state.HeldButtons.Add(Button);
                return;
            }
            if (_next && _pressed && !_hit && Time.unscaledTime - _from < DoneAt - 1f)
            {
                state.HeldButtons.Add(Button);
                return;
            }
            (_pressed ? state.ReleasedButtons : state.PressedButtons).Add(Button);
            if (!_pressed) state.HeldButtons.Add(Button);
            _released = _pressed;
            _pressed = true;
        }

        protected override bool Act(float now)
        {
            var wizard = GameController.playerScripts[Swinger];
            var swing = wizard.fsm.currentState as Player.ShockTouchBasic;
            if (swing != null && !_swung)
            {
                _swung = true;
                _enteredAt = now;
            }
            _struckHere |= swing != null && swing.attackExecuted;
            int struckSoFar = LateShots.ThingsMade[Swinger] - _madeBefore;
            if (!_hurt && wizard.fsm.currentStateName != "Hurt") _madeAsItCame = struckSoFar;
            if (_unsaid && !IsHost && _madeAsItWentUp < 0 && struckSoFar > 0 && !NetManager.IsButtonDown(Swinger, 0)) _madeAsItWentUp = struckSoFar;
            if (IsSlow)
            {
                if (_unsaid && swing != null)
                {
                    if (swing.attackExecuted && _madeAsItWentUp < 0) { wizard.anim.speed = 0.05f; _slowed = true; }
                    else if (_slowed) { wizard.anim.speed = 1f; _slowed = false; }
                }
                else if (_behind && swing != null)
                {
                    if (swing.attackExecuted && !_hurt) { wizard.anim.speed = 0.05f; _slowed = true; }
                }
                else if (swing != null) { wizard.anim.speed = _back ? 0.1f : 0.2f; _slowed = true; }
                else if (_slowed) { wizard.anim.speed = 1f; _slowed = false; }
            }
            // One swing is not the end of a combo; the lightning is asked for here.
            if (!IsHost && !_behind && _swing == null && !_hurt && swing != null && swing.attackExecuted && swing.currentAttackObject is ShockTouchObject made)
            {
                _swing = made;
                Diagnostics.SyncRecorder.StepApart("the swing has lightning");
                made.useBurst = true;
            }
            if (IsHost && swing != null && !_hit && !_unsaid && (_back ? now - _enteredAt >= HitAfter : _behind ? struckSoFar == 2 && swing.attackExecuted == _second : _next ? _struckHere && !swing.attackExecuted : swing.attackExecuted))
            {
                _hit = true;
                _struck = swing.attackExecuted;
                var by = GameController.playerScripts[1 - Swinger];
                wizard.health.invulnerable = false;
                wizard.health.TakeDamage(new AttackInfo
                {
                    entity = by, skillID = "SwingCut", damage = 1, canHitStun = true,
                    hitStunDurationModifier = 1f, attackerPosition = by.transform.position,
                }, by);
            }
            if (_swung && !_hurt && wizard.fsm.currentStateName == "Hurt") _hurt = true;
            else if (_hurt && _swing != null)
            {
                _goesOn = true; // a frame later it is still there
                _lightning |= _swing.attack != null && _swing.attack.atkInfo != null && _swing.attack.atkInfo.skillID == Lightning;
            }
            if (now - _from < DoneAt) return false;

            int all = LateShots.ThingsMade[Swinger] - _madeBefore, back = LateShots.ThingsTakenBack[Swinger] - _backBefore;
            if (_unsaid)
            {
                if (IsHost) Check("gone-in-the-second-swing", _released && all == 2, $"gone={_released}, {all} swings struck on the host");
                else
                {
                    Check("button-was-up-first", _madeAsItWentUp == 1, _madeAsItWentUp == 1 ? "it had struck once when the button went up" : $"nothing was tested: the copy had struck {_madeAsItWentUp} times when the button went up");
                    Check("swing-before-the-menu-strikes", all == 2 && back == 0, $"{all} swings struck here, {back} taken back");
                }
                return true;
            }
            Check("swung-and-cut", _swung && _hurt, $"swung={_swung} hurt={_hurt}");
            if (_behind && IsHost) Check("cut-after-two-swings", _hit && _struck == _second && all == 2, $"hit={_hit}, that swing had struck={_struck}, {all} swings struck on the host");
            else if (_behind)
            {
                Check("copy-was-a-swing-behind", _madeAsItCame == 1, _madeAsItCame == 1 ? "it had struck once when the news came" : $"nothing was tested: the copy had struck {_madeAsItCame} times before the news");
                Check("swings-behind-are-made-up", all == 2 && back == 0, $"{all} swings struck here, {back} taken back");
            }
            else if (_next && IsHost) Check("cut-in-the-next-swing", _hit && !_struck && all == 1, $"hit={_hit}, that swing had struck={_struck}, {all} swings struck on the host");
            else if (_next)
            {
                Check("copy-was-behind", !_struckHere, _struckHere ? "nothing was tested: the copy had struck before the news" : "it had not struck when the news came");
                Check("swing-before-the-cut-strikes", all == 1 && back == 0, $"{all} swings struck here, {back} taken back");
            }
            else if (IsHost) Check(_back ? "cut-before-the-strike" : "cut-after-the-strike", _hit && _struck != _back, $"hit={_hit} struck={_struck}");
            else if (!_back) Check("cut-swing-still-strikes", all == 1 && back == 0, $"{all} swings struck here, {back} taken back");
            else
            {
                Check("struck-here", all == 1 && _struckHere, $"{all} swings struck on this screen");
                Check("swing-taken-back", back == 1 && !_goesOn && !_lightning, $"{back} taken back, still there after the blow={_goesOn}, lightning={_lightning}");
                int shots = LateShots.TakenBack[Swinger] - _shotsBackBefore, flying = LateShots.StillFlying - _stillFlyingBefore;
                Check("relic-shots-taken-back", shots == 2 && flying == 0, $"{shots} of the 2 fire arcs of the relic taken back, {flying} of them fly on");
            }
            return true;
        }
    }
}
#endif

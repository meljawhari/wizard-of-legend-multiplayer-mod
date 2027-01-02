#if DEBUG
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // A friend's Frost Wing Dash: its four shards hang on the wizard and fly off as the dash ends.
    // shard-hangs / shard-hangs-versus   the host's wizard dashes. The guest gets the word that two of the shards have hit somebody while they still hang on the copy, as when
    //                                    the host's dash was over some frames sooner. They must fly off first, and the copy must come out of its dash.
    //   Without the fix: in PropSync.cs, IsHeld, leave out the line with FrostWings.HangsOn, and in FrostWings.cs, FliesOff, the line "gone". Expected then: hanging-shards-stay
    //   and copy-leaves-its-dash fail.
    //   The word is the test's own, and the host's four shards fly on: so two end elsewhere on the guest, and it says so in the recording. That they end where they were told is asked here.
    //   Without the fix: in PropSync.cs, EndsAt, return at once. Expected then: told-shards-end-there fails.
    // dash-cut / dash-cut-versus         the host's wizard dashes out of a volley of fire arcs and is hit in the first moment of the dash. The guest must see the shards all the same.
    //   Without the fix: in Network/CastFirst.cs, StillComes, leave out the part with castingHere. Expected then: cut-dash-is-seen fails.
    [Scenario("shard-hangs", 0)]
    [Scenario("shard-hangs-versus", 1)]
    [Scenario("dash-cut", 2)]
    [Scenario("dash-cut-versus", 3)]
    internal sealed class ShardHangsProof : HubScenario
    {
        private const string Dash = "Skill1", Volley = "Skill2";
        private const float CastAt = 2f, DashAfter = 0.3f, DoneAt = 6f;
        private const int Shards = 4;

        private readonly bool _cut;
        private readonly HashSet<int> _hung = new HashSet<int>(), _flew = new HashSet<int>();
        private float _from, _volleyAt;
        private bool _pressed, _released, _dashed, _hit, _outOfVolley, _told, _wasVolley;
        private readonly Dictionary<FrostWingProjectile, float> _toldAt = new Dictionary<FrostWingProjectile, float>(); // how far up; they fly up, over 4 units further if nobody ends them
        private const float PastAtMost = 1f;
        private float _past = float.NegativeInfinity; // how far beyond that place one of them was seen
        private int _fewest = Shards; // that hung on the copy at once, from the word on until it left its dash

        public ShardHangsProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex % 2 == 1) => _cut = menuIndex >= 2;

        private static bool InDash(Player wizard) => wizard.fsm.currentState is Player.FrostWingDash;

        protected override void Begin(float now)
        {
            _from = now;
            var wizard = GameController.playerScripts[0];
            wizard.AssignSkillSlot(1, "FrostWingDash", false, false);
            if (_cut) wizard.AssignSkillSlot(2, "ShootFireArc", false, false);
        }

        protected override void Drive(InputState state)
        {
            state.AimVector = Vector2.up;
            float now = Time.unscaledTime;
            if (!IsHost || now - _from < CastAt) return;
            if (_cut)
            {
                if (_volleyAt == 0f)
                {
                    _volleyAt = now;
                    state.PressedButtons.Add(Volley);
                }
                if (!_released) state.HeldButtons.Add(Volley);
                if (now - _volleyAt < DashAfter) return;
            }
            if (_released) return;
            (_pressed ? state.ReleasedButtons : state.PressedButtons).Add(Dash);
            if (!_pressed) state.HeldButtons.Add(Dash);
            else if (_cut)
            {
                state.HeldButtons.Remove(Volley);
                state.ReleasedButtons.Add(Volley);
            }
            _released = _pressed;
            _pressed = true;
        }

        protected override bool Act(float now)
        {
            var wizard = GameController.playerScripts[0];
            bool inDash = InDash(wizard);
            if (inDash && !_dashed) _outOfVolley = _wasVolley;
            _dashed |= inDash;
            _wasVolley = wizard.fsm.currentState is Player.ShootFireArc;
            if (_cut && IsHost && inDash && !_hit)
            {
                _hit = true;
                var by = GameController.playerScripts[1];
                wizard.health.invulnerable = false;
                wizard.health.TakeDamage(new AttackInfo
                {
                    entity = by, skillID = "DashCut", damage = 1, canHitStun = true,
                    hitStunDurationModifier = 1f, attackerPosition = by.transform.position,
                }, by);
            }

            var shards = SceneThings.All<FrostWingProjectile>().Where(one => ReferenceEquals(one.parentEntity, wizard)).ToArray();
            var hanging = shards.Where(FrostWings.HangsOn).ToArray();
            foreach (var one in hanging) _hung.Add(one.GetInstanceID());
            foreach (var one in shards.Except(hanging)) _flew.Add(one.GetInstanceID());
            if (!_cut && !IsHost && inDash)
            {
                if (_told) _fewest = Mathf.Min(_fewest, hanging.Length);
                else if (hanging.Length == Shards)
                {
                    _told = true;
                    Diagnostics.SyncRecorder.StepApart("two shards end early on this screen only, by a word that the test makes up");
                    foreach (var one in hanging.Take(2))
                    {
                        _toldAt[one] = one.transform.position.y;
                        PropSync.EndsAt(new Rebound { Flight = AttackDice.SeedOf(one), Target = Rebound.Enemy, X = one.transform.position.x, Y = one.transform.position.y });
                    }
                }
            }
            foreach (var told in _toldAt)
                if (told.Key != null && told.Key.gameObject.activeInHierarchy && !FrostWings.HangsOn(told.Key)) _past = Mathf.Max(_past, told.Key.transform.position.y - told.Value);
            if (now - _from < DoneAt) return false;

            if (_cut)
            {
                if (IsHost) Check("dash-cut-at-once", _hit && _outOfVolley, $"dashed={_dashed} out of the volley={_outOfVolley} hit={_hit}: without all of it nothing was tested");
                Check(IsHost ? "shards-fly-on-the-host" : "cut-dash-is-seen", _flew.Count == Shards, $"{_flew.Count} of {Shards} shards flew on this screen");
                return true;
            }
            Check("dash-made-its-shards", _dashed && _hung.Count == Shards, $"dashed={_dashed}, {_hung.Count} shards hung on the wizard: without them nothing was tested");
            Check(IsHost ? "host-leaves-its-dash" : "copy-leaves-its-dash", _dashed && !inDash, $"dashed={_dashed}, in the dash at the end={inDash}");
            if (!IsHost) Check("hanging-shards-stay", _told && _fewest == Shards, $"told={_told}: at least {_fewest} of {Shards} hung on the copy until it left its dash");
            if (!IsHost) Check("told-shards-end-there", _toldAt.Count == 2 && !float.IsNegativeInfinity(_past) && _past <= PastAtMost && _toldAt.Keys.All(one => one == null || !one.gameObject.activeInHierarchy),
                $"{_toldAt.Count} told, seen up to {_past:F1} units beyond the place that the word named, allowed {PastAtMost:F0}");
            return true;
        }
    }
}
#endif

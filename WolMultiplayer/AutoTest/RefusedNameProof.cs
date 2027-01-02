#if DEBUG
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // refused-name / -versus: the guest casts an arcana, and the host's wizard is hit before it meets that press. Within the 3 s in which a guest still takes back what the refused cast makes, the same wizard
    // does something that the host does not refuse and that makes shots under the name of that very arcana: a strike with a relic that adds two arcs of fire, one with a relic that adds a twister, and
    // Dragon Grade with its arcs of fire. None of these may be taken back (fault-dropout-on-purchase 2027-01-02_12-12-21, 83.7 s: two arcs of a relic went out on their own player's screen alone).
    // Without the fix (RefusedAttacks.Note, without the lines with LendsAName): stays-fire-relic, stays-air-relic and stays-dragons fail on the guest.
    [Scenario("refused-name", -1)]
    [Scenario("refused-name-versus", 2)]
    internal sealed class RefusedNameProof : HubScenario
    {
        private struct Part
        {
            internal string Name, Refused, Relic; // Relic "": Dragon Grade instead
            internal int Then;                    // the button of what the host lets stand
        }

        private static readonly Part[] Parts =
        {
            new Part { Name = "fire-relic", Refused = Player.ShootFireArc.staticID, Relic = OnBasicFireArcItem.staticID, Then = 0 },
            new Part { Name = "dragons", Refused = Player.ShootFireArc.staticID, Relic = "", Then = GradeSlot },
            new Part { Name = "air-relic", Refused = Player.UseTwister.staticID, Relic = OnBasicAirTwisterItem.staticID, Then = 0 },
        };

        private const int Caster = 1, Skill = 2, GradeSlot = 3;
        private const float SettleSec = 1.5f, PartSec = 15f, TapSec = 0.05f, LooksForSec = 0.5f;

        private static RefusedNameProof? _running;
        private readonly StageFile _hostSays = new StageFile("refused-name-host"), _guestSays = new StageFile("refused-name-guest");
        private readonly List<Projectile> _shots = new List<Projectile>(); // of the caster, since the last look
        private readonly HashSet<Attack> _lent = new HashSet<Attack>();
        private int _part = -1, _takenBefore, _casts, _button = -1;
        private float _from, _pressedAt, _refusedAt, _madeAt;
        private bool _holds, _hit, _said, _wasCasting, _struck, _second;

        public RefusedNameProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 2)
        {
            if (!host.IsHostRole) return;
            _hostSays.Clear();
            _guestSays.Clear();
        }

        private static Player Wizard => GameController.playerScripts[Caster];
        private static int TakenBack => LateShots.TakenBack[Caster] + RefusedAttacks.Gone.Count;

        protected override void Begin(float now)
        {
            _running = this;
            GuestClaims.BelieveAll = true; // nobody found what the wizard has here
            var h = F4Patches.Harmony;
            h.Patch(AccessTools.DeclaredMethod(typeof(Projectile), nameof(Projectile.CreateProjectile)), postfix: new HarmonyMethod(typeof(RefusedNameProof), nameof(Made)));
            if (IsHost) h.Patch(AccessTools.Method(typeof(NetManager), nameof(NetManager.FlushRemoteInput)), prefix: new HarmonyMethod(typeof(RefusedNameProof), nameof(MeetsNoPress)));
            BeginPart(0, now);
        }

        // Host: the press waits until the blow has come.
        private static bool MeetsNoPress() => _running == null || !_running._holds;

        private static void Made(Projectile? __result)
        {
            if (_running != null && __result != null && ReferenceEquals(__result.parentEntity, Wizard)) _running._shots.Add(__result);
        }

        private void BeginPart(int part, float now)
        {
            _part = part;
            _from = now;
            _pressedAt = _refusedAt = _madeAt = 0f;
            _holds = _hit = _said = _wasCasting = _struck = _second = false;
            _casts = 0;
            _button = -1;
            _shots.Clear();
            _lent.Clear();
            if (part >= Parts.Length) return;
            var its = Parts[part];
            Wizard.AssignSkillSlot(Skill, its.Refused, false, false);
            if (IsHost) FoundRelic.Only(Caster, its.Relic, OnBasicFireArcItem.staticID, OnBasicAirTwisterItem.staticID);
            // Guests hear only in a run that a relic is gone, and this is the hub or the arena. With two of this group the game makes one of them that picks by chance.
            else if (its.Relic != OnBasicFireArcItem.staticID && Wizard.inventory.ContainsItem(OnBasicFireArcItem.staticID)) Wizard.inventory.RemoveItem(OnBasicFireArcItem.staticID, true, false);
            if (its.Relic != "") return;
            Wizard.AssignSkillSlot(GradeSlot, "UseDragonGrade", false, false);
            DragonGrades.Give(Wizard, DragonNames.BitOf(Player.ShootFireArc.staticID));
        }

        protected override void Drive(InputState state)
        {
            if (IsHost || _button < 0) return;
            float now = Time.unscaledTime;
            string button = "Skill" + _button;
            state.AimVector = Vector2.right;
            if (_pressedAt == 0f)
            {
                _pressedAt = now;
                state.PressedButtons.Add(button);
            }
            else if (now - _pressedAt >= TapSec)
            {
                state.ReleasedButtons.Add(button);
                _button = -1;
                return;
            }
            state.HeldButtons.Add(button);
        }

        private void Press(int button)
        {
            _button = button;
            _pressedAt = 0f;
        }

        protected override bool Act(float now)
        {
            var its = Parts[_part];
            if (its.Relic != "" && Wizard.inventory.ContainsItem(its.Relic)) // else by chance
                ((OnBasicUseItem)Wizard.inventory.GetItem(its.Relic)).activationChance = 1000f;
            bool casting = Wizard.fsm.currentState is Player.SkillState cast && cast.skillID == its.Refused;
            if (casting && !_wasCasting) _casts++;
            _wasCasting = casting;
            bool over = IsHost ? HoldAndHit(now, its) : RefusedAndAgain(now, its);
            if (!over && now - _from < PartSec) return false;
            if (!over)
            {
                Check((IsHost ? "let-stand-" : "stays-") + its.Name, false, "nothing was tested: " + (IsHost ? $"held {_holds}, hit {_hit}, the guest says '{_guestSays.Read()}'"
                    : $"{_casts} casts here, refused {_refusedAt > 0f}, pressed again {_second}, {_lent.Count} shots of the second press"));
                if (!IsHost) _guestSays.Write("over" + _part);
            }
            if (IsHost && _holds) SyncRecorder.PressHeld(Caster, false);
            _holds = false;
            if (_part + 1 < Parts.Length)
            {
                BeginPart(_part + 1, now);
                return false;
            }
            _running = null;
            return true;
        }

        private bool HoldAndHit(float now, Part its)
        {
            if (!_hit)
            {
                if (now - _from < SettleSec) return false;
                if (!_holds)
                {
                    if (!PlayerStateSync.IsFree(Wizard)) return false;
                    SyncRecorder.PressHeld(Caster, _holds = true);
                    _hostSays.Write("holds" + _part);
                }
                if (_guestSays.Read() != "made" + _part) return false;
                _hit = true;
                var by = GameController.playerScripts[0];
                Wizard.health.invulnerable = false;
                Wizard.health.TakeDamage(new AttackInfo
                {
                    entity = by, skillID = "RefusedName", damage = 1, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = by.transform.position,
                }, by);
                _holds = false;
                SyncRecorder.PressHeld(Caster, false);
                return false;
            }
            if (!_said && PlayerStateSync.IsFree(Wizard))
            {
                _said = true;
                _shots.Clear();
                _hostSays.Write("free" + _part);
            }
            if (_guestSays.Read() != "over" + _part) return false;
            Check("let-stand-" + its.Name, _casts == 0 && _shots.Count > 0, $"{(_shots.Count > 0 ? "" : "nothing was tested: ")}the host's wizard cast the first press {_casts} times, and made {_shots.Count} shots with the second");
            return true;
        }

        private bool RefusedAndAgain(float now, Part its)
        {
            if (!_struck)
            {
                if (_hostSays.Read() != "holds" + _part) return false;
                if (_casts == 0 && _pressedAt == 0f && _button < 0)
                {
                    SyncRecorder.StepApart("the host refuses a cast that the guest's screen has shown");
                    _takenBefore = TakenBack;
                    _shots.Clear();
                    Press(Skill);
                }
                if (_shots.Count == 0) return false;
                _struck = true;
                _guestSays.Write("made" + _part);
                return false;
            }
            if (_refusedAt == 0f)
            {
                if (TakenBack > _takenBefore) _refusedAt = now;
                return false;
            }
            if (!_second)
            {
                if (_hostSays.Read() != "free" + _part || !PlayerStateSync.IsFree(Wizard)) return false;
                _second = true;
                _takenBefore = TakenBack;
                _shots.Clear();
                Press(its.Then);
                return false;
            }
            foreach (var shot in _shots)
                if (shot != null && shot.attackBox != null && shot.attackBox.atkInfo != null && shot.attackBox.atkInfo.skillID == its.Refused && _lent.Add(shot.attackBox) && _madeAt == 0f) _madeAt = now;
            if (_madeAt == 0f || now - _madeAt < LooksForSec) return false;
            int taken = TakenBack - _takenBefore, ofThem = _lent.Count(RefusedAttacks.Gone.Contains);
            bool inTime = _madeAt - _refusedAt < CastLedger<Attack>.LateSec;
            Check("stays-" + its.Name, inTime && taken == 0, $"{(inTime ? "" : "nothing was tested: ")}{_lent.Count} shots named {its.Refused} came {_madeAt - _refusedAt:0.00} s after that arcana was refused; "
                + $"{taken} things taken back since, {ofThem} of them these shots");
            _guestSays.Write("over" + _part);
            return true;
        }
    }
}
#endif

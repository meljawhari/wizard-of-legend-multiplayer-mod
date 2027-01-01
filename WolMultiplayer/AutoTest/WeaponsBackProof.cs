#if DEBUG
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // weapons-back / weapons-back-versus: a guest has Chaos Weapons around it and throws its axe. On the host, where it moves at a tenth of the speed, its wizard is hit
    // before it has thrown, as soon as the guest has let a weapon go. That weapon must come back, with the time that it had, and the next axe lets one go on both screens.
    // weapons-back-last: the same with a single weapon. With the last one the game ends the whole arcana on the guest: it has to go on.
    // Without the fix (in LateShots.cs, EndCast, leave out WeaponsBack.Cut): "came-back" and "as-many" fail on the guest in all three.
    [Scenario("weapons-back", -1)]
    [Scenario("weapons-back-versus", 2)]
    [Scenario("weapons-back-last", 3)]
    internal sealed class WeaponsBackProof : HubScenario
    {
        private const string Axe = "UseEarthAxe";
        private const int AxeSlot = 2, WeaponsSlot = 3, Thrower = 1, AllOfThem = 7;
        private const float WeaponsAt = 2f, LeaveAt = 3.2f, FirstAt = 3.6f, SecondAt = 6.4f, CountAt = 8f, DoneAt = 9f, Slowed = 0.1f, ReadyAt = 5.8f,
            BackWithin = 0.3f, AlikeSec = 0.25f;

        private readonly StageFile _guestSays = new StageFile("weapons-back-guest");
        private readonly int _count;
        private float _from, _hurtAt, _leftBefore, _leftAfter;
        private bool _left, _cast, _hit, _thrown, _slowed, _told, _looked, _ready;
        private int _had, _back, _then = -1, _letGoBefore, _backBefore;

        public WeaponsBackProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 2)
        {
            _count = menuIndex == 3 ? 1 : AllOfThem;
            if (host.IsHostRole) _guestSays.Clear();
        }

        private static Player Wizard => GameController.playerScripts[Thrower];

        protected override void Begin(float now)
        {
            _from = now;
            Wizard.AssignSkillSlot(AxeSlot, Axe, false, false);
            Wizard.AssignSkillSlot(WeaponsSlot, WeaponsBack.Arcana, false, false);
            _letGoBefore = WeaponsBack.LetGoHere;
            _backBefore = WeaponsBack.CameBack;
        }

        protected override void Drive(InputState state)
        {
            if (IsHost) return;
            Tap(state, 0, "Skill3", WeaponsAt);
            Tap(state, 1, "Skill2", FirstAt);
            Tap(state, 2, "Skill2", SecondAt);
        }

        private readonly int[] _taps = new int[3]; // 0 to come, 1 down, 2 over

        private void Tap(InputState state, int nth, string button, float at)
        {
            if (_taps[nth] == 2 || Time.unscaledTime - _from < at) return;
            if (_taps[nth]++ == 0)
            {
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
            }
            else state.ReleasedButtons.Add(button);
        }

        protected override bool Act(float now)
        {
            float since = now - _from;
            int hanging = WeaponsBack.Hanging(Wizard, out float left);
            if (!_left && since >= LeaveAt)
            {
                _left = true;
                WeaponsBack.Leave(Wizard, _count);
                return false;
            }
            var throwing = Wizard.fsm.currentState as Player.UseEarthAxe;
            if (since < FirstAt)
            {
                _had = hanging;
                _leftBefore = left - (FirstAt - since);
            }
            else if (since < SecondAt)
            {
                _cast |= throwing != null;
                if (IsHost) HoldAndHit(throwing);
                else if (!_told && WeaponsBack.LetGoHere > _letGoBefore)
                {
                    _told = true;
                    _guestSays.Write("gone");
                }
                if (_cast && _hurtAt == 0f && Wizard.fsm.currentStateName == "Hurt") _hurtAt = now;
                if (_hurtAt > 0f && !_looked && now - _hurtAt >= BackWithin)
                {
                    _looked = true;
                    _back = hanging;
                    _leftAfter = left + (since - FirstAt);
                }
            }
            else if (since >= CountAt && _then < 0) _then = hanging;
            if (!_ready && since >= ReadyAt && IsFree(Wizard))
            {
                _ready = true;
                Wizard.cooldownManager.ResetCooldowns(); // the axe would rest for longer than the weapons hang
            }
            if (since < DoneAt) return false;

            Check("cast-and-cut", _cast && _hurtAt > 0f && _had == _count, $"cast={_cast} hurt={_hurtAt > 0f}, {_had} weapons before the cast, {_count} wanted");
            if (IsHost) Check("cut-before-the-throw", _hit && !_thrown, $"hit={_hit} thrown={_thrown}");
            else
            {
                int gone = WeaponsBack.LetGoHere - _letGoBefore, back = WeaponsBack.CameBack - _backBefore;
                Check("let-go-here", _told && gone == 2, $"{gone} let go on this screen, by two axes");
                Check("came-back", back == 1, $"{back} came back with the news of the blow");
                Check("same-time-left", _looked && _back > 0 && Mathf.Abs(_leftAfter - _leftBefore) <= AlikeSec, $"{_leftBefore:F2} s left before the cast, {_leftAfter:F2} s after it, counted from the same moment");
            }
            Check("as-many", _looked && _back > 0 && _back == _count, $"{_back} weapons {BackWithin} s after the blow, {_count} before the cast");
            Check("next-lets-one-go", _then == _count - 1, $"{_then} weapons after the second axe, {_count - 1} wanted");
            return true;
        }

        private static bool IsFree(Player wizard) => wizard.fsm.currentStateName == "Idle" || wizard.fsm.currentStateName == "Run";

        private void HoldAndHit(Player.UseEarthAxe? throwing)
        {
            bool slow = throwing != null && !_hit;
            if (slow) Wizard.anim.speed = Slowed;
            else if (_slowed) Wizard.anim.speed = 1f;
            if (slow != _slowed) SyncRecorder.CastSlowed(Thrower, _slowed = slow);
            if (!slow || _guestSays.Read() != "gone") return;
            _hit = true;
            _thrown = throwing!.skillExecuted;
            var by = GameController.playerScripts[0];
            Wizard.health.invulnerable = false;
            Wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "WeaponsBack", damage = 1, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = by.transform.position,
            }, by);
        }
    }

    // weapons-back-unbegun / -versus: a guest has Chaos Weapons and Earth Enhance around it and strikes with its basic arcana. The host's wizard is hit before it meets that press, so it never begins the
    // strike. The weapon that the strike let go comes back, the rock that Earth Enhance threw with it goes out, and the next strike lets one weapon go on both screens (soak-versus-4p
    // 2026-12-30_15-26-47, 1712.2 s: the row stayed one short, and ten seconds later another weapon flew than on the other screens).
    // The host says that it holds the press, then the guest strikes, and only its word from inside that strike calls the blow.
    // Without the fix (in LateShots.cs, TakeCast, leave out WeaponsBack.Refused; in ShotMade, leave out _rockFor): "came-back" and "as-many", or "rock-went-out", fail on the guest.
    // Without LateShots.RockFor in AttackDice.Begin "same-rock" fails on the guest: the rock of the second strike has other dice than the host's.
    [Scenario("weapons-back-unbegun", -1)]
    [Scenario("weapons-back-unbegun-versus", 2)]
    internal sealed class WeaponsUnbegunProof : HubScenario
    {
        private const string Strike = "EarthSpikeBasic", Earth = "UseEarthEnhance";
        private const int Striker = 1, EarthSlot = 2, WeaponsSlot = 3, AllOfThem = 7;
        private const float EarthAt = 1.4f, WeaponsAt = 2.2f, HoldAt = 3.3f, FirstAt = 3.7f, SecondAt = 5.2f, CountAt = 6.2f, DoneAt = 7f, BackWithin = 0.3f, SameWay = 10f;

        private static WeaponsUnbegunProof? _running;
        private readonly StageFile _guestSays = new StageFile("weapons-back-unbegun-guest"), _hostSays = new StageFile("weapons-back-unbegun-host");
        private readonly int[] _taps = new int[4]; // 0 to come, 1 down, 2 over
        private float _from, _hurtAt;
        private bool _holds, _hit, _told, _looked, _struckFirst;
        private int _had, _back, _then = -1, _letGoBefore, _backBefore, _rocksBefore, _rocks, _rocksLeft, _dice;
        private float _way; // of that rock, in degrees

        public WeaponsUnbegunProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 2)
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
            Wizard.AssignSkillSlot(0, Strike, false, false);
            Wizard.AssignSkillSlot(EarthSlot, Earth, false, false);
            Wizard.AssignSkillSlot(WeaponsSlot, WeaponsBack.Arcana, false, false);
            _letGoBefore = WeaponsBack.LetGoHere;
            _backBefore = WeaponsBack.CameBack;
            _rocksBefore = LateShots.RocksTakenBack;
            if (IsHost) F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), nameof(NetManager.FlushRemoteInput)), prefix: new HarmonyMethod(typeof(WeaponsUnbegunProof), nameof(MeetsNoPress)));
        }

        // Host: the press of the first strike waits until the blow has come.
        private static bool MeetsNoPress() => _running == null || !_running._holds;

        protected override void Drive(InputState state)
        {
            if (IsHost) return;
            Tap(state, 0, "Skill2", EarthAt); // first: it is a cast too, and would let a weapon go
            Tap(state, 1, "Skill3", WeaponsAt);
            if (_taps[2] > 0 || _hostSays.Read() == "holds") Tap(state, 2, "Skill0", FirstAt);
            Tap(state, 3, "Skill0", SecondAt);
        }

        private void Tap(InputState state, int nth, string button, float at)
        {
            if (_taps[nth] == 2 || Time.unscaledTime - _from < at) return;
            if (_taps[nth]++ == 0)
            {
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
            }
            else state.ReleasedButtons.Add(button);
        }

        protected override bool Act(float now)
        {
            float since = now - _from;
            int hanging = WeaponsBack.Hanging(Wizard, out _);
            bool strikes = Wizard.fsm.currentState is Player.EarthSpikeBasic;
            if (since < HoldAt)
            {
                _had = hanging;
                _letGoBefore = WeaponsBack.LetGoHere;
            }
            else if (since < SecondAt)
            {
                if (!_hit) _struckFirst |= strikes;
                if (IsHost) HoldAndHit();
                else if (!_told && strikes && _hurtAt == 0f && WeaponsBack.LetGoHere > _letGoBefore)
                {
                    _told = true;
                    _guestSays.Write("gone");
                }
                if (_hurtAt == 0f && Wizard.fsm.currentStateName == "Hurt") _hurtAt = now;
                // The strike throws one more as it ends, and the blow ends it: from the frame after the blow on.
                if (_hurtAt > 0f && now > _hurtAt && !_looked) _rocksLeft = Mathf.Max(_rocksLeft, SceneThings.All<EarthShot>().Count(rock => rock.isActiveAndEnabled));
                if (_hurtAt > 0f && !_looked && now - _hurtAt >= BackWithin)
                {
                    _looked = true;
                    _back = hanging;
                    _rocks = LateShots.RocksTakenBack - _rocksBefore;
                }
            }
            else
            {
                if (_dice == 0) NoteDice();
                if (since >= CountAt && _then < 0) _then = hanging;
            }
            if (since < DoneAt) return false;

            _running = null;
            bool wasThere = _had == AllOfThem && _hurtAt > 0f && (IsHost ? _hit && !_struckFirst : _told);
            string says = $"{_had} weapons before the strike of {AllOfThem}, hurt={_hurtAt > 0f}, " + (IsHost ? $"hit={_hit}, struck before the blow={_struckFirst}" : $"let one go in the strike before the blow={_told}");
            Check("strike-that-never-was", wasThere, wasThere ? says : "nothing was tested: " + says);
            if (!wasThere) return true;
            if (!IsHost)
            {
                int gone = WeaponsBack.LetGoHere - _letGoBefore, back = WeaponsBack.CameBack - _backBefore;
                Check("let-go-here", _told && gone == 2, $"{gone} let go on this screen, by two strikes");
                Check("came-back", back == 1, $"{back} came back with the news of the blow");
                string hosts = _hostSays.Read();
                string[] said = hosts.Split(' ');
                Check("same-rock", _dice != 0 && said[0] == "rock" + _dice, $"the rock of the second strike has the dice {_dice} here, the host says {hosts}");
                // Without an aim it flies the way of the strike before: the first one never was there (O543).
                bool told = said.Length == 2 && float.TryParse(said[1], NumberStyles.Float, CultureInfo.InvariantCulture, out _);
                float hostsWay = told ? float.Parse(said[1], CultureInfo.InvariantCulture) : 0f;
                Check("rock-same-way", _dice != 0 && told && Mathf.Abs(Mathf.DeltaAngle(_way, hostsWay)) < SameWay, $"the rock of the second strike flies at {_way:0} degrees here, the host says {hosts}");
                Check("rock-went-out", _rocks == 1, $"{_rocks} rocks of Earth Enhance went out with the strike, 1 wanted");
            }
            Check("no-rock-left", _looked && _rocksLeft == 0, $"{_rocksLeft} rocks were there after the blow");
            Check("as-many", _looked && _back == AllOfThem, $"{_back} weapons {BackWithin} s after the blow, {AllOfThem} wanted");
            Check("next-lets-one-go", _then == AllOfThem - 1, $"{_then} weapons after the second strike, {AllOfThem - 1} wanted");
            return true;
        }

        // The first rock of the second strike, as it comes.
        private void NoteDice()
        {
            var rock = SceneThings.All<EarthShot>().FirstOrDefault(each => each.isActiveAndEnabled && AttackDice.SeedOf(each) != 0);
            if (rock == null) return;
            _dice = AttackDice.SeedOf(rock);
            _way = StrikeWay.Of(rock.targetVector.x, rock.targetVector.y);
            if (IsHost) _hostSays.Write("rock" + _dice + " " + _way.ToString("0.0", CultureInfo.InvariantCulture));
        }

        private void HoldAndHit()
        {
            if (!_hit && !_holds)
            {
                SyncRecorder.PressHeld(Striker, _holds = true);
                _hostSays.Write("holds"); // the guest strikes only now
            }
            if (_hit || _guestSays.Read() != "gone") return;
            _hit = true;
            var by = GameController.playerScripts[0];
            Wizard.health.invulnerable = false;
            Wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "WeaponsBack", damage = 1, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = by.transform.position,
            }, by);
            _holds = false;
            SyncRecorder.PressHeld(Striker, false);
        }
    }
}
#endif

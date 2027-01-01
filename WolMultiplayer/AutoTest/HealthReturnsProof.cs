#if DEBUG
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // health-returns (2 instances, in the hub), health-returns-versus (in a round). Both wizards wear the outfit Fall, the only thing in the
    // game that gives lost health back, eight seconds after the last blow. (The relic RegenTopHPPercent is in the game's code, but
    // the game never makes one.) The host hurts both twice, the second time before anything has come back. On each screen:
    //   fall-worn                both wear it
    //   health-returns-P0, -P1   that wizard glowed while its health came back, until it was full, and then stopped glowing
    //   health-returns-sounds    one sound for every fifth point that came back, for both together. Without the fix (HealthReturns.cs, Count: return true) a guest
    //                            counts from the health before the blow and has two of fourteen
    // health-returns alone goes on: in versus a round that is lost begins anew. The guest's wizard falls right after the count for its health began, lies for longer than the count
    // takes to begin, and gets up with a ring:
    //   lying-glows              its health came back at once and it glowed, on every screen. Without the fix a guest's count begins only then, and waits eight seconds
    // No other test waits that long for it: the effect RegenEffect was the only one of the game's store that no run had shown.
    [Scenario("health-returns", 0)]
    [Scenario("health-returns-versus", 1)]
    internal sealed class HealthReturnsProof : HubScenario
    {
        private const string Falls = "Fall";
        private const int Wizards = 2, FirstDamage = 5, SecondDamage = 30;
        private const float WornLimitSec = 15f, HurtAfterSec = 1.5f, AgainAfterSec = 3f, LimitSec = 40f;
        private const int PointsForASound = 5; // the game's
        private const int Late = 3; // points: the guest's last ones may come a moment after its glow
        private static readonly System.Reflection.FieldInfo Glow = AccessTools.Field(typeof(Player), "regenEffect");
        private static readonly System.Reflection.MethodInfo Counts = AccessTools.Method(typeof(Player), "HandleHealthRegen");

        private readonly bool[] _hurt = new bool[Wizards], _glowed = new bool[Wizards], _done = new bool[Wizards];
        private readonly int[] _wentOutAt = new int[Wizards]; // the health with which the glow ended too early
        private readonly int[] _least = { int.MaxValue, int.MaxValue };
        private static int _sounds;
        private const int Falling = 1;
        private const float FallsAfterSec = 1.5f, LiesSec = 11f, AtOnceSec = 4f, FallLimitSec = 45f;
        private int _presses;
        private bool _pressed, _first = true, _fell, _lay, _glowedAtOnce;
        private float _secondAt, _upAt, _layAt;
        private float _wornAt;
        private readonly bool _versus;
        private int _blows;

        public HealthReturnsProof(IScenarioHost host, int versus) : base(host, Wizards - 1, versus == 1)
        {
            _sounds = 0;
            _versus = versus == 1;
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudio"), postfix: new HarmonyMethod(typeof(HealthReturnsProof), nameof(Heard)));
        }

        private static void Heard(string __0)
        {
            if (__0 == "HealRegen") _sounds++;
        }

        protected override void Begin(float now)
        {
            Outfit.OutfitDict[Falls].unlocked = true; // in the sandbox save only
            Player own = GameController.playerScripts[InputCapture.LocalSlot];
            if (!own.EquipOutfit(Falls)) Host.Fail("put-on", $"refused, wears {own.outfitID}");
            Network.PlayerConfigSync.Hurry();
        }

        private static Player[] Party() => new[] { GameController.playerScripts[0], GameController.playerScripts[1] };

        protected override void Drive(Network.InputState state)
        {
            if (_pressed) state.ReleasedButtons.Add("Confirm");
            bool press = !_pressed && !IsHost && _lay && _upAt == 0f && Time.unscaledTime - _layAt > LiesSec + _presses;
            _pressed = press;
            if (!press) return;
            _presses++; // again every second, until it is up
            state.PressedButtons.Add("Confirm");
            state.HeldButtons.Add("Confirm");
        }

        // The guest's wizard; the host's part is done with its fall.
        private bool Lying(float now)
        {
            var wizard = Party()[Falling];
            if (_secondAt == 0f)
            {
                _secondAt = now;
                wizard.inventory.AddItem(ResurrectRing.staticID, false); // as a relic that somebody picks up comes on every screen
            }
            if (IsHost && !_fell && now - _secondAt > FallsAfterSec)
            {
                // Struck, its count begins, and it lies, all before a guest hears of it: in play a frame of the host's lies between the blow and the fall, and the fall may be heard of first.
                _fell = true;
                wizard.health.TakeDamage(new AttackInfo { skillID = "HealthReturnsTest", damage = SecondDamage });
                Counts.Invoke(wizard, null);
                wizard.health.CurrentHealthValue = 0;
                wizard.fsm.ChangeState("Dead", false);
            }
            bool lies = wizard.fsm.currentStateName == "Dead";
            if (lies && !_lay) { _lay = true; _layAt = Time.unscaledTime; }
            if (_lay && !lies && _upAt == 0f) _upAt = now;
            _glowedAtOnce |= _upAt > 0f && Glow.GetValue(wizard) is ParticleEffect effect && effect != null;
            if (_glowedAtOnce || (_upAt > 0f && now - _upAt > AtOnceSec) || now - _secondAt > FallLimitSec)
            {
                Check("lying-glows", _glowedAtOnce, !_lay ? "it never lay there" : _upAt == 0f ? "it never got up" : $"{now - _upAt:0.0} s after it got up, health {wizard.health.CurrentHealthValue}");
                return true;
            }
            return false;
        }

        protected override bool Act(float now)
        {
            if (!_first) return Lying(now);
            var party = Party();
            if (_wornAt == 0f)
            {
                bool worn = true;
                foreach (var wizard in party) worn &= wizard.outfitID == Falls && wizard.health.HealthPercentage >= 1f;
                if (!worn && now - PhaseStart < WornLimitSec) return false;
                Check("fall-worn", worn, $"{party[0].outfitID} {party[0].health.CurrentHealthValue}, {party[1].outfitID} {party[1].health.CurrentHealthValue}");
                if (!worn) return true;
                _wornAt = now;
            }
            if (IsHost && _blows < 2 && now - _wornAt > (_blows == 0 ? HurtAfterSec : AgainAfterSec))
            {
                int damage = _blows++ == 0 ? FirstDamage : SecondDamage;
                foreach (var wizard in party) wizard.health.TakeDamage(new AttackInfo { skillID = "HealthReturnsTest", damage = damage });
            }
            bool all = true;
            for (int slot = 0; slot < Wizards; slot++)
            {
                var health = party[slot].health;
                bool full = health.HealthPercentage >= 1f, glows = Glow.GetValue(party[slot]) is ParticleEffect effect && effect != null;
                _hurt[slot] |= !full;
                _least[slot] = Mathf.Min(_least[slot], health.CurrentHealthValue);
                _glowed[slot] |= glows;
                if (_glowed[slot] && !glows && _wentOutAt[slot] == 0 && health.CurrentHealthValue < Mathf.RoundToInt(health.healthStat.ModifiedValue) - Late)
                    _wentOutAt[slot] = health.CurrentHealthValue;
                _done[slot] = _hurt[slot] && _glowed[slot] && full && !glows;
                all &= _done[slot];
            }
            if (!all && now - _wornAt < LimitSec) return false;
            for (int slot = 0; slot < Wizards; slot++)
                Check($"health-returns-P{slot}", _done[slot] && _wentOutAt[slot] == 0,
                    $"hurt {_hurt[slot]}, glowed {_glowed[slot]}, health {party[slot].health.CurrentHealthValue}, "
                    + (_wentOutAt[slot] == 0 ? "never went out before" : $"went out at {_wentOutAt[slot]}"));
            int due = 0;
            for (int slot = 0; slot < Wizards; slot++) due += (Mathf.RoundToInt(party[slot].health.healthStat.ModifiedValue) - _least[slot]) / PointsForASound;
            Check("health-returns-sounds", due > 0 && _sounds == due, $"{_sounds} sounds, {due} due; the least health was {_least[0]} and {_least[1]}");
            _first = false;
            return _versus;
        }
    }
}
#endif

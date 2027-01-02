#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // wind-shield   in an empty boss room: a wind knight raises its air shield as the host's wizard strikes at it with its basic arcana, and the host's knight evades that. (WindShield.cs)
    //   stands-through-the-dash   it dashes: the shield stands in every frame of the dash, on both screens, and is gone after it. Without the fix (WindShield.MayBreak: return true):
    //                             in no frame of the dash on the guest's screen
    //   breaks-without-a-dash     its dash is not ready, so the shield breaks at once, on both screens. Without the fix (WindShield.Stands: return true): it stands on the guest's screen for 4 s
    //   breaks-as-it-comes-up     the same, and the guest's copy raises its shield only when it has heard that the host's is broken.
    //                             Without the fix (WindShield.Raised: return at once): it stands on the guest's screen for 4 s
    // Not in versus: the only arena with enemies brings ghouls and knights, none of the wind (versus-match-chaos, four runs of 48 to 111 enemies).
    [Scenario("wind-shield")]
    internal sealed class WindShieldProof : SweepSession, IAutoTestScenario
    {
        private const string Room = "IceBossLevel", Through = "stands-through-the-dash", AtOnce = "breaks-without-a-dash", Late = "breaks-as-it-comes-up", Ready = "ready";
        private static readonly string[] Steps = { Through, AtOnce, Late };
        private const float LimitSec = 20f, StateSec = 8f, SettleSec = 0.4f, Away = 5f, LateSec = 0.2f, LongestSec = 1f, WatchSec = 1.5f; // longer than the dash, shorter than the 4 s of a shield that nothing breaks
        private const float NotAtOnceSec = 0.5f, DashRestSec = 30f;
        private const int LeastFrames = 5, Swing = 0;
        private const float Near = 1.5f, TapSec = 0.05f;

        private BossRoomEventHandler? _room;
        private bool _swing, _down;
        private float _releaseAt;

        private readonly BoolVarStatMod _survive = new BoolVarStatMod("WindShield", true, 0), _noSkills = new BoolVarStatMod("WindShield", true, 0);

        private static readonly AccessTools.FieldRef<WindKnight, WindKnight.WindKnightShieldDashState> DashOf =
            AccessTools.FieldRefAccess<WindKnight, WindKnight.WindKnightShieldDashState>("shieldDashState");

        // Both screens, for the knight of this step.
        private WindKnight? _knight;
        private string _step = "";
        private bool _said, _raised, _dashed, _told, _after;
        private int _dashFrames, _shieldFrames;
        private float _upSec;

        public WindShieldProof(IScenarioHost test) : base(test, false)
        {
            InputCapture.SetScriptedProvider(Poll);
            _holds = false;
            if (!test.IsHostRole) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WindKnight.WindKnightAirShieldState), "OnEnter"), postfix: new HarmonyMethod(typeof(WindShieldProof), nameof(HeldBack)));
        }

        public override Func<IEnumerable<string>> StepNames => () => Steps;

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Room);
            yield return Within(LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            foreach (string one in Steps)
            {
                string step = one;
                if (Test.Wants(step)) yield return EachTime(() => One(step));
            }
            Order("rest");
        }

        private IEnumerator One(string step)
        {
            Vector2 middle = SpellSweepProof.OpenPlace(SceneThings.One<BossRoomEventHandler>().transform.Find("BossSpawnPosition").position);
            var knight = (WindKnight)Enemy.Spawn("WindKnight", middle, Level.levelContainer, false, true, false, true, false);
            Enemy.PreventSkills(knight.GetType(), _noSkills, true);
            var ways = HarmlessEnemy.Make(knight);
            yield return Within(LimitSec, () => EnemyStateSync.HasId(knight) && knight.fsm != null && knight.fsm.currentState != null && !EnemyKept.Attacks(knight.fsm.currentState));
            if (EnemyKept.Still(knight, true)) knight.movement.EndMovement();
            EnemyPlaces.Put(knight, middle);
            foreach (int slot in new[] { 0, Guest })
            {
                Wizard(slot).health.CurrentHealthValue = (int)Wizard(slot).health.healthStat.ModifiedValue;
                PlaceEverywhere(Wizard(slot), middle + (slot == 0 ? Near * Vector2.left : Away * Vector2.right));
            }
            yield return Wait(SettleSec);
            _knight = knight;
            Order("arm", step, EnemyStateSync.IdOf(knight.fsm)!.Id.ToString(CultureInfo.InvariantCulture));
            yield return Within(LimitSec, () => GuestSays() == Ready && HostSays(Ready));
            EnemyKept.Still(knight, false);
            HarmlessEnemy.Restore(knight, ways);
            knight.UpdateTargetInfo(-1f, false);
            if (step != Through) DashOf(knight).StartCooldown(DashRestSec);
            yield return BeginAsInGame(knight, WindShield.ShieldOf(knight).name);
            _swing = true; // it strikes some frames later, and the shield is up a frame after its state has begun
            yield return Within(StateSec, () => _raised);
            yield return Wait(WatchSec);
            string here = Seen();
            Order("count");
            yield return Within(LimitSec, () => GuestSays() != "");
            Judge(step, here, GuestSays());
            Enemy.PreventSkills(knight.GetType(), _noSkills, false);
            if (knight != null) knight.health.TakeDamage(new AttackInfo { skillID = "WindShieldTest", damage = 99999 });
            yield return Wait(SettleSec);
        }

        // The host's basic arcana, once, by its button.
        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            string button = InputCapture.GameplayActions[Swing];
            if (_down)
            {
                _down = Time.unscaledTime < _releaseAt;
                (_down ? state.HeldButtons : state.ReleasedButtons).Add(button);
            }
            else if (_swing && Own != null && IsFree(Own))
            {
                _swing = false;
                _down = true;
                _releaseAt = Time.unscaledTime + TapSec;
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
            }
            return state;
        }

        // Nobody walks through the door here, and the boss must not come.
        protected override void EachFrame()
        {
            if (_room == null && Room == UnityEngine.SceneManagement.SceneManager.GetActiveScene().name) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
        }

        private void Judge(string step, string here, string there)
        {
            string wrong = Wrong(step, here, "the host");
            if (wrong == "") wrong = Wrong(step, there, "the guest");
            string what = $"raised, frames of the dash, of these with the shield, seconds with it, whether it is still there, whether it was held back until the word: host {here}, guest {there}";
            if (wrong == "") Test.Pass(step, what);
            else Test.Fail(step, $"{wrong}; {what}");
        }

        private static string Wrong(string step, string seen, string who)
        {
            string[] parts = seen.Split(' ');
            if (parts.Length != 6) return $"{who} did not say what it saw";
            if (parts[0] != "up") return $"proves nothing: no shield came up on the screen of {who}";
            int dash = int.Parse(parts[1], CultureInfo.InvariantCulture), shield = int.Parse(parts[2], CultureInfo.InvariantCulture);
            if (step == Late && who == "the guest" && parts[5] != "told") return "proves nothing: the copy had raised its shield before the host's word";
            if (parts[4] != "gone") return $"the shield still stands on the screen of {who}";
            if (step == Through)
                return dash < LeastFrames ? $"proves nothing: only {dash} frames of a dash on the screen of {who}" : shield < dash ? $"the shield was gone in {dash - shield} of {dash} frames of the dash on the screen of {who}" : "";
            if (dash > 0) return $"proves nothing: it dashed on the screen of {who}";
            return float.Parse(parts[3], CultureInfo.InvariantCulture) > NotAtOnceSec ? $"the shield did not break at once on the screen of {who}" : "";
        }

        private string Seen() => string.Format(CultureInfo.InvariantCulture, "{0} {1} {2} {3:F2} {4} {5}", _raised ? "up" : "never", _dashFrames, _shieldFrames, _upSec,
            _knight != null && EvadePushSync.MayEvade(_knight.health) ? "there" : "gone", _told ? "told" : "-");

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (GameController.playerScripts == null || Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest })
            {
                KeepAlive(Wizard(slot).health, _survive, true);
                Wizard(slot).health.invulnerable = true; // the knight strikes back, and a stunned wizard casts nothing
            }
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    _step = order[2];
                    if (!Test.IsHostRole) _knight = null;
                    _said = _raised = _dashed = _told = _after = false;
                    _holds = _step == Late && !Test.IsHostRole;
                    _dashFrames = _shieldFrames = 0;
                    _upSec = 0f;
                }
                if (!Test.IsHostRole && _knight == null && EnemyStateSync.SnapshotIds().TryGetValue(int.Parse(order[3], CultureInfo.InvariantCulture), out var copy)) _knight = copy as WindKnight;
                if (_knight == null) return;
                if (!_said) Answer(order, Ready);
                _said = true;
                Watch();
            }
            else if (order[1] == "count" && isNew && !Test.IsHostRole)
            {
                _holds = false;
                Answer(order, Seen());
            }
        }

        // Every frame. What a player notices of the shield is whether a blow may be evaded: then the guest's own blow is not shown as a hit.
        private void Watch()
        {
            if (_knight == null || _knight.fsm == null || _after) return;
            var state = _knight.fsm.currentState;
            var shield = WindShield.ShieldOf(_knight);
            bool up = EvadePushSync.MayEvade(_knight.health);
            if (ReferenceEquals(state, shield))
            {
                if (_holds && !_told && !shield.windupComplete && EnemyStateSync.IdOf(_knight.fsm) is EnemyNetId copy) RaiseAtTheWord(copy, shield.windupStopwatchID);
                _raised |= shield.windupComplete;
            }
            _raised |= up; // the host may evade in the frame in which it comes up
            if (up) _upSec += Time.deltaTime;
            if (ReferenceEquals(state, DashOf(_knight)))
            {
                _dashed = true;
                _dashFrames++;
                if (up) _shieldFrames++;
            }
            else if (_dashed) _after = true; // of the first dash only
        }

        // Guest: the shield has no wind-up of its own (its clock is never begun, so the first Update raises it). Here it gets one, which only the host's word ends.
        private static bool _holds;
        private static void HeldBack(WindKnight.WindKnightAirShieldState __instance, WindKnight ___parent)
        {
            if (!_holds) return;
            if (EnemyStateSync.IdOf(___parent.fsm) is EnemyNetId copy) Diagnostics.SyncRecorder.WindUpSlowed(copy.Id, LateSec);
            Diagnostics.SyncRecorder.StepApart("the knight raises its shield later here");
            __instance.windupStopwatchID = ChaosStopwatch.Begin(LongestSec);
        }

        private void RaiseAtTheWord(EnemyNetId copy, int clock)
        {
            if (float.IsNegativeInfinity(copy.ShieldOverAt)) return;
            _told = true;
            ChaosStopwatch.Stop(clock);
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif

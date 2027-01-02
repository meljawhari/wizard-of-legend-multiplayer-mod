#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // The ball of the guest's own Water Dash, which the host's word cut short, bursts where the host's does (DashEndPlace.cs, Network/BallAhead.cs). The host ends the dash of its copy in the picture
    // in which it begins. It is played over a line with a delay, two lines of the suite: with 40 ms (latency=40) the word comes while the own dash still runs, with 200 ms after its end, when the ball
    // flies already. A guest that stands still instead does not show it: all steps of the physics then run before its dash ends.
    //   falls-<co-op or versus>   a fall ends the dash
    //   iced-<co-op or versus>    a blow with ice does, a picture later
    //   Without the fix (DashEndPlace.BallIsCut begins with "return;") the ball bursts up to 2.6 units short of the host's or further on.
    [Scenario("dash-ball")]
    internal sealed class DashBallProof : SweepSession, IAutoTestScenario
    {
        private sealed class Row
        {
            public string Name = "";
            public bool Versus, Ice;
        }

        private const string RoomScene = "IceBossLevel", Arm = "arm", Go = "go", DashId = "WaterDash", Skill = "Skill1";
        private const int DashSlot = 1, LongLineMs = 150; // a dash takes 130 to 140 ms
        private const float ReadySec = 15f, AppearSec = 5f, SettleSec = 0.5f, HoldSec = 0.05f, AnswerSec = 0.1f;
        private const float AheadSec = 0.05f;  // less, and the two balls would end side by side without the fix too
        private const float FliesFreely = 9f;  // of 11: a wall that stopped both would hide the difference
        private const float HostsPicture = 0.7f, GuestsPicture = 0.42f; // a step of the dash on the host after the word, and one of the ball
        private const float Same = HostsPicture + GuestsPicture;

        private static DashBallProof? _running;
        private BossRoomEventHandler? _room;
        private Vector2? _end;
        private Vector2 _cutAt;
        private bool _cut, _cast, _held, _ice, _pressed;
        private float _ahead = -1f, _releaseAt, _answerAt; // _ahead: guest, how old its own cast was as the word came
        private bool _wasOver;
        private int _done;

        public DashBallProof(IScenarioHost test) : base(test, false)
        {
            _running = this;
            InputCapture.SetScriptedProvider(Poll);
            GuestClaims.BelieveAll = true;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WaterBallProjectile), nameof(WaterBallProjectile.ResetProjectile)), prefix: new HarmonyMethod(typeof(DashBallProof), nameof(Ends)));
            if (test.IsHostRole) return;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(DashEndPlace), nameof(DashEndPlace.Cut)), prefix: new HarmonyMethod(typeof(DashBallProof), nameof(Hears)));
        }

        private static List<Row> AllRows()
        {
            var rows = new List<Row>();
            foreach (bool versus in new[] { false, true })
            {
                string how = versus ? "versus" : "co-op";
                rows.Add(new Row { Name = "falls-" + how, Versus = versus });
                rows.Add(new Row { Name = "iced-" + how, Versus = versus, Ice = true });
            }
            return rows;
        }

        public override Func<IEnumerable<string>> StepNames => () => AllRows().Select(row => row.Name);

        protected override IEnumerator Play()
        {
            yield return Load(RoomScene);
            yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            foreach (var row in AllRows())
            {
                if (!Test.Wants(row.Name)) continue;
                if (row.Versus != GameController.pvpOn)
                {
                    GameController.TogglePvpMode(row.Versus); // the guest follows
                    yield return Wait(1f);
                }
                yield return EachTime(() => UntilMet(row.Name, attempt => Step(attempt, row)));
                _done++;
            }
            GameController.TogglePvpMode(false);
        }

        private IEnumerator Step(Attempt attempt, Row row)
        {
            yield return Within(ReadySec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position;
            HostPlaces.Put(Wizard(Guest), middle + 6f * Vector2.left);
            HostPlaces.Put(Wizard(0), middle + new Vector2(-7f, -4f)); // out of the way
            yield return Wait(SettleSec);
            string ice = row.Ice ? "1" : "0";
            Order(Arm, ice);
            yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
            if (!HostSays("ready") || GuestSays() != "ready") { Test.Fail(row.Name, $"the dash was not there: the guest says \"{GuestSays()}\""); yield break; }
            Order(Go, ice);
            yield return Within(AppearSec, () => _end != null && GuestSays().Split(',').Length == Said);
            yield return Wait(SettleSec);

            string says = GuestSays(), detail = $"cut at {TextOf(_cutAt)}, the host's ball burst at {(_end is Vector2 there ? TextOf(there) : "no place")}, the guest says \"{says}\" (its ball, age of its cast at the word, whether its dash was over, whether the line is so long that it has to be)";
            string[] parts = says.Split(',');
            if (!_cut || _end == null) { attempt.Miss("the host ended no Water Dash, or had no ball: " + detail); yield break; }
            if (Vector2.Distance(_end.Value, _cutAt) < FliesFreely) { attempt.Miss("something was in the way of the host's ball: " + detail); yield break; }
            if (parts.Length != Said) { Test.Fail(row.Name, "the ball did not burst on the guest: " + detail); yield break; }
            var said = parts.Select(part => float.Parse(part, CultureInfo.InvariantCulture)).ToArray();
            if (said[2] < AheadSec || said[3] > 0f != said[4] > 0f) { attempt.Miss("the guest's dash was not as far as the step wants it when the word came: " + detail); yield break; }
            float apart = Vector2.Distance(new Vector2(said[0], said[1]), _end.Value);
            if (apart <= Same) Test.Pass(row.Name, $"{apart:F2} units apart: {detail}");
            else Test.Fail(row.Name, $"the guest's ball burst {apart:F2} units from the host's: {detail}");
        }

        private const int Said = 5; // numbers

        private static string TextOf(Vector2 at) => string.Format(CultureInfo.InvariantCulture, "{0:F2},{1:F2}", at.x, at.y);

        // -- Both copies -------------------------------------------------------------------------

        private static void Ends(WaterBallProjectile __instance)
        {
            if (_running != null && _running._end == null && GameController.playerScripts != null && ReferenceEquals(__instance.parentEntity, Wizard(Guest))) _running._end = __instance.transform.position;
        }

        // Guest: the first word of the cut, before the mod does anything with it.
        private static void Hears(Player __0)
        {
            var test = _running;
            if (test == null || test._ahead >= 0f || !test._pressed || __0.playerID != Guest || !(__0.assignedSkills[DashSlot] is Player.WaterDash dash)) return;
            test._ahead = AttackDice.CastAgo(dash) ?? 0f;
            test._wasOver = !ReferenceEquals(__0.fsm.currentState, dash);
        }

        public new void Tick(float now)
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        // order: number, stage, ice
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            var wizard = Wizard(Guest);
            var wanted = new RunArcana { Id = DashId };
            if (order[1] == Arm)
            {
                if (isNew && !Test.IsHostRole) Equip(wanted);
                _ice = order[2] == "1";
                _cast = _cut = _pressed = _wasOver = false;
                _ahead = -1f;
                _end = null;
                if (!IsFree(wizard) || !PlayerConfigSync.Is(wizard.assignedSkills[DashSlot], wanted) || SceneThings.All<WaterBallProjectile>().Any(one => one.gameObject.activeInHierarchy)) return;
                if (Test.IsHostRole) MomentHooks.BringBack(Guest); // each fall hurts
                wizard.cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            if (Test.IsHostRole)
            {
                if (_cut || !(wizard.fsm.currentState is Player.WaterDash)) return;
                _cut = true;
                _cutAt = wizard.transform.position;
                if (_ice) Freeze(wizard);
                else wizard.fsm.ChangeState("Fall", true);
                return;
            }
            _cast = true;
            if (now < _answerAt) return;
            _answerAt = now + AnswerSec;
            Answer(order, _end is Vector2 at ? string.Format(CultureInfo.InvariantCulture, "{0:F2},{1:F2},{2:F3},{3},{4}", at.x, at.y, _ahead, _wasOver ? 1 : 0, NetManager.LastRttMs >= LongLineMs ? 1 : 0) : "nothing");
        }

        private static void Freeze(Player wizard)
        {
            var by = Wizard(0);
            wizard.health.invulnerable = false;
            int through = 1 + 2 * wizard.health.CurrentShieldValue; // the dash has a shield, and a blow that it takes ends nothing
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "DashBall", damage = through, attackerPosition = by.transform.position, elementType = ElementType.Water, freezeChance = 1e6f, freezeDuration = 0.3f,
            }, by);
        }

        private static void Equip(RunArcana wanted)
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, DashSlot, wanted);
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        // The stick only until the button is up: the dash has its direction by then, and a wizard that runs on afterwards is none of this step.
        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right, MoveVector = _cast && (!_pressed || _held) ? Vector2.right : Vector2.zero };
            float now = Time.unscaledTime;
            if (_held && now >= _releaseAt)
            {
                _held = false;
                state.ReleasedButtons.Add(Skill);
            }
            else if (_held) state.HeldButtons.Add(Skill);
            else if (!Test.IsHostRole && _cast && !_pressed)
            {
                _held = _pressed = true;
                _releaseAt = now + HoldSec;
                state.PressedButtons.Add(Skill);
                state.HeldButtons.Add(Skill);
            }
            return state;
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            if (_done > 0) Test.Pass("all-ended", $"{_done} steps");
            else Test.Fail("all-ended", "no step was done");
        }
    }
}
#endif

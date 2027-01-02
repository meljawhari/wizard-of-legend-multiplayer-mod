#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // clone-late / clone-late-versus   the guest's game stands still in the very frame in which its walking wizard casts the Chaos Clone Dash. Its press goes out only after that picture, and the
    //              host's wizard walks on meanwhile: the clones are made at another place there (clear-view-versus-who 2027-01-02_03-09-16, 49.5 s: 0.74 units, and their first dash went 18 and
    //              21 degrees another way).
    //   late-guest     150 ms: the host's word where they were made is here while they slide
    //   longer-guest   330 ms: their slide is over inside that picture. They stand still for the word, and slide once more from there
    //   cut-guest      (CloneCutStep.cs) the clones rest, and the guest's next dash is one that the host's wizard never does: a blow comes before it meets the press
    // The first two are judged as the host's word of the first dash comes, before it puts anything right: how far off this screen's dash began, and how many degrees another way it goes.
    // Without the fix: in CloneDashes.Made no "Told(clone, CloneStops.AsItIsMade);" and in CloneStops.CameInALongPicture "=> false;": both fail.
    [Scenario("clone-late")]
    [Scenario("clone-late-versus")]
    internal sealed partial class CloneLateProof : SweepSession, IAutoTestScenario
    {
        private const string Scene = "IceBossLevel", Ready = "ready", Nothing = "nothing", HeldUpThere = "the guest's game stands still at its cast, and the host's wizard walks on";
        private const int DashSlot = 1, Said = 5, Clones = 2;
        private const float LimitSec = 20f, SettleSec = 0.8f, WalkSec = 0.25f, TapSec = 0.05f, AfterSec = 3f, GoneSec = 4f;
        private const float Lane = 10f, BesideLane = 2.6f; // units: so much room the wizard and its clones have
        private const float Apart = 0.6f, Near = 0.4f;     // units: made so far apart at least; then no further apart than a step of a slide and what the two places ever are
        private const float MostDegrees = 15f;             // as the comparison of the recordings
        private const string Late = "late-guest", Longer = "longer-guest";
        private static readonly string[] Names = { Late, Longer };
        private static readonly int[] NapMs = { 150, 330 }; // the game counts up to 333 ms of a picture; over 360 the comparison may lose the wizard (NapTests)
        private static CloneLateProof? _running;
        private static readonly AccessTools.FieldRef<ChaosClone, int> Dashes = AccessTools.FieldRefAccess<ChaosClone, int>("dashCounter");
        private static readonly AccessTools.FieldRef<ChaosClone, Vector2> Way = AccessTools.FieldRefAccess<ChaosClone, Vector2>("moveVector");

        private bool _go, _pressed, _patched;
        private int _napMs, _seen;
        private float _walkUntil = -1f, _releaseAt = -1f, _off, _degrees;
        private Vector2? _made; // where the first clone of the cast was made on this screen

        public CloneLateProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            _running = this;
            GuestClaims.BelieveAll = true; // the guest is given the dash
            InputCapture.SetScriptedProvider(Poll);
        }

        // In a level, when the game's arcana have their data.
        private void Watch()
        {
            if (_patched) return;
            _patched = true;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosClone), "Initialize"), postfix: new HarmonyMethod(typeof(CloneLateProof), nameof(Made)) { priority = Priority.Last });
            WatchCut();
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(CloneDashes), "Follow"), prefix: new HarmonyMethod(typeof(CloneLateProof), nameof(WordComes)));
        }

        private static void Made(ChaosClone __instance, Player __0)
        {
            var test = _running;
            if (test != null && test._cuts && __0.playerID == Guest && test._cut.Count < Clones) test._cut.Add(new Seen2 { It = __instance });
            if (test == null || test._cuts || !test._go || test._made != null || __0.playerID != Guest) return;
            test._made = __instance.transform.position;
            if (test.Test.IsHostRole) return;
            SyncRecorder.StepApart(HeldUpThere, more: "cos/ChaosPortal", fewer: "cos/ChaosPortal"); // the swirl from which they come
            LaneLink.Nap(test._napMs); // the press of this frame has not gone out yet
        }

        // Guest: the host's word of a clone, before this screen's goes by it.
        private static void WordComes(CloneDashes.Clone __0, ShotTarget __1)
        {
            var test = _running;
            if (test == null || test._made == null || __1.Round != 1 || __1.Caster != Guest || Dashes(__0.It) != 1) return;
            var way = Way(__0.It);
            float here = Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg;
            test._off = Mathf.Max(test._off, Vector2.Distance(__0.From, new Vector2(__1.X, __1.Y)));
            test._degrees = Mathf.Max(test._degrees, Mathf.Abs(Mathf.DeltaAngle(here, __1.Way * 180f / 128f)));
            test._seen++;
        }

        public override Func<IEnumerable<string>> StepNames => () => Names.Concat(new[] { Cut });

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : Scene);
            if (Versus) yield return Bell();
            Order("shut"); // the boss must not come
            yield return Within(LimitSec, () => HostSays(Ready) && GuestSays() == Ready);
            yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            Vector2 middle = Versus ? 0.5f * (Vector2)(Wizard(0).transform.position + Wizard(Guest).transform.position)
                : (Vector2)SceneThings.One<BossRoomEventHandler>().transform.Find("BossSpawnPosition").position;
            var start = TestWall.Find(middle + Lane / 2f * Vector2.left, Lane, 1f, out _, ownWithRoomBehind: 0.5f, beside: BesideLane);
            yield return Only(Late, () => UntilMet(Late, attempt => Step(attempt, 0, start)));
            yield return Only(Longer, () => UntilMet(Longer, attempt => Step(attempt, 1, start)));
            yield return Only(Cut, () => UntilMet(Cut, attempt => CutStep(attempt, start)));
            Order("rest");
        }

        private IEnumerator Step(Attempt attempt, int step, Vector2? found)
        {
            if (!(found is Vector2 start))
            {
                attempt.Miss("no room for the clones: " + TestWall.InTheWay);
                yield break;
            }
            HostPlaces.Put(Wizard(Guest), start);
            HostPlaces.Put(Wizard(0), start + 0.5f * Vector2.left); // behind its back: the clones go the other way
            yield return Wait(SettleSec);
            string which = step.ToString(CultureInfo.InvariantCulture), nth = attempt.Number.ToString(CultureInfo.InvariantCulture);
            Order("arm", which, nth);
            yield return Within(LimitSec, () => HostSays(Ready) && GuestSays() == Ready);
            Order("go", which, nth);
            yield return Within(AfterSec, () => _made != null);
            yield return Wait(SettleSec); // their first dash is over on both screens
            Order("count", which, nth);
            yield return Within(LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            Order("over", which, nth); // wipes the answer
            yield return Wait(GoneSec); // both clones
            if (!(_made is Vector2 here) || !(Read(there) is float[] guest))
            {
                attempt.Miss($"no clone was made on both screens; host {_made}, guest {there}");
                yield break;
            }
            float apart = Vector2.Distance(here, new Vector2(guest[0], guest[1]));
            string detail = $"{guest[4]:F0} clones, made {apart:F2} units apart; as the host's word of their first dash came, the guest's had begun {guest[2]:F2} units off and went {guest[3]:F0} degrees another way";
            if (apart < Apart)
            {
                attempt.Miss("the host's wizard did not walk on; " + detail);
                yield break;
            }
            if (guest[4] >= Clones && guest[2] <= Near && guest[3] <= MostDegrees) Test.Pass(Names[step], detail);
            else Test.Fail(Names[step], detail);
        }

        private string Seen() => !(_made is Vector2 made) || _seen == 0 ? Nothing
            : string.Join(",", new[] { made.x, made.y, _off, _degrees, _seen }.Select(n => n.ToString("F2", CultureInfo.InvariantCulture)).ToArray());

        private static float[]? Read(string said)
        {
            string[] parts = said.Split(',');
            return parts.Length != Said ? null : parts.Select(part => float.Parse(part, CultureInfo.InvariantCulture)).ToArray();
        }

        // Both screens, every frame.
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (order[1] == "rest" || GameController.playerScripts == null || Wizard(0) == null || Wizard(Guest) == null) return;
            if (!Versus && SceneThings.One<BossRoomEventHandler>() is BossRoomEventHandler room && room != null) room.GetComponent<Collider2D>().enabled = false;
            if (ObeysCut(order, isNew)) return;
            if (order[1] == "shut")
            {
                Watch();
                Answer(order, Ready);
            }
            else if (order[1] == "arm")
            {
                var wizard = Wizard(Guest);
                _go = _pressed = _cuts = false;
                _napMs = NapMs[int.Parse(order[2], CultureInfo.InvariantCulture)];
                _made = null;
                _off = _degrees = 0f;
                _seen = 0;
                _walkUntil = _releaseAt = -1f;
                if (!IsFree(wizard)) return;
                if (wizard.assignedSkills[DashSlot]?.skillID != Player.ChaosCloneDash.staticID)
                {
                    wizard.AssignSkillSlot(DashSlot, Player.ChaosCloneDash.staticID, false, false);
                    return;
                }
                wizard.cooldownManager.ResetCooldowns();
                Answer(order, Ready);
            }
            else if (order[1] == "go") _go = true;
            else if (order[1] == "over")
            {
                if (isNew) SyncRecorder.StepOver(HeldUpThere);
            }
            else if (isNew && !Test.IsHostRole) Answer(order, Seen());
        }

        // The guest walks to the right, and dashes on the walk.
        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            if (!_go || InputCapture.LocalSlot != Guest || Own == null) return state;
            string button = InputCapture.GameplayActions[DashSlot];
            float now = Time.unscaledTime;
            if (_again && _releaseAt < 0f)
            {
                _again = false;
                _way = Vector2.up;
                state.MoveVector = _way;
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
                _releaseAt = now + TapSec;
            }
            else if (_releaseAt >= 0f)
            {
                bool held = now < _releaseAt;
                (held ? state.HeldButtons : state.ReleasedButtons).Add(button);
                state.MoveVector = _way;
                if (!held) _releaseAt = -1f;
            }
            else if (!_pressed)
            {
                state.MoveVector = Vector2.right;
                if (_walkUntil < 0f) _walkUntil = now + WalkSec;
                if (now < _walkUntil) return state;
                _pressed = true;
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
                _releaseAt = now + TapSec;
            }
            return state;
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif

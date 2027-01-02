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
    // clone-corner / clone-corner-versus   a clone of the Chaos Clone Dash meets a rock on the guest's screen that the host's just passes. In play a few hundredths of a unit make that difference at the
    //              corner of a rock (clear-view-versus-who 2027-01-02_02-11-32, 60.2 s). Here each screen puts a rock of the test's own into the way of the first clone as its second way begins,
    //              the host's a little further aside, and takes it away as that dash is over.
    //   corner-<owner>   the guest's rock ends where the clone's middle goes: its dash fades where the host's did, and it comes to rest there
    //   deep-<owner>     the guest's rock lies squarely in the way, so nothing tells this screen that the host's may have gone another way: it comes to rest where the host's did all the same.
    //                    Only the guest's own: the word about a friend's clone is here first.
    //   aside-<owner>    no rock: the guest's clone comes 1.2 units beside the host's, as after a long picture at the cast. The host's words of where its slide stopped and of where its dash began both
    //                    come in the middle of that dash, and together put it right once: it fades where the host's did
    // Without "CloneStops.BeginsThere" in CloneDashes.ShowStop: aside fails, it fades 1.2 units too far on the other side.
    // Without the fix: in CloneDashes.MayStop "return true;" at its beginning and in CloneDashes.ShowStop "return;": all fail, the clone rests 3 units behind the host's.
    [Scenario("clone-corner")]
    [Scenario("clone-corner-versus")]
    internal sealed class CloneCornerProof : SweepSession, IAutoTestScenario
    {
        private const string Scene = "IceBossLevel", Corner = "corner", Deep = "deep", Aside = "aside", Ready = "ready", Nothing = "nothing";
        private const int DashSlot = 1, Said = 6;
        private const float LimitSec = 20f, SettleSec = 0.8f, TapSec = 0.05f, AfterSec = 3f, GoneSec = 4f;
        private const float Lane = 8f, BesideLane = 2.6f;           // units: so much room the clones have
        private const float Ahead = 3.5f, Thick = 0.5f, Wide = 1.5f; // units: where the rock lies on the clone's way
        private const float HostsRoom = 0.15f, OverTheMiddle = 0.03f, Squarely = 0.6f;
        private const float HeldBack = 1.5f, Near = 0.4f, AsideBy = 1.2f;
        private const float DashSpeed = 50f, Beyond = 0.1f; // its dash ends by the clock, so a step of the game sooner or later: 0.45 units, on the host itself from cast to cast too (2027-01-02_03-22-28)
        private const string RocksApart = "a rock stands a little elsewhere on each screen";
        private static CloneCornerProof? _running;
        private static readonly AccessTools.FieldRef<ChaosClone, int> Dashes = AccessTools.FieldRefAccess<ChaosClone, int>("dashCounter");
        private static readonly AccessTools.FieldRef<ChaosClone, Vector2> Way = AccessTools.FieldRefAccess<ChaosClone, Vector2>("moveVector");
        private static readonly AccessTools.FieldRef<ChaosClone, GameObject> Feet = AccessTools.FieldRefAccess<ChaosClone, GameObject>("floorContact");

        private int _caster = -1;
        private string _how = "";
        private bool _go, _pressed, _patched;
        private float _releaseAt = -1f;
        private ChaosClone? _clone;  // the first one of the cast
        private GameObject? _rock;
        private Vector2? _own, _faded, _stands; // where its dash was over by this screen alone, where the slide after it began, and where it stood last before the next dash

        public CloneCornerProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            _running = this;
            GuestClaims.BelieveAll = true; // each wizard is given the dash
            InputCapture.SetScriptedProvider(Poll);
        }

        // In a level, when the game's arcana have their data.
        private void Watch()
        {
            if (_patched) return;
            _patched = true;
            void After(Type type, string name, string own) =>
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(type, name), postfix: new HarmonyMethod(typeof(CloneCornerProof), own) { priority = Priority.Last });
            After(typeof(ChaosClone), "Initialize", nameof(Made));
            After(typeof(ChaosClone.CloneDashState), "OnEnter", nameof(DashBegins));
            After(typeof(CloneDashes), "Follow", nameof(Follows));
            After(typeof(ChaosClone.CloneSlideState), "OnEnter", nameof(SlideBegins));
            After(typeof(ChaosClone.CloneIdleState), "OnEnter", nameof(Rests));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosClone.CloneMoveState), "ExitTransition"), prefix: new HarmonyMethod(typeof(CloneCornerProof), nameof(DashIsOver)) { priority = Priority.First });
        }

        private static void Made(ChaosClone __instance, Player __0)
        {
            var test = _running;
            if (test == null || !test._go || test._clone != null || __0.playerID != test._caster) return;
            test._clone = __instance;
            if (test._how == Aside && !test.Test.IsHostRole) BodyMoves.By(__instance.transform, __instance.GetComponent<Rigidbody2D>(), AsideBy * Vector2.left);
        }

        private static CloneCornerProof? InTheSecondWay(ChaosClone clone) => _running != null && ReferenceEquals(_running._clone, clone) && Dashes(clone) == 1 ? _running : null;

        private static void DashBegins(ChaosClone.CloneDashState __instance)
        {
            var clone = __instance.parent;
            var test = InTheSecondWay(clone);
            if (test == null) return;
            if (test._how == Aside) test._own = clone.transform.position;
            else if (test.Test.IsHostRole) test.PutRock(clone.transform.position, Way(clone));
        }

        // Guest: its clone has taken up the host's beginning and way.
        private static void Follows(ShotTarget __1)
        {
            var test = _running;
            if (test == null || test._clone == null || test._how == Aside || __1.Index != 0 || __1.Round != 1 || __1.Caster != test._caster || InTheSecondWay(test._clone) == null) return;
            float angle = __1.Way * Mathf.PI / 128f;
            var way = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            test.PutRock(new Vector2(__1.X, __1.Y), way);
        }

        // It lies on the far side of the clone's way, seen from the wizard, to which both clones dash.
        private void PutRock(Vector2 from, Vector2 way)
        {
            TakeRock();
            var body = Feet(_clone!).GetComponent<Collider2D>();
            float half = Mathf.Min(body.bounds.extents.x, body.bounds.extents.y);
            float edge = Test.IsHostRole ? half + HostsRoom : _how == Deep ? -Squarely : -OverTheMiddle;
            Vector2 outward = new Vector2(-way.y, way.x).normalized;
            if (way.y > 0f) outward = -outward; // the clone comes from below
            _rock = new GameObject("RockOfTheTest") { layer = LayerMask.NameToLayer("Wall") };
            _rock.transform.position = from + (Vector2)(body.bounds.center - _clone!.transform.position) + (Ahead + half + Thick / 2f) * way.normalized + (edge + Wide / 2f) * outward;
            _rock.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg);
            _rock.AddComponent<BoxCollider2D>().size = new Vector2(Thick, Wide);
            SyncRecorder.StepApart(RocksApart, more: _how == Deep ? "snd/ChaosFade" : "", fewer: _how == Deep ? "snd/ChaosFade" : "");
        }

        private void TakeRock()
        {
            if (_rock == null) return;
            _rock.GetComponent<Collider2D>().enabled = false;
            UnityEngine.Object.Destroy(_rock);
            _rock = null;
        }

        private static void DashIsOver(ChaosClone.CloneMoveState __instance)
        {
            if (!(__instance is ChaosClone.CloneDashState) || !(InTheSecondWay(__instance.parent) is CloneCornerProof test)) return;
            test._own = test._own ?? (Vector2)__instance.parent.transform.position;
        }

        private static void SlideBegins(ChaosClone.CloneSlideState __instance)
        {
            if (!(InTheSecondWay(__instance.parent) is CloneCornerProof test)) return;
            test._faded = __instance.parent.transform.position;
            test.TakeRock();
        }

        private static void Rests(ChaosClone.CloneIdleState __instance)
        {
            if (InTheSecondWay(__instance.parent) is CloneCornerProof test) test._stands = __instance.parent.transform.position;
        }

        private static string NameOfStep(string how, int caster) => $"{how}-{NameOf(caster)}";
        private static readonly string[] Hows = { Corner, Deep, Aside };
        private static IEnumerable<int> CastersOf(string how) => how != Corner ? new[] { Guest } : new[] { 0, Guest };
        public override Func<IEnumerable<string>> StepNames => () => Hows.SelectMany(how => CastersOf(how).Select(caster => NameOfStep(how, caster)));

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
            foreach (string how in Hows)
                foreach (int caster in CastersOf(how))
                    yield return Only(NameOfStep(how, caster), () => UntilMet(NameOfStep(how, caster), attempt => Step(attempt, how, caster, start)));
            Order("rest");
        }

        private IEnumerator Step(Attempt attempt, string how, int caster, Vector2? found)
        {
            if (!(found is Vector2 start))
            {
                attempt.Miss("no room for the clones: " + TestWall.InTheWay);
                yield break;
            }
            HostPlaces.Put(Wizard(caster), start);
            HostPlaces.Put(Wizard(Guest - caster), start + 0.5f * Vector2.left); // behind its back: the clones go the other way
            yield return Wait(SettleSec);
            string who = caster.ToString(CultureInfo.InvariantCulture), nth = attempt.Number.ToString(CultureInfo.InvariantCulture);
            Order("arm", who, how, nth);
            yield return Within(LimitSec, () => HostSays(Ready) && GuestSays() == Ready);
            Order("go", who, how, nth);
            yield return Within(AfterSec, () => _stands != null);
            yield return Wait(SettleSec); // it is at rest on the guest's screen too, and the host's word is there
            Order("count", who, how, nth);
            yield return Within(LimitSec, () => GuestSays() != "");
            string here = Seen(), there = GuestSays();
            Order("over", who, how, nth); // wipes the answer
            yield return Wait(GoneSec); // both clones
            string detail = $"where its dash {(how == Aside ? "began" : "was over")} by this screen alone, where it faded, and where it stood then: host {here}, guest {there}";
            if (!(Read(here) is Vector2[] host) || !(Read(there) is Vector2[] guest))
            {
                attempt.Miss("the clone did not dash on both screens; " + detail);
                yield break;
            }
            if (Vector2.Distance(host[0], guest[0]) < (how == Aside ? AsideBy / 2f : HeldBack))
            {
                attempt.Miss((how == Aside ? "the guest's clone did not begin aside; " : "the rock did not hold the guest's clone back; ") + detail);
                yield break;
            }
            bool fades = how == Deep || Vector2.Distance(host[1], guest[1]) <= (how == Aside ? DashSpeed * Time.fixedDeltaTime + Beyond : Near);
            if (fades && Vector2.Distance(host[2], guest[2]) <= Near) Test.Pass(NameOfStep(how, caster), detail);
            else Test.Fail(NameOfStep(how, caster), detail);
        }

        private string Seen()
        {
            if (!(_own is Vector2 own) || !(_faded is Vector2 faded) || !(_stands is Vector2 now)) return Nothing;
            return string.Join(",", new[] { own.x, own.y, faded.x, faded.y, now.x, now.y }.Select(n => n.ToString("F2", CultureInfo.InvariantCulture)).ToArray());
        }

        private static Vector2[]? Read(string said)
        {
            string[] parts = said.Split(',');
            if (parts.Length != Said) return null;
            float[] n = parts.Select(part => float.Parse(part, CultureInfo.InvariantCulture)).ToArray();
            return new[] { new Vector2(n[0], n[1]), new Vector2(n[2], n[3]), new Vector2(n[4], n[5]) };
        }

        // Both screens, every frame.
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (order[1] == "rest" || GameController.playerScripts == null || Wizard(0) == null || Wizard(Guest) == null) return;
            if (!Versus && SceneThings.One<BossRoomEventHandler>() is BossRoomEventHandler room && room != null) room.GetComponent<Collider2D>().enabled = false;
            if (order[1] == "shut")
            {
                Watch();
                Answer(order, Ready);
                return;
            }
            if (_clone != null && _stands != null && Dashes(_clone) == 1) _stands = _clone.transform.position; // a late word moves it after it has come to rest
            int caster = int.Parse(order[2], CultureInfo.InvariantCulture);
            if (order[1] == "arm")
            {
                var wizard = Wizard(caster);
                _go = _pressed = false;
                _caster = caster;
                _how = order[3];
                _clone = null;
                _own = _faded = _stands = null;
                TakeRock();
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
                if (isNew && _how != Aside) SyncRecorder.StepOver(RocksApart);
            }
            else if (isNew && !Test.IsHostRole) Answer(order, Seen());
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            string button = InputCapture.GameplayActions[DashSlot];
            float now = Time.unscaledTime;
            if (_releaseAt >= 0f)
            {
                bool held = now < _releaseAt;
                (held ? state.HeldButtons : state.ReleasedButtons).Add(button);
                state.MoveVector = Vector2.right;
                if (!held) _releaseAt = -1f;
            }
            else if (_go && !_pressed && _caster == InputCapture.LocalSlot && Own != null && IsFree(Own))
            {
                _pressed = true;
                state.MoveVector = Vector2.right;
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

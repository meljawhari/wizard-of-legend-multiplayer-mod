#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // held-casts          in the hub
    // held-casts-versus   in the arena
    // Two arcana that the guest holds, and that the host's copy must hold exactly as long.
    //   every-beat     the Chaos Ball, let go a little later with every cast. The host's clock for the beats is put off by LateSec, so
    //                  that the last one is due there only after the release. It must take place all the same.
    //                  Without the fix: in Network/HeldBeats.cs let ToldBeats.Hear begin with "return;". Expected then: every-beat fails.
    //   every-volley   in the same casts: which beats charge the ball and which shoot. In every second cast the host's clock still charges as the first shot is told, in the
    //                  others it is through before the last charges are told. Each cast must shoot as often as on the guest's screen.
    //                  Without the fix: in Network/HeldBeats.cs let ToldBeats.IsNext be true. Expected then: every-volley fails, one less and one more in turn; every-beat does not.
    //   goes-off-at-once  versus: the host's Bolt Claymore, cast right at the guest's wizard. The guest's copy goes off at most 3 pictures after it is there, whenever the word came.
    //                  Without the fix: in ArcanaMeets.OneIsHere return at once. Expected then: up to seven.
    //   held-as-long   the Ball Lightning: a tap, then a longer press while the guest's wizard still raises its arm (slowed down here, as
    //                  somebody's signature does). The host's has raised it between the two and finds the button up.
    //                  Without the fix: in HoldTells.cs let Looks begin with "return;". Expected then: held-as-long fails.
    //                  In every second cast its arm is up in the last frame before the second press, which the arcana has not looked at yet.
    //                  Without the fix: in HoldTells.Of leave out "&& _looked". Expected then: held-as-long fails too.
    //   every-charge-<arcana>  the others that charge. The host's wizard gets a charge every SlowPace seconds instead of 0.2, so it is behind when the ball is let go. It must go
    //                  off with as many charges as on the guest's screen: they are its strength.
    //                  Without the fix: in BallNeedles.cs leave only UseChaosBall in Charging. Expected then: every-charge-* fail, with fewer on the host's screen.
    //                  Shock Nova strikes once for each charge. Without its fix: in BallNeedles.cs let CatchUpNova begin with "return;". Expected then: every-charge-UseShockNova fails.
    //   last-charge-<arcana>  the guest's own gets a charge in the very look that finds its button up, and its game stands still for LateMs right after that: the input that tells of the charge comes
    //                  later than the one with the button. The host's must go off with as many charges.
    //                  Without the fix: in BallNeedles.cs let MayGetMore begin with "return false;". Expected then: last-charge-* fail, one fewer on the host's screen.
    //   in-hand-<arcana>  the host's wizard holds a ball. On the guest the host's word that it met somebody is there while the copy still holds it: it must wait until
    //                  the ball is let go, and nothing may happen to the one in the hand.
    //                  Without the fix: in ArcanaMeets.cs let IsInHand begin with "return false;". Expected then: in-hand-* fail.
    //   second-press-<caster>  the Bolt Claymore goes off at a second press. The other screen's copy begins to listen for it a quarter of a second later than its player's own screen,
    //                  so the press has come and gone by then. It must set the copy's off all the same.
    //                  Without the fix: in SecondPresses.cs let ByWord begin with "pressed = false; return false;". Expected then: both second-press-* fail, "by itself" on the other screen.
    //   after-<swing>-<owner>  a swing that went off charged, and then a held arcana with no swing between, of the guest and of the host: in the hand as long on both screens.
    //                  Without the fix: in Network/HoldRule.cs let WindsUp be "(word & AimOptions.WindsUp) != 0" and LongestWaitSec 1000. Expected then: all after-* fail.
    [Scenario("held-casts")]
    [Scenario("held-casts-versus")]
    internal sealed class HeldCastsProof : SweepSession, IAutoTestScenario
    {
        private const string Needles = "UseChaosBall", Lightning = "ShootBallLightning", Nova = "UseShockNova", Skill = "Skill2";
        private const int ArcanaSlot = 2, Casts = 10;
        private const float LateSec = 0.06f, HoldSec = 0.95f, LaterSec = 0.01f; // a beat every 0.1 s
        private const float TapSec = 0.04f, GapSec = 0.35f, SecondSec = 0.6f, SlowAnim = 0.05f, ArmWaitSec = 0.3f;
        private const float RestSec = 0.8f, LimitSec = 90f, SameSec = 0.15f;

        private const int ChargedCasts = 3;
        private const float SlowPace = 0.35f, NovaPace = 0.45f; // instead of 0.2 and 0.25 s
        private static readonly string[] Charged = { "UseVacuumFlame", "UseWindBall", "UseWaterBall", "UseExplodingBoulder", Nova }; // the game never makes the state of the Charged Arrow
        private readonly List<int> _charges = new List<int>(); // of each ball on this screen as it was let go
        private Projectile? _ball;
        private ShockNova? _nova;
        private int Turns => _last || Array.IndexOf(Charged, _id) >= 0 ? ChargedCasts : Casts;
        private const string Last = "last";
        private const int LateMs = 60; // of the 250 that the copy waits
        private const float NotFullSec = 0.62f; // from the press on: arm up and some of its five charges
        private static readonly string[] LastCharged = { Lightning, "UseVacuumFlame", "UseWindBall", "UseWaterBall", "UseExplodingBoulder" };
        private bool _last, _lastDue;
        private int _lastGiven;

        private const string HandArm = "hand-arm", Hand = "hand", Kept = "kept", Lost = "met somebody in the hand";
        private const float HandSec = 0.9f, WordAfterSec = 0.25f, LooksAfterSec = 0.15f; // the word waits for 0.25 s and a round trip
        private static readonly Dictionary<string, Catcher> Balls = new Dictionary<string, Catcher>
        {
            { Needles, Catcher.ChaosBall }, { "UseExplodingBoulder", Catcher.Boulder }, { "UseWindBall", Catcher.WindBall }, { "UseVacuumFlame", Catcher.VacuumFlame }, { "UseWaterBall", Catcher.WaterBall }
        };
        private static int ChargeOf(Projectile ball) => ball switch
        {
            ExplodingBoulder boulder => boulder.currentCharge,
            WindBall wind => wind.currentCharge,
            VacuumFlame flame => flame.currentCharge,
            WaterBallProjectile water => water.currentCharge,
            BallLightning lightning => lightning.currentCharge,
            _ => ((ChargedArrow)ball).currentCharge
        };
        private Projectile? _inHand;
        private int _thing;
        private float _handSince, _wordAt;
        private bool _holdsForTest;
        private string _handSays = "";

        private const string PressArm = "press-arm", Press = "press", Claymore = "ShootBoltClaymore", ByPress = "by-the-press", ByItself = "by-itself";
        private const float SecondPressSec = 0.35f, PressSec = 0.1f, FirstPressLimitSec = 3f;
        private static string _setOff = ""; // how the claymore of _presser went off on this screen
        private static int _presser = -1;
        private static bool _listensLate;
        private bool _pressesNow;
        private float _claymoreAt;
        private const string SwingArm = "swing-arm", SwingGo = "swing-go";
        private readonly AfterChargedSwing _afterSwing = new AfterChargedSwing();
        private bool _swings; // the buttons are those of the steps after-*

        private static readonly string[] OfNeedles = { "every-beat", "every-volley", "was-behind" }, OfLightning = { "held-as-long", "second-press-counted" };
        private static string EveryCharge(string id) => "every-charge-" + id;
        private static string LastCharge(string id) => "last-charge-" + id;
        private static string InHand(string id) => "in-hand-" + id;
        private static string AfterSwing(string swing, int caster) => $"after-{swing}-{NameOf(caster)}";

        // versus: the host's wizard casts its claymore right at the guest's. The word is there before the copy's claymore, which goes off as soon as it is there.
        private const string AtOnce = "goes-off-at-once", BesideArm = "beside-arm", Beside = "beside";
        private const int BesideCasts = 8, MostPictures = 3;
        private const float HeldSec = 0.4f;
        private static int _madeIn = -1, _wordFirst, _pictures = -1;
        private bool _presses1;

        // The copy begins its cast only when the word is here, as after a long picture. By itself that came about in none of eight casts (the rehearsal of 2027-01-01_00-19-46).
        private static float _heldFrom;

        private static bool CastsAfterTheWord(Player.SkillState __instance)
        {
            if (_madeIn != 0 || !(__instance is Player.ShootBoltClaymore) || __instance.parent != Wizard(0) || ArcanaMeets.WordIsHere(Catcher.Claymore, 0)) return true;
            if (_heldFrom == 0f) _heldFrom = Time.unscaledTime;
            return Time.unscaledTime - _heldFrom > HeldSec;
        }

        private static void ClaymoreMade(Player.ProjectileAttackState __instance, Projectile __result)
        {
            if (!(__result is BoltClaymore) || __instance.parent != Wizard(0) || _madeIn != 0) return;
            _madeIn = Time.frameCount;
            _wordFirst = ArcanaMeets.WordIsHere(Catcher.Claymore, 0) ? 1 : 0;
        }

        private static void ClaymoreGoes(BoltClaymore __instance)
        {
            if (_madeIn > 0 && _pictures < 0 && __instance.parentEntity == (Entity)Wizard(0)) _pictures = Time.frameCount - _madeIn;
        }

        private IEnumerator GoesOffAtOnce(Vector2 start)
        {
            var counted = new List<int>();
            string all = "";
            Vector2 own = Wizard(0).transform.position, guests = Wizard(Guest).transform.position;
            for (int cast = 0; cast < BesideCasts; cast++)
            {
                Order(BesideArm, cast.ToString(CultureInfo.InvariantCulture));
                yield return Within(15f, () => GuestSays() == "ready" && Has(Wizard(0), Claymore) && IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
                HostPlaces.Put(Wizard(0), start);
                HostPlaces.Put(Wizard(Guest), start + 1.2f * Vector2.right); // the claymore appears one unit before its wizard
                yield return Within(1f, () => false, orNot: "the guest has both there too");
                Order(Beside, cast.ToString(CultureInfo.InvariantCulture));
                yield return Within(3f, () => GuestSays().Contains(" "));
                string[] said = GuestSays().Split(' ');
                all += (all == "" ? "" : ", ") + (said.Length < 2 ? "not at all" : said[1] + (said[0] == "1" ? "" : " (its word came later)"));
                if (said.Length == 2 && said[0] == "1") counted.Add(int.Parse(said[1], CultureInfo.InvariantCulture));
                _presses1 = false;
                yield return Wait(1f);
            }
            // Back again: beside each other the host's casts of the steps after this one struck the guest's wizard out of its own (2027-01-01_01-45-00: 102 blows, none before).
            HostPlaces.Put(Wizard(0), own);
            HostPlaces.Put(Wizard(Guest), guests);
            yield return Wait(1f);
            string detail = $"pictures until the guest's copy went off: {all}";
            if (counted.Count < 3) Test.Fail(AtOnce, "nothing was tested, the word was there first in fewer than 3 casts: " + detail);
            else if (counted.Max() <= MostPictures) Test.Pass(AtOnce, detail);
            else Test.Fail(AtOnce, detail);
        }

        // Both screens.
        private void ObeyBeside(string[] order, bool isNew)
        {
            if (order[1] == BesideArm)
            {
                if (isNew)
                {
                    _go = _holdsForTest = _pressesNow = _presses1 = false;
                    _presser = _madeIn = _pictures = -1;
                    if (Test.IsHostRole) CaughtProof.Equip(Claymore);
                }
                if (!Has(Wizard(0), Claymore) || !IsFree(Wizard(0)) || !IsFree(Wizard(Guest))) return;
                Wizard(0).cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            if (isNew)
            {
                _madeIn = 0;
                _heldFrom = 0f;
                _handSince = Time.unscaledTime;
                _presses1 = Test.IsHostRole;
            }
            if (!Test.IsHostRole && _pictures >= 0) Answer(order, $"{_wordFirst} {_pictures}");
        }

        private static string SecondPress(int caster) => "second-press-" + (caster == 0 ? "host" : "guest");

        public override Func<IEnumerable<string>> StepNames => () => OfNeedles.Concat(OfLightning).Concat(Charged.Select(EveryCharge)).Concat(LastCharged.Select(LastCharge)).Concat(Balls.Keys.Select(InHand))
            .Concat(new[] { SecondPress(Guest), SecondPress(0) }).Concat(Versus ? new[] { AtOnce } : new string[0]).Concat(AfterChargedSwing.Swings.SelectMany(swing => new[] { Guest, 0 }.Select(caster => AfterSwing(swing, caster))));

        private readonly BoolVarStatMod _survive = new BoolVarStatMod("HeldCasts", true, 0);
        private readonly List<float> _lasted = new List<float>(); // on this screen: from the begin of each cast to its shot
        private Player.SkillState? _running;
        private bool _shot, _putOff, _go, _down;
        private string _id = "";
        private float _began, _pressAt, _releaseAt;
        private bool _armSlowed, _armDue, _armUp;
        private int _casts, _presses, _beatsBefore;
        private readonly List<int> _volleysBefore = new List<int>(); // on this screen, as each cast began
        private bool _heardBegin, _wrongKind, _putBack;
        private int _stillCharged, _wasThrough; // how often the host's clock asked for the wrong kind of beat

        public HeldCastsProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            GuestClaims.BelieveAll = true;
            InputCapture.SetScriptedProvider(test.IsHostRole ? new Func<InputState>(PollHost) : Poll);
            F4Patches.Harmony.Patch(HarmonyLib.AccessTools.DeclaredMethod(HarmonyLib.AccessTools.Inner(typeof(Player.ShootBoltClaymore), "<HandleDetonation>c__Iterator0"), "MoveNext"), prefix: new HarmonyLib.HarmonyMethod(typeof(HeldCastsProof), nameof(ListensLate)));
            F4Patches.Harmony.Patch(HarmonyLib.AccessTools.DeclaredMethod(typeof(BoltClaymore), nameof(BoltClaymore.Detonate)), prefix: new HarmonyLib.HarmonyMethod(typeof(HeldCastsProof), nameof(GoesOff)));
            F4Patches.Harmony.Patch(HarmonyLib.AccessTools.DeclaredMethod(typeof(BoltClaymore), nameof(BoltClaymore.FixedUpdate)), prefix: new HarmonyLib.HarmonyMethod(typeof(HeldCastsProof), nameof(StaysThere)));
            if (test.IsHostRole)
            {
                _hostsTest = this;
                F4Patches.Harmony.Patch(HarmonyLib.AccessTools.DeclaredMethod(typeof(Player.ProjectileHoldAttackState), nameof(Player.ProjectileHoldAttackState.Update)),
                    prefix: new HarmonyLib.HarmonyMethod(typeof(HeldCastsProof), nameof(AskForTheWrongKind)), postfix: new HarmonyLib.HarmonyMethod(typeof(HeldCastsProof), nameof(PutTheClockBack)));
                return;
            }
            _test1 = this;
            F4Patches.Harmony.Patch(HarmonyLib.AccessTools.DeclaredMethod(typeof(Player.ProjectileAttackState), nameof(Player.ProjectileAttackState.CreateProjectile)), postfix: new HarmonyLib.HarmonyMethod(typeof(HeldCastsProof), nameof(ClaymoreMade)));
            F4Patches.Harmony.Patch(HarmonyLib.AccessTools.DeclaredMethod(typeof(Player.SkillState), nameof(Player.SkillState.Update)), prefix: new HarmonyLib.HarmonyMethod(typeof(HeldCastsProof), nameof(CastsAfterTheWord)));
            F4Patches.Harmony.Patch(HarmonyLib.AccessTools.DeclaredMethod(typeof(BoltClaymore), nameof(BoltClaymore.Detonate)), postfix: new HarmonyLib.HarmonyMethod(typeof(HeldCastsProof), nameof(ClaymoreGoes)));
            F4Patches.Harmony.Patch(HarmonyLib.AccessTools.DeclaredMethod(typeof(Player.SkillState), nameof(Player.SkillState.Update)), postfix: new HarmonyLib.HarmonyMethod(typeof(HeldCastsProof), nameof(RaiseTheArm)));
            F4Patches.Harmony.Patch(HarmonyLib.AccessTools.DeclaredMethod(typeof(Player.ProjectileChargeAttackState), nameof(Player.ProjectileChargeAttackState.HandleHoldButton)),
                prefix: new HarmonyLib.HarmonyMethod(typeof(HeldCastsProof), nameof(ChargeNow)), postfix: new HarmonyLib.HarmonyMethod(typeof(HeldCastsProof), nameof(StandStill)));
        }

        // Guest: its own ball. A charge is due in this look.
        private static void ChargeNow(Player.ProjectileChargeAttackState __instance, out bool __state)
        {
            __state = false;
            if (_test1 == null || !_test1._lastDue || __instance.parent != Wizard(Guest) || __instance.parent.inputDevice.GetButton(Skill)) return;
            _test1._lastDue = false;
            if (!ChaosStopwatch.entries.TryGetValue(__instance.chargeStopwatchID, out var clock)) return;
            if (clock.charges == 0 && clock.intervalsRemaining > 0)
            {
                clock.charges++;
                clock.intervalsRemaining--;
            }
            __state = clock.charges > 0;
            SyncRecorder.StepApart("the last charge comes just as the button is let go");
        }

        private static void StandStill(bool __state)
        {
            if (!__state) return;
            _test1!._lastGiven++;
            LaneLink.Nap(LateMs);
        }

        // The copy's wait of a quarter of a second takes twice as long: its second step is put off once.
        private static bool ListensLate(object __instance, ref bool __result)
        {
            if (!_listensLate || (int)HarmonyLib.AccessTools.Field(__instance.GetType(), "$PC").GetValue(__instance) != 1 || _presser < 0 || _presser == NetManager.OwnSlot) return true;
            _listensLate = false;
            __result = true; // it goes on waiting for what it waited for
            return false;
        }

        // The same on every screen. The copy's goes off later on purpose, and flew on until then: its flashes stood 1.6 units from the host's (held-casts-versus 2026-12-30_08-04-54, 85.7 s).
        private static void StaysThere(BoltClaymore __instance)
        {
            if (_presser >= 0 && __instance.parentEntity == (Entity)Wizard(_presser)) __instance.moveSpeed = 0f;
        }

        private static void GoesOff(BoltClaymore __instance, bool __0)
        {
            if (_presser < 0 || _setOff != "" || __instance.parentEntity != (Entity)Wizard(_presser)) return;
            _setOff = __0 ? ByPress : ByItself;
        }

        // Guest: the game raises the arm at the end of an update, and looks at the button in the next one.
        private static HeldCastsProof? _test1;

        private static void RaiseTheArm(Player.SkillState __instance)
        {
            var test = _test1;
            if (test == null || !test._armDue || !ReferenceEquals(__instance, test._running) || __instance.holdStarted) return;
            test._armDue = false;
            __instance.holdStarted = test._armUp = true;
        }

        // Host: the clock of the guest's copy is not where the guest's own is, in the very frame in which the word is there. By itself that needs a long frame at the right moment
        // (held-casts-versus 2026-12-29_22-25-47, 53.0 s: 133 ms as the cast began).
        private static HeldCastsProof? _hostsTest;
        private const int FullAfter = 5, StillCharging = 3; // beats

        private static void AskForTheWrongKind(Player.ProjectileHoldAttackState __instance)
        {
            var test = _hostsTest;
            if (test == null || test._id != Needles || !ReferenceEquals(__instance, test._running) || !(__instance is Player.UseChaosBall ball)) return;
            byte word = NetManager.RemoteInputs[Guest].Shot;
            int told = word & OwnBeats.Most;
            if ((word & OwnBeats.Mark) == 0) return;
            if (told < StillCharging) test._heardBegin = true; // until then it can be about the cast before
            if (!test._heardBegin || test._wrongKind || !ball.holdStarted || ball.holdReleased || ball.currentProjectile == null) return;
            if (test._volleysBefore.Count % 2 == 1)
            {
                if (told <= FullAfter) return;
                ball.fullyCharged = false;
                ball.chargeStopwatchID = ChaosStopwatch.Begin(0f, true, 0f, 1, 0); // one more charge, now
                test._stillCharged++;
            }
            else
            {
                if (told < StillCharging || told >= FullAfter) return;
                ball.fullyCharged = test._putBack = true;
                ball.postStopwatchID = -1; // over
                test._wasThrough++;
            }
            test._wrongKind = true;
        }

        private static void PutTheClockBack(Player.ProjectileHoldAttackState __instance)
        {
            var test = _hostsTest;
            if (test == null || !test._putBack || !ReferenceEquals(__instance, test._running)) return;
            test._putBack = false;
            ((Player.UseChaosBall)__instance).fullyCharged = false;
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            if (Versus)
            {
                yield return Load(Arena.Scene);
                yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            }
            Vector2 start = Wizard(Guest).transform.position;
            // Inside EachTime, all of them: until STICKHOST only the last ones were, and "times=3" played the others once (the trial of BALLSTART2).
            foreach (string id in new[] { Needles, Lightning })
                if ((id == Needles ? OfNeedles : OfLightning).Any(name => Test.Wants(name))) yield return EachTime(() => HoldsOf(id, start));
            foreach (string id in Charged) yield return Only(EveryCharge(id), () => EveryChargeOf(id));
            foreach (string id in LastCharged) yield return Only(LastCharge(id), () => LastChargeOf(id));
            foreach (int caster in new[] { Guest, 0 }) yield return Only(SecondPress(caster), () => SecondPressOf(caster));
            _presser = -1;
            if (Versus) yield return Only(AtOnce, () => GoesOffAtOnce(start));
            foreach (string id in Balls.Keys) yield return Only(InHand(id), () => StaysInHand(id));
            foreach (string swing in AfterChargedSwing.Swings)
                foreach (int caster in new[] { Guest, 0 })
                    if (Test.Wants(AfterSwing(swing, caster))) yield return EachTime(() => HoldsAfterASwing(swing, caster));
        }

        private IEnumerator HoldsOf(string id, Vector2 start)
        {
            // The Chaos Balls have driven it back by ten units. From there the time of a Ball Lightning is over just before the wall or just behind it, by a step of physics, and only
            // some gave the spark of a wall (2026-12-29_16-13-42, 45.9 s, and in every run before it).
            if (Versus && id == Lightning)
            {
                HostPlaces.Put(Wizard(Guest), start);
                yield return Wait(0.5f);
            }
            _stillCharged = _wasThrough = 0; // each lap has to show it by itself
            Order("arm", id);
            yield return Within(15f, () => GuestSays() == "ready" && Has(Wizard(Guest), id));
            int madeUp = BallNeedles.MadeUp;
            Order("go", id);
            yield return Within(LimitSec, () => Said().Length >= Casts + 1);
            yield return Wait(1f);
            string[] there = Said();
            if (id == Needles)
            {
                int here = BallNeedles.Total[Guest] - _beatsBefore;
                string[] counted = there[0].Split('/');
                string beats = $"{counted[0]} beats in {there.Length - 1} casts on the guest's screen, {here} on the host's";
                if (there.Length > Casts && counted[0] == here.ToString()) Test.Pass("every-beat", beats);
                else Test.Fail("every-beat", beats);
                // Not one beat too many or too few, but one of the other kind.
                string shots = $"shots of each cast on the guest's screen {counted[counted.Length - 1]}, on the host's {VolleysOfEach()}; its clock still charged {_stillCharged} times and was through {_wasThrough} times";
                if (counted.Length == 2 && counted[1] == VolleysOfEach() && _stillCharged >= Casts / 2 - 1 && _wasThrough >= Casts / 2 - 1) Test.Pass("every-volley", shots);
                else Test.Fail("every-volley", shots);
                // If the host was never behind, nothing was tested.
                if (BallNeedles.MadeUp > madeUp) Test.Pass("was-behind", $"{BallNeedles.MadeUp - madeUp} beats made up for");
                else Test.Fail("was-behind", "the host's clock was never behind");
                yield break;
            }
            float[] lasted = there.Skip(1).Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            string detail = $"seconds on the guest's screen {string.Join(" ", there.Skip(1).ToArray())}, on the host's {Lasted()}";
            bool same = lasted.Length >= Casts && lasted.Length == _lasted.Count && lasted.Select((sec, i) => Mathf.Abs(sec - _lasted[i])).All(d => d < SameSec);
            if (same) Test.Pass("held-as-long", detail);
            else Test.Fail("held-as-long", detail);
            if (lasted.Length > 0 && lasted.Min() > GapSec + SecondSec / 2f) Test.Pass("second-press-counted", detail);
            else Test.Fail("second-press-counted", detail);
        }

        private IEnumerator EveryChargeOf(string id)
        {
            Order("arm", id);
            yield return Within(15f, () => GuestSays() == "ready" && Has(Wizard(Guest), id));
            int madeUp = BallNeedles.MadeUp;
            Order("go", id);
            yield return Within(LimitSec, () => Said().Length >= ChargedCasts + 1);
            yield return Wait(1f);
            string there = Said()[0], here = Charges();
            string detail = $"charges on the guest's screen {there}, on the host's {here}, {BallNeedles.MadeUp - madeUp} made up for";
            // If the host was never behind, nothing was tested.
            if (_charges.Count == ChargedCasts && there == here && BallNeedles.MadeUp > madeUp) Test.Pass(EveryCharge(id), detail);
            else Test.Fail(EveryCharge(id), detail);
        }

        private IEnumerator LastChargeOf(string id)
        {
            Order("arm", id, Last);
            yield return Within(15f, () => GuestSays() == "ready" && Has(Wizard(Guest), id));
            Order("go", id, Last);
            yield return Within(LimitSec, () => Said().Length >= ChargedCasts + 1);
            yield return Wait(1f);
            string[] there = Said()[0].Split('/');
            string here = Charges(), detail = $"charges on the guest's screen {there[0]}, on the host's {here}; {there[there.Length - 1]} of them came with the release";
            bool came = there.Length == 2 && there[1] == ChargedCasts.ToString(CultureInfo.InvariantCulture);
            if (came && _charges.Count == ChargedCasts && there[0] == here) Test.Pass(LastCharge(id), detail);
            else Test.Fail(LastCharge(id), (came ? "" : "nothing was tested, not every cast got a charge with its release: ") + detail);
        }

        private IEnumerator SecondPressOf(int caster)
        {
            Order(PressArm, caster.ToString(CultureInfo.InvariantCulture));
            yield return Within(15f, () => GuestSays() == "ready" && Has(Wizard(caster), Claymore) && IsFree(Wizard(caster)));
            bool ready = GuestSays() == "ready";
            Order(Press, caster.ToString(CultureInfo.InvariantCulture));
            yield return Within(8f, () => GuestSays() != "" && _setOff != "");
            string says = $"on the guest's screen {(GuestSays() == "" ? "not at all" : GuestSays())}, on the host's {(_setOff == "" ? "not at all" : _setOff)}{(_listensLate ? ", and nobody listened late" : "")}";
            if (ready && GuestSays() == ByPress && _setOff == ByPress && !_listensLate) Test.Pass(SecondPress(caster), says);
            else Test.Fail(SecondPress(caster), ready ? says : "nobody is ready");
            _pressesNow = false;
            yield return Wait(1f);
        }

        private IEnumerator StaysInHand(string id)
        {
            Order(HandArm, id);
            yield return Within(15f, () => GuestSays() == "ready" && IsFree(Wizard(0)));
            bool ready = GuestSays() == "ready";
            Order(Hand, id);
            yield return Within(5f, () => GuestSays() != "");
            string says = GuestSays();
            if (ready && says == Kept) Test.Pass(InHand(id), says);
            else Test.Fail(InHand(id), !ready ? "the guest is not ready" : says == "" ? "the guest saw no ball in the hand" : says);
            _holdsForTest = false;
            yield return Wait(1.5f); // until it is over
        }

        private IEnumerator HoldsAfterASwing(string swing, int caster)
        {
            string name = AfterSwing(swing, caster);
            Order(SwingArm, swing, caster.ToString(CultureInfo.InvariantCulture));
            yield return Within(15f, () => HostSays("ready") && GuestSays() == "ready");
            Order(SwingGo, swing, caster.ToString(CultureInfo.InvariantCulture));
            yield return Within(AfterChargedSwing.LimitSec, () => _afterSwing.IsOver && GuestSays() != "");
            yield return Wait(0.3f);
            string here = _afterSwing.IsOver ? _afterSwing.Text() : "", there = GuestSays();
            string wrong = caster == 0 ? AfterChargedSwing.Judge(here, there) : AfterChargedSwing.Judge(there, here);
            string detail = $"{AfterChargedSwing.HeldAfter(swing)} after {swing}: on the host's screen {(here == "" ? "not over" : here)}, on the guest's {(there == "" ? "not over" : there)} (s in the hand)";
            if (wrong == "") Test.Pass(name, detail);
            else Test.Fail(name, $"{wrong}; {detail}");
            yield return Wait(RestSec);
        }

        // Both screens.
        private void ObeySwing(string[] order, bool isNew, float now)
        {
            int caster = int.Parse(order[3], CultureInfo.InvariantCulture);
            var wizard = Wizard(caster);
            if (order[1] == SwingArm)
            {
                if (isNew)
                {
                    _go = _holdsForTest = false;
                    _afterSwing.Arm(order[2], caster);
                }
                _swings = true;
                if (!IsFree(wizard) || !_afterSwing.IsWorn(wizard)) return;
                wizard.cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            if (isNew) _afterSwing.Go();
            _afterSwing.Watch(wizard, now);
            if (_afterSwing.IsOver) Answer(order, _afterSwing.Text());
        }

        // Both screens. The one that plays the caster presses twice.
        private void ObeyPress(string[] order, bool isNew)
        {
            int caster = int.Parse(order[2], CultureInfo.InvariantCulture);
            var wizard = Wizard(caster);
            bool mine = Test.IsHostRole == (caster == 0);
            if (order[1] == PressArm)
            {
                if (isNew)
                {
                    _go = _holdsForTest = _pressesNow = false;
                    _setOff = "";
                    _presser = caster;
                    _listensLate = !mine;
                    if (mine) CaughtProof.Equip(Claymore);
                }
                if (!Has(wizard, Claymore) || !IsFree(wizard)) return;
                wizard.cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            if (isNew && mine)
            {
                _pressesNow = true;
                _claymoreAt = 0f;
                _handSince = Time.unscaledTime;
            }
            if (_setOff != "") Answer(order, _setOff + (_listensLate ? "-but-it-listened-in-time" : "")); // then this shows nothing
        }

        // The first press until the claymore flies, the second SecondPressSec after that.
        private InputState PollPresses()
        {
            float now = Time.unscaledTime;
            if (_claymoreAt == 0f && SceneThings.All<BoltClaymore>().Any(one => one.parentEntity == (Entity)Wizard(_presser))) _claymoreAt = now;
            bool holds = _claymoreAt == 0f ? now - _handSince < FirstPressLimitSec : now - _claymoreAt >= SecondPressSec && now - _claymoreAt < SecondPressSec + PressSec;
            var state = new InputState { AimVector = Vector2.up };
            if (holds && !_down) state.PressedButtons.Add(Skill);
            if (holds) state.HeldButtons.Add(Skill);
            else if (_down) state.ReleasedButtons.Add(Skill);
            _down = holds;
            return state;
        }

        // Both screens.
        private void ObeyHand(string[] order, bool isNew)
        {
            var wizard = Wizard(0);
            string id = order[2];
            if (order[1] == HandArm)
            {
                if (isNew)
                {
                    _go = _holdsForTest = false;
                    _inHand = null;
                    _handSays = "";
                    if (Test.IsHostRole) CaughtProof.Equip(id);
                }
                if (!Has(wizard, id) || !IsFree(wizard)) return;
                wizard.cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            if (Test.IsHostRole)
            {
                if (isNew)
                {
                    _holdsForTest = true;
                    _down = false;
                    _handSince = Time.unscaledTime;
                }
                return;
            }
            if (_handSays == "") WatchHand(wizard, Balls[id]);
            if (_handSays != "") Answer(order, _handSays);
        }

        // Guest: gives itself the host's word.
        private void WatchHand(Player wizard, Catcher by)
        {
            var held = wizard.fsm.currentState is Player.ProjectileHoldAttackState cast ? cast.currentProjectile : null;
            if (_inHand == null)
            {
                if (held == null) return;
                _inHand = held;
                _handSince = Time.time;
                _wordAt = 0f;
                return;
            }
            if (_wordAt == 0f)
            {
                if (Time.time - _handSince < WordAfterSec) return;
                Vector2 at = _inHand.transform.position;
                _wordAt = Time.time;
                _thing = AttackDice.SeedOf(_inHand);
                ArcanaMeets.Hear(new TargetCaught { Caster = 0, By = by, Target = Guest, X = at.x, Y = at.y, Thing = _thing });
                return;
            }
            bool met = _inHand == null || _inHand.flagForReset || (bool)HarmonyLib.AccessTools.Field(_inHand.GetType(), "targetHit").GetValue(_inHand);
            if (met) _handSays = Lost;
            else if (Time.time - _wordAt >= LooksAfterSec) _handSays = ReferenceEquals(held, _inHand) ? Kept : "let go too soon, so this shows nothing";
            // The word was made up, and the ball is still in the hand. Carried out as it was let go, the guest's went off there while the host's flew on to the wall, up to 28 units
            // away (held-casts 2026-12-29_04-33-05).
            if (_handSays != "") ArcanaMeets.Unsay(_thing);
        }

        private InputState PollSwing() => _afterSwing.Poll(Own, Own != null && IsFree(Own), Time.unscaledTime);

        private InputState PollHost()
        {
            if (_pressesNow) return PollPresses();
            if (_swings) return PollSwing();
            var state = new InputState { AimVector = _presses1 ? Vector2.right : Vector2.up };
            bool holds = _presses1 ? Time.unscaledTime - _handSince < PressSec : _holdsForTest && Time.unscaledTime - _handSince < HandSec;
            if (holds && !_down) state.PressedButtons.Add(Skill);
            if (holds) state.HeldButtons.Add(Skill);
            else if (_down) state.ReleasedButtons.Add(Skill);
            _down = holds;
            return state;
        }

        // Of the guest's "beats second second ...".
        private string[] Said() => GuestSays().Split(' ');
        private string Charges() => string.Join(",", _charges.Select(n => n.ToString(CultureInfo.InvariantCulture)).ToArray());
        private string VolleysOfEach() => string.Join(",", _volleysBefore.Select((before, i) => ((i + 1 < _volleysBefore.Count ? _volleysBefore[i + 1] : BallNeedles.Volleys[Guest]) - before).ToString(CultureInfo.InvariantCulture)).ToArray());
        private string Lasted() => string.Join(" ", _lasted.Select(sec => sec.ToString("F2", CultureInfo.InvariantCulture)).ToArray());

        private static bool Has(Player wizard, string id) => PlayerConfigSync.Is(wizard.assignedSkills[ArcanaSlot], new RunArcana { Id = id });

        // order: number, stage, arcana
        protected override void Obey(string[] order, bool isNew, float now)
        {
            var wizard = Wizard(Guest);
            if (wizard == null) return;
            foreach (int slot in new[] { 0, Guest })
                if (!Wizard(slot).health.deathProof.CurrentValue) Wizard(slot).health.deathProof.AddMod(_survive);
            if (order[1] == BesideArm || order[1] == Beside)
            {
                if (isNew) _swings = false;
                ObeyBeside(order, isNew);
                return;
            }
            if (isNew) _presses1 = false;
            if (order[1] == PressArm || order[1] == Press)
            {
                if (isNew) _swings = false;
                ObeyPress(order, isNew);
                return;
            }
            if (order[1] == SwingArm || order[1] == SwingGo)
            {
                if (isNew) _pressesNow = false;
                ObeySwing(order, isNew, now);
                return;
            }
            if (isNew) _swings = _pressesNow = false;
            if (order[1] == HandArm || order[1] == Hand)
            {
                ObeyHand(order, isNew);
                return;
            }
            if (isNew && order[1] == "arm")
            {
                _go = false;
                _casts = 0;
                _id = order[2];
                _last = order.Length > 3 && order[3] == Last;
                _lastDue = false;
                _lastGiven = 0;
                _lasted.Clear();
                _charges.Clear();
                _volleysBefore.Clear();
                _beatsBefore = BallNeedles.Total[Guest];
                if (!Test.IsHostRole) CaughtProof.Equip(_id);
            }
            Watch(wizard, now);
            if (IsFree(wizard)) wizard.cooldownManager.ResetCooldowns();
            // A cast charges at the pace that the one before has left, and a new arcana has none yet: its first ball was full at once, so no charge was left for that look
            // (held-casts 2026-12-30_12-02-13: 10, 9 and 9 charges).
            if (_last && IsFree(wizard) && Has(wizard, _id) && wizard.assignedSkills[ArcanaSlot] is Player.ProjectileChargeAttackState next) next.calcChargeTime = next.chargeTime;
            if (Test.IsHostRole && !_last && Turns == ChargedCasts && IsFree(wizard) && Has(wizard, _id))
            {
                // Each cast charges at the pace that the one before has left.
                if (wizard.assignedSkills[ArcanaSlot] is Player.ProjectileChargeAttackState charges) charges.calcChargeTime = SlowPace;
                SyncRecorder.StepApart("the ball is charged more slowly");
            }
            if (order[1] == "arm")
            {
                if (Has(wizard, _id) && IsFree(wizard)) Answer(order, "ready");
                return;
            }
            _go = true;
            // The beats only once all casts are over.
            if (_lasted.Count >= Turns && IsFree(wizard)) Answer(order, $"{(Turns == Casts ? (BallNeedles.Total[Guest] - _beatsBefore).ToString(CultureInfo.InvariantCulture) + "/" + VolleysOfEach() : Charges() + (_last ? "/" + _lastGiven : ""))} {Lasted()}");
        }

        private void Watch(Player wizard, float now)
        {
            var cast = wizard.fsm.currentState as Player.SkillState;
            if (cast == null || cast.skillID != _id) { _running = null; return; }
            if (_running == null)
            {
                _running = cast;
                _shot = _putOff = _heardBegin = _wrongKind = _putBack = false;
                _volleysBefore.Add(BallNeedles.Volleys[Guest]);
                _ball = null;
                _nova = null;
                _began = now;
            }
            if (!_shot && cast is Player.ProjectileHoldAttackState holds && holds.currentProjectile != null) _ball = holds.currentProjectile;
            if (!_shot && cast is Player.UseShockNova charging && charging.currentSN != null)
            {
                _nova = charging.currentSN;
                if (Test.IsHostRole && !_putOff)
                {
                    _putOff = true;
                    ChaosStopwatch.SetIntervalTime(charging.chargeStopwatchID, NovaPace);
                }
            }
            if (Test.IsHostRole && !_putOff && cast is Player.UseChaosBall ball && ball.fullyCharged)
            {
                _putOff = true;
                ChaosStopwatch.ReduceTimeRemaining(ball.postStopwatchID, -LateSec);
            }
            // The guest's own wizard is slow to raise its arm until the second press.
            if (!Test.IsHostRole && _id == Lightning && !_last)
            {
                bool slow = _presses < 2 && !cast.holdStarted;
                if (slow && !_armSlowed) SyncRecorder.ArmSlowed(Guest);
                _armSlowed = slow;
                wizard.anim.speed = slow ? SlowAnim : 1f;
            }
            if (_shot || !cast.skillExecuted) return;
            _shot = true;
            _lasted.Add(now - _began);
            if (Turns != Casts) _charges.Add(_nova != null ? _nova.currentCharge : _ball == null ? -1 : ChargeOf(_ball));
        }

        private InputState Poll()
        {
            if (_pressesNow) return PollPresses();
            if (_swings) return PollSwing();
            var state = new InputState { AimVector = Vector2.up };
            float now = Time.unscaledTime;
            if (_down)
            {
                if (now < _releaseAt) { state.HeldButtons.Add(Skill); return state; }
                _down = false;
                state.ReleasedButtons.Add(Skill);
                _lastDue = _last;
                bool again = _id == Lightning && !_last && _presses == 1;
                _pressAt = now + (again ? GapSec : RestSec);
                if (!again) _presses = 0;
                return state;
            }
            if (!_go || Own == null || now < _pressAt || _presses == 0 && (_casts >= Turns || !IsFree(Own))) return state;
            if (_presses == 1 && _id == Lightning && !_last && _casts % 2 == 0 && !_armUp && now < _pressAt + ArmWaitSec)
            {
                _armDue = true; // the press comes in the frame after it
                return state;
            }
            _armDue = _armUp = false;
            if (_presses++ == 0) _casts++;
            _down = true;
            _releaseAt = now + (_last ? NotFullSec : _id == Needles || Turns != Casts ? HoldSec + _casts * LaterSec : _presses == 1 ? TapSec : SecondSec);
            state.PressedButtons.Add(Skill);
            state.HeldButtons.Add(Skill);
            return state;
        }

        protected override void Judge(bool isHost) { }
    }
}
#endif

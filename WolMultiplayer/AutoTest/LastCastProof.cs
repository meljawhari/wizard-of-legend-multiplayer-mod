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
    // last-cast / last-cast-versus   a wizard dies in the middle of a cast, on a floor and in the arena
    //   spinner-that-never-was   the guest's wizard makes an air spinner and dies on the host before it has made one there (the host's copy moves at a twentieth of
    //                            the speed). On the guest the spinner goes out with the news. Without the fix (LateShots.cs, Ends: begin with "return;") it
    //                            goes round the dead wizard and strikes others: fails.
    //   spinner-of-the-last-moment   the host's wizard makes one and dies in the next frame. The guest's copy is the slow one and has not made it when the
    //                            news comes: it must be seen all the same. Without the same fix: fails.
    //   dart-that-never-was      as the first one with an air dart, the other shot that the game takes from a stunned wizard and leaves to a dead one. If HeldShots.Asks says "Dead" for
    //                            the two as well, both steps fail: "1,0,0". One throw can make two darts: all that were made must be gone.
    //   ball-after-a-stun, ball-after-a-death   the host's wizard is hit, or dies, in its Water Dash, and the guest's copy has ended that dash a moment before and let its ball fly: the ball
    //                            goes out. Without the fix (HeldShots.cs, LeftAtTheEnd: null) it flies on for the guest alone: "0,...".
    //   burst-after-a-stun       the same with an upgraded Fire Dash, which ends with a burst. Without the same fix: "0,...".
    //   arrows-after-a-stun      the arrows of the host's Multi Shot still hang in the air as it is hit, and a guest's have just shot off: they go out. Without the fix (HeldShots.cs:
    //                            leave out the row of MultiShotState) they fly on for the guest alone: "0,...".
    //   poison-ticks             the host's wizard is poisoned twice, the second time to death by the first tick. On the guest its own clock ticks late. The guest hears as many ticks as the
    //                            host. Without the fix (WizardHitSync.cs, PoisonBegins: begin with "return;", and no PlayAudioWithDistance in GuestReceive): the last one is silent.
    [Scenario("last-cast")]
    [Scenario("last-cast-versus")]
    internal sealed class LastCastProof : SweepSession, IAutoTestScenario
    {
        private const string Spin = "AirSpinBasic", Darts = "AirDartBasic", Scene = "IceBossLevel", VersusRoom = "PvP", TickSound = "PoisonEffect";
        private const int Basic = 0, Dash = 1, Spell = 2;
        private const float LimitSec = 30f, SettleSec = 1.5f, TapSec = 0.03f, Slow = 0.05f, PoisonSec = 5f;

        private static int _ticks;
        private string _mode = "", _arcana = Spin;
        private int _madeBefore, _backBefore;
        private float _releaseAt = -1f;
        private bool _pressed, _slowed, _begun, _holds, _saysHeld;
        private Player.SkillState? _cast; // of the host's wizard, on this screen
        private int _madeOfIt;
        private static LastCastProof? _running;

        public LastCastProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            _ticks = 0;
            _running = this;
            _dueSince = -1f;
            if (!test.IsHostRole) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(DoTEffect), "Update"), prefix: new HarmonyMethod(typeof(LastCastProof), nameof(TicksLate)));
            if (test.IsHostRole)
            {
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.BaseDashState), "Update"), prefix: new HarmonyMethod(typeof(LastCastProof), nameof(DashStays)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), "ConcludeSkill"), prefix: new HarmonyMethod(typeof(LastCastProof), nameof(CastStays)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(MultiShotArrow), "SpeedUp"), prefix: new HarmonyMethod(typeof(LastCastProof), nameof(ArrowStays)));
            }
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudioWithDistance"), prefix: new HarmonyMethod(typeof(LastCastProof), nameof(Heard)));
            InputCapture.SetScriptedProvider(Poll);
        }

        // Guest: the poison of the host's wizard ticks a little after the host's word. By itself its clock began as late as that word comes, and which was first was luck: without the repair the step
        // failed not once in two times (trial of PROOFSOFF3, 2026-12-29).
        private const float TickLateSec = 0.15f;
        private static float _dueSince = -1f;

        private static bool TicksLate(DoTEffect __instance, int ___damageStopwatchID, Entity ___parentEntity)
        {
            if (!(__instance is PoisonDotEffect) || !ReferenceEquals(___parentEntity, Wizard(0))) return true;
            if (ChaosStopwatch.GetRemainingTime(___damageStopwatchID) > 0f)
            {
                _dueSince = -1f;
                return true;
            }
            if (_dueSince < 0f) _dueSince = Time.time;
            if (Time.time - _dueSince < TickLateSec)
            {
                Diagnostics.SyncRecorder.StepApart("the poison of the host's wizard ticks late here");
                return false;
            }
            _dueSince = -1f;
            return true;
        }

        private static void Heard(string __0) { if (__0 == TickSound) _ticks++; }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            GuestClaims.BelieveAll = true; // the arcana was given to nobody
            yield return Load(Versus ? Arena.Scene : Scene);

            yield return Only("spinner-that-never-was", SpinnerThatNeverWas);
            yield return Only("spinner-of-the-last-moment", SpinnerOfTheLastMoment);
            yield return Only("poison-ticks", PoisonTicks);
            yield return Only("dart-that-never-was", DartThatNeverWas);
            yield return Only("arrows-after-a-stun", () => Late("arrows-after-a-stun", typeof(Player.MultiShotState), Arrows, false));
            yield return Only("burst-after-a-stun", () => Late("burst-after-a-stun", typeof(Player.FireDashState), 1, false));
            yield return Only("ball-after-a-stun", () => Late("ball-after-a-stun", typeof(Player.WaterDash), 1, false));
            yield return Only("ball-after-a-death", () => Late("ball-after-a-death", typeof(Player.WaterDash), 1, true));
        }

        public override Func<IEnumerable<string>> StepNames => () => new[]
        {
            "spinner-that-never-was",
            "spinner-of-the-last-moment",
            "poison-ticks",
            "dart-that-never-was",
            "arrows-after-a-stun",
            "burst-after-a-stun",
            "ball-after-a-stun",
            "ball-after-a-death",
        };

        private IEnumerator SpinnerThatNeverWas()
        {
            if (Versus && _fallen[Guest] > 0) yield return NewMatch();
            // The guest's wizard, slow on the host.
            yield return Ready(Guest);
            Order("guest-casts");
            yield return GuestMadeOne("the-guest-made-one");
            int here = LateShots.ThingsMade[Guest] - _madeBefore;
            Fell(Guest);
            yield return Wait(SettleSec);
            yield return Count(Guest);
            Check("spinner-that-never-was", here == 0 && GuestSays() == "1,1,0", $"{here} on the host, guest {GuestSays()} (made, taken back, still there)");
            yield return Rise(Guest);
        }

        private IEnumerator SpinnerOfTheLastMoment()
        {
            if (Versus && _fallen[0] > 0) yield return NewMatch();
            // The host's own, slow on the guest.
            yield return Ready(0);
            Order("host-casts");
            yield return Until("the-host-made-one", LimitSec, () => LateShots.ThingsMade[0] > _madeBefore);
            Fell(0);
            yield return Wait(SettleSec);
            int here = LateShots.ThingsMade[0] - _madeBefore;
            yield return Count(0);
            Check("spinner-of-the-last-moment", here == 1 && GuestSays().StartsWith("1,0,", StringComparison.Ordinal), $"{here} on the host, guest {GuestSays()} (made, taken back, still there)");
            yield return Rise(0);
        }

        // A second win ends the match, and there is no bell after that (2026-12-30_00-41-24; ball-after-a-death played five times, 2027-01-01_21-14-43): a new match, begun as players do.
        private IEnumerator NewMatch()
        {
            _fallen[0] = _fallen[1] = 0;
            _rang = false;
            yield return Load(VersusRoom);
            yield return Load(Arena.Scene);
        }

        private IEnumerator PoisonTicks()
        {
            if (Versus) yield return NewMatch(); // each has fallen once in the whole test
            yield return Ready(0);
            int before = _ticks;
            Poison(0, Wizard(0).health.CurrentHealthValue);
            yield return Wait(PoisonSec);
            int first = _ticks - before;
            Poison(0, 3);
            yield return Until("poisoned-to-death", LimitSec, () => Wizard(0).fsm.currentStateName == "Dead");
            yield return Wait(SettleSec);
            int all = _ticks - before;
            Order("ticks");
            yield return Within(LimitSec, () => GuestSays() != "");
            Check("poison-ticks", first > 0 && all > first && GuestSays() == all.ToString(), $"{first} ticks and {all - first} that killed on the host, {GuestSays()} on the guest");
            yield return Rise(0);
        }

        private IEnumerator DartThatNeverWas()
        {
            if (Versus && _fallen[Guest] > 0) yield return NewMatch();
            yield return Ready(Guest, "arm-darts");
            Order("guest-casts");
            yield return GuestMadeOne("the-guest-made-a-dart");
            int here = LateShots.ThingsMade[Guest] - _madeBefore;
            Fell(Guest);
            yield return Wait(SettleSec);
            yield return Count(Guest);
            Check("dart-that-never-was", here == 0 && AllWentOut(GuestSays()), $"{here} on the host, guest {GuestSays()} (made, taken back, still there)");
            yield return Rise(Guest);
        }

        private IEnumerator Late(string name, Type state, int expected, bool dies)
        {
            if (Versus && dies && _fallen[0] > 0) yield return NewMatch();
            if (Versus && !_rang) yield return Bell(); // after a stun the same round goes on
            _rang = true;
            // It has to die over a pit: there it falls before it lies dead, and the guest hears of the fall first. Played alone the dash went down, where the floor is, and the step showed
            // nothing of DiedFirst (2027-01-01_19-15-25). In co-op there is one beside the entrance. The arena has none there, so the step lays one on both screens.
            _overPit = dies;
            _fell = false;
            _way = Vector2.right;
            if (dies && !Versus) HostPlaces.Put(Wizard(0), BesidePit);
            if (dies && Versus)
            {
                Vector2 from = Wizard(0).transform.position;
                if (!FindWay(from)) Test.Fail(name, $"no room for a dash and its ball from {from}: nothing was tested");
                Order("lay-pit", string.Format(CultureInfo.InvariantCulture, "{0} {1} {2} {3}", from.x, from.y, _way.x, _way.y));
                yield return Until("the-pit-is-there", LimitSec, () => GuestSays() == "laid" && HostSays("laid"));
            }
            yield return CutLate(name, state, expected, () => { if (dies) Fell(0); else Blow(Wizard(0)); });
            if (dies && !_fell) Test.Fail(name, "the host's wizard did not die over the pit: nothing was tested");
            _overPit = false;
            if (dies && Versus)
            {
                Order("clear-pit");
                yield return Until("the-pit-is-gone", LimitSec, () => GuestSays() == "clear" && HostSays("clear"));
            }
            if (dies) yield return Rise(0);
        }

        // Room for the dash, and behind it for a ball that flies on; the other wizard is not on that way.
        private bool FindWay(Vector2 from)
        {
            const float Room = 9f, Wide = 0.6f, Apart = 1.5f;
            foreach (var way in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down })
            {
                if (Physics2D.CircleCast(from + PitReturn.ToFeet, Wide, way, Room, ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit).collider != null) continue;
                Vector2 other = (Vector2)Wizard(Guest).transform.position - from;
                float along = Vector2.Dot(other, way);
                if (along > -Apart && along < Room + Apart && (other - along * way).magnitude < Apart) continue;
                _way = way;
                return true;
            }
            return false;
        }

        // On both screens, as solid as the game's: where a Water Dash ends.
        private void LayPit(string where)
        {
            const float DashEnds = 5.06f, Long = 3f, Across = 4f;
            float[] at = where.Split(' ').Select(n => float.Parse(n, CultureInfo.InvariantCulture)).ToArray();
            var way = new Vector2(at[2], at[3]);
            _pit = new GameObject("LastCastPit") { layer = LayerMask.NameToLayer("Pit") };
            _pit.transform.position = new Vector2(at[0], at[1]) + PitReturn.ToFeet + DashEnds * way;
            _pit.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg);
            var box = _pit.AddComponent<BoxCollider2D>();
            box.isTrigger = true;
            box.size = new Vector2(Long, Across);
        }

        private IEnumerator GuestMadeOne(string name)
        {
            yield return Until(name, LimitSec, () => GuestSays() == "made" || LateShots.ThingsMade[Guest] > _madeBefore);
        }

        private const int Arrows = 7;

        // One throw makes a dart, and one more for each step of the combo, 0.03 s apart (2026-12-30_00-38-06: two). How many there were before the news came is chance.
        private static bool AllWentOut(string said)
        {
            string[] n = said.Split(',');
            return n.Length == 3 && int.TryParse(n[0], out int made) && made > 0 && n[1] == n[0] && n[2] == "0";
        }

        // The host's wizard stays in its cast until the guest's copy is further on: out of the dash, or its arrows have shot off.
        private IEnumerator CutLate(string name, Type state, int expected, Action cut)
        {
            yield return Until("free-for-" + name, LimitSec, () => IsFree(Wizard(0)));
            Order("arm-cast", state.Name);
            yield return Until("both-can-" + name, LimitSec, () => GuestSays() == "ready" && HostSays("ready"));
            Order("host-cuts", state.Name);
            bool isAhead = false;
            yield return Within(LimitSec, () => isAhead = GuestSays() == "ahead");
            bool casts = Wizard(0).fsm.currentState.GetType() == state;
            if (casts) cut();
            float until = Time.unscaledTime + SettleSec;
            // Only over a pit: a Within says that its moment has to come, and after a stun nobody falls (2027-01-01_21-12-31).
            if (_overPit) yield return Within(SettleSec, () => _fell |= Wizard(0).fsm.currentStateName == "Fall");
            yield return Wait(Mathf.Max(0f, until - Time.unscaledTime));
            Order("count-late", state.Name);
            yield return Within(LimitSec, () => GuestSays() != "");
            // More than one ball taken back: the same one twice (2026-12-30_06-49-01). That it goes with its splash, and the arrows with their puff, the comparison of the screens sees.
            Check(name, isAhead && casts && GuestSays() == $"{expected},0", $"the guest's copy was ahead: {isAhead}, the host's wizard was still in it: {casts}, guest {GuestSays()} (taken back, still there)");
        }

        private static void Blow(Player wizard)
        {
            var by = Wizard(Guest);
            wizard.health.invulnerable = false;
            int through = 1 + 2 * wizard.health.CurrentShieldValue; // a Water Dash has a shield, and a blow that it takes ends nothing
            wizard.health.TakeDamage(new AttackInfo { entity = by, skillID = "LastCast", damage = through, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = by.transform.position }, by);
        }

        private static bool DashStays(Player.BaseDashState __instance) => !Stays(__instance);
        private static bool CastStays(Player.SkillState __instance) => !Stays(__instance);
        private static bool ArrowStays() => !Stays(_running?._cast as Player.MultiShotState);

        private static bool Stays(Player.SkillState? cast)
        {
            var test = _running;
            if (test == null || cast == null || !test._holds || !ReferenceEquals(cast, test._cast)) return false;
            if (!test._saysHeld) Diagnostics.SyncRecorder.CastSlowed(0, test._saysHeld = true);
            return true;
        }

        private IEnumerator Ready(int slot, string arm = "arm")
        {
            if (Versus) yield return Bell();
            Order(arm, slot.ToString());
            yield return Until("both-have-it", LimitSec, () => GuestSays() == "ready" && HostSays("ready"));
        }

        private object Count(int slot)
        {
            Order("count", slot.ToString());
            return Within(LimitSec, () => GuestSays() != "");
        }

        private static void Poison(int slot, int health)
        {
            var by = Wizard(Guest);
            var wizard = Wizard(slot);
            wizard.health.invulnerable = false;
            wizard.health.CurrentHealthValue = health;
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillCategory = by.skillCategory, skillID = "Test", damage = 1, attackerPosition = by.transform.position,
                elementType = ElementType.Earth, poisonChance = 1e6f, poisonLevel = 1
            }, by, true);
        }

        private static void Fell(int slot)
        {
            var wizard = Wizard(slot);
            wizard.anim.speed = 1f;
            wizard.health.CurrentHealthValue = 0;
            wizard.fsm.ChangeState("Dead");
        }

        private static readonly Vector2 BesidePit = new Vector2(0f, 1f); // a dash to the right ends at 5.1, 1: there is no floor
        private bool _overPit, _fell;
        private Vector2 _way;
        private GameObject? _pit;
        private readonly int[] _fallen = new int[2]; // versus: since the match began
        private bool _rang; // versus: the round that runs has been waited for

        private IEnumerator Rise(int slot)
        {
            _rang = false;
            _fallen[slot]++;
            Order("rest", slot.ToString());
            if (Versus) yield break; // the next round
            MomentHooks.Rise(Wizard(slot));
            yield return Until("it-stands", LimitSec, () => GuestSays() == "stands" && !Wizard(slot).IsDead);
        }

        private void Check(string name, bool good, string what)
        {
            if (good) Test.Pass(name, what);
            else Test.Fail(name, what);
        }

        // Both copies, every frame.
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (GameController.playerScripts == null || Wizard(0) == null || Wizard(Guest) == null) return;
            _mode = order[1];
            int slot = int.TryParse(order[2], out int said) ? said : 0;
            switch (_mode)
            {
                case "arm":
                case "arm-darts":
                    _arcana = _mode == "arm" ? Spin : Darts;
                    var held = Wizard(slot).assignedSkills[Basic];
                    if (held == null || held.skillID != _arcana)
                    {
                        if (IsFree(Wizard(slot))) Wizard(slot).AssignSkillSlot(Basic, _arcana, false, false);
                        return;
                    }
                    if (!IsFree(Wizard(slot))) return;
                    _madeBefore = LateShots.ThingsMade[slot];
                    _backBefore = LateShots.TakenBack[slot];
                    if (isNew) _ticks = 0;
                    _pressed = false;
                    Answer(order, "ready");
                    break;
                case "arm-cast":
                    _holds = false;
                    _cast = Wizard(0).skillsDict.Values.OfType<Player.SkillState>().FirstOrDefault(one => one.GetType().Name == order[2]);
                    if (_cast == null || !IsFree(Wizard(0))) return;
                    if (!ReferenceEquals(Wizard(0).assignedSkills[ButtonOfIt], _cast))
                    {
                        Wizard(0).AssignSkillSlot(ButtonOfIt, _cast.skillID, false, false);
                        return;
                    }
                    if (_cast is Player.FireDashState && !_cast.IsEmpowered)
                    {
                        _cast.SetEmpowered(true, EmpowerStatMods.DefaultEmpowerMod);
                        return;
                    }
                    Wizard(0).cooldownManager.ResetCooldowns();
                    _backBefore = BackOfIt;
                    _madeOfIt = RefusedThings.Made[0];
                    _pressed = _begun = false;
                    Answer(order, "ready");
                    break;
                case "lay-pit":
                    if (isNew) LayPit(order[2]);
                    Answer(order, "laid");
                    break;
                case "clear-pit":
                    if (isNew && _pit != null) UnityEngine.Object.Destroy(_pit);
                    Answer(order, "clear");
                    break;
                case "host-cuts":
                    if (isNew && Test.IsHostRole) _holds = true;
                    bool runs = ReferenceEquals(Wizard(0).fsm.currentState, _cast);
                    if (!Test.IsHostRole && _begun && IsAhead(runs)) Answer(order, "ahead");
                    _begun |= runs;
                    break;
                case "count-late":
                    if (_saysHeld) Diagnostics.SyncRecorder.CastSlowed(0, _saysHeld = false);
                    _holds = false;
                    if (!Test.IsHostRole) Answer(order, $"{BackOfIt - _backBefore},{StillThere()}");
                    break;
                case "guest-casts":
                    if (Test.IsHostRole) SlowDown(Guest);
                    else if (LateShots.ThingsMade[Guest] > _madeBefore) Answer(order, "made");
                    break;
                case "host-casts":
                    if (!Test.IsHostRole) SlowDown(0);
                    break;
                case "count":
                    Faster(slot);
                    if (!Test.IsHostRole)
                        Answer(order, $"{LateShots.ThingsMade[slot] - _madeBefore},{LateShots.TakenBack[slot] - _backBefore},{SceneThings.All<AirSpinner>().Length + SceneThings.All<AirDart>().Length}");
                    break;
                case "ticks": if (!Test.IsHostRole) Answer(order, _ticks.ToString()); break;
                case "rest": if (!Test.IsHostRole && !Wizard(slot).IsDead) Answer(order, "stands"); break;
            }
        }

        private int ButtonOfIt => _cast is Player.BaseDashState ? Dash : Spell;

        // Arrows are shots (LateShots), what a dash leaves is not.
        private int BackOfIt => _cast is Player.MultiShotState ? LateShots.TakenBack[0] : RefusedThings.TakenBack[0];

        private static readonly AccessTools.FieldRef<MultiShotArrow, bool> ShotOff = AccessTools.FieldRefAccess<MultiShotArrow, bool>("isReleased");

        private bool IsAhead(bool runs) =>
            _cast is Player.MultiShotState ? SceneThings.All<MultiShotArrow>().Count(one => ShotOff(one)) >= Arrows
            : !runs && (_cast is Player.FireDashState ? RefusedThings.Made[0] - _madeOfIt > 1 /* the wall is the first */ : StillThere() > 0);

        private int StillThere() =>
            _cast is Player.MultiShotState ? SceneThings.All<MultiShotArrow>().Length
            : _cast is Player.FireDashState ? SceneThings.All<FlameBurst>().Count(one => one.gameObject.activeInHierarchy)
            : SceneThings.All<WaterBallProjectile>().Count(one => one.gameObject.activeInHierarchy);

        private void SlowDown(int slot)
        {
            bool casts = Wizard(slot).fsm.currentState is Player.AirSpinBasic || Wizard(slot).fsm.currentState is Player.AirDartBasic;
            if (!casts) { Faster(slot); return; }
            Wizard(slot).anim.speed = Slow;
            _slowed = true;
        }

        private void Faster(int slot)
        {
            if (_slowed) Wizard(slot).anim.speed = 1f;
            _slowed = false;
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.up };
            string button = InputCapture.GameplayActions[_mode == "host-cuts" ? ButtonOfIt : Basic];
            float now = Time.unscaledTime;
            if (_releaseAt >= 0f)
            {
                bool held = now < _releaseAt;
                (held ? state.HeldButtons : state.ReleasedButtons).Add(button);
                if (!held) _releaseAt = -1f;
            }
            else if ((_mode == (Test.IsHostRole ? "host-casts" : "guest-casts") || Test.IsHostRole && _mode == "host-cuts") && !_pressed && GameController.playerScripts != null && Own != null && IsFree(Own))
            {
                _pressed = true;
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
                if (_overPit) state.MoveVector = _way;
                _releaseAt = now + TapSec;
            }
            return state;
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif

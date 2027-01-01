#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // stopped-ball(-versus)   A ball of the basic chaos arcana that has shrunk goes off again, or ends at a wall. The guest's screen takes a wall for room and room for a wall all the time.
    //   ends-<caster>       thrown at a wall one unit away: it went off on neither screen. The wall is always the test's own (TestWall)
    //   goes-off-<caster>   thrown the other way: it went off on both
    // Each three times, and in each the guest's screen has to have been wrong, or nothing was tested. The balls themselves are looked at, in every frame.
    //   late-*              the same two, and the guest reads the host's word only 0.4 s after its ball has stopped, when that has shrunk for 0.05 s: one that would end here waits for it,
    //                       and one that has gone off here is ended
    //   met-<caster>        thrown the other way too, and on the host's screen alone another shot ends it while it stands and shrinks: it went off on neither. No screen is wrong about walls here
    // Without the fix: in PropSync.cs, IsHeld without "RoomForStroke.StandsStill(ball)": met-* fail, the guest's goes off before the word is read.
    // Without the fix (each screen asking for its own ball): in RoomForStroke.cs let MayAsk begin with "return true;", HasRoom with "return RoomHere(shot);" and Hear with "return;".
    // Expected then: the eight others fail.
    [Scenario("stopped-ball")]
    [Scenario("stopped-ball-versus")]
    internal sealed class StoppedBallProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel", Basic = "UseChaosBasic", Ready = "ready", Gone = "gone", Saw = "saw ";
        private const int Casts = 3, BasicSlot = 0;
        private const float LimitSec = 20f, AfterSec = 1.6f, TapSec = 0.1f; // a ball is over 0.8 s after it was thrown
        private const float ToTheWall = 1f, GroundBehind = 1f, RoomBehind = 3f, NearEnough = 0.3f, GoneSec = 5f;
        // A throw carries the ball up to 2.4 units, through the wall, and it looks 0.4 units around itself. Behind a wall of 1 unit a guest's ball stood in the free: its screen, which lies,
        // saw a wall and waited for the word, as it should, and nothing was tested (stopped-ball 2026-12-30_13-28-11, late-ends-host). The arena's own wall was behind the ball every time
        // (stopped-ball-versus 2026-12-30_13-31-50). A ball that still stands beyond says so.
        private const float Thick = 1.5f;
        private const string Beyond = " beyond the wall at ";

        private static readonly AccessTools.FieldRef<ChaosBasic, bool> Shrunk = AccessTools.FieldRefAccess<ChaosBasic, bool>("shrinkCompleted"), HasStopped = AccessTools.FieldRefAccess<ChaosBasic, bool>("moveStopped");
        private static readonly AccessTools.FieldRef<ChaosBasic, float> LooksAround = AccessTools.FieldRefAccess<ChaosBasic, float>("shrinkAtkRadius");
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("StoppedBall", true, 0);
        private readonly HashSet<int> _old = new HashSet<int>(), _seen = new HashSet<int>(), _off = new HashSet<int>();
        private BossRoomEventHandler? _room;
        private int _caster = -1, _correctedBefore;
        private bool _go, _pressed, _down, _atWall;
        private float _releaseAt, _thrownAt = -1f;

        public StoppedBallProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            GuestClaims.BelieveAll = true;
            RoomForStroke.Lies = !test.IsHostRole;
            _running = this;
            var h = F4Patches.Harmony;
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosBasic), "FixedUpdate"), prefix: new HarmonyMethod(typeof(StoppedBallProof), nameof(Steps)) { priority = Priority.First });
            if (!test.IsHostRole) h.Patch(AccessTools.DeclaredMethod(typeof(RoomForStroke), "Hear"), prefix: new HarmonyMethod(typeof(StoppedBallProof), nameof(ComesLate)));
            InputCapture.SetScriptedProvider(Poll);
        }

        private const float ReadAfter = 0.4f; // of the physics' own time; a ball asks 0.35 s after it stopped
        private static StoppedBallProof? _running;
        private readonly Dictionary<int, float> _stoppedAt = new Dictionary<int, float>();
        private readonly List<Rebound> _words = new List<Rebound>(); // those that came, not read yet
        private const string EndedLate = "a chaos ball goes off on this screen and is ended at the host's late word";
        private const string Met = "met", MetHere = "another shot ends the chaos ball on this screen only";
        private const float MetAfter = 0.05f; // of the 0.35 s in which it shrinks: the word is on the guest long before the end of them
        private bool _late, _reads, _meets, _hasMet;
        private int _readLate;
        private string _beyond = ""; // where a ball stands that was thrown at the wall and does not reach it any more

        // Before each step of a ball: what happens between two pictures counts too.
        private static void Steps(ChaosBasic __instance)
        {
            if (_running is not { } test || !test._go) return;
            int number = __instance.GetInstanceID();
            if (test._old.Contains(number)) return;
            test.LookAt(__instance);
            if (!HasStopped(__instance)) return;
            if (!test._stoppedAt.ContainsKey(number))
            {
                test._stoppedAt[number] = Time.time;
                var at = __instance.transform.position;
                if (test._atWall && Globals.CheckCircle(at, LooksAround(__instance), ChaosCollisions.layerUpperWall)) test._beyond = $"{Beyond}({at.x:F2}, {at.y:F2})";
            }
            if (test._meets && NetManager.IsHost && !test._hasMet && Time.time - test._stoppedAt[number] >= MetAfter)
            {
                test._hasMet = true;
                Diagnostics.SyncRecorder.StepApart(MetHere);
                ShotsMeetProof.Meet(__instance, false);
            }
            if (test._words.Count == 0 || Time.time - test._stoppedAt[number] < ReadAfter) return;
            int id = AttackDice.SeedOf(__instance);
            for (int i = test._words.Count - 1; i >= 0; i--)
            {
                if (test._words[i].Flight != id) continue;
                var word = test._words[i];
                test._words.RemoveAt(i);
                test._reads = true;
                test._readLate++;
                try { RoomForStroke.Hear(word); }
                finally { test._reads = false; }
            }
        }

        private static bool ComesLate(Rebound word)
        {
            if (_running is not { _late: true, _reads: false } test) return true;
            test._words.Add(word);
            return false;
        }

        private static string NameOfStep(bool atWall, int caster, bool late, bool meets = false) => meets ? "met-" + NameOf(caster) : (late ? "late-" : "") + (atWall ? "ends-" : "goes-off-") + NameOf(caster);

        public override Func<IEnumerable<string>> StepNames => () => new[] { false, true }.SelectMany(late => new[] { true, false }.SelectMany(atWall => new[] { Guest, 0 }.Select(caster => NameOfStep(atWall, caster, late))))
            .Concat(new[] { Guest, 0 }.Select(caster => NameOfStep(false, caster, false, true)));

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : RoomScene);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            else yield return Until("wizards-free", 30f, () => Party().All(slot => IsFree(Wizard(slot))));
            foreach (bool late in new[] { false, true })
                foreach (bool atWall in new[] { true, false })
                    foreach (int caster in new[] { Guest, 0 })
                        yield return Only(NameOfStep(atWall, caster, late), () => Step(atWall, caster, late));
            foreach (int caster in new[] { Guest, 0 }) yield return Only(NameOfStep(false, caster, false, true), () => Step(false, caster, false, true));
        }

        private IEnumerator Step(bool atWall, int caster, bool late, bool meets = false)
        {
            string name = NameOfStep(atWall, caster, late, meets), last = "";
            var home = (Vector2)Wizard(caster).transform.position;
            var place = TestWall.Find(home, ToTheWall, GroundBehind, out bool isTheRooms, RoomBehind);
            Test.Note("place", $"{name}: in {SceneManager.GetActiveScene().name}, from {home}, at {place}, the room's own wall: {isTheRooms}");
            if (place == null)
            {
                Test.Fail(name, $"no firm ground with room for a wall around {home}: {TestWall.InTheWay}");
                yield break;
            }
            // Pits do not matter to a ball, walls do: thrown the other way it stops and must have room there.
            var behind = Physics2D.Raycast(place.Value, Vector2.left, RoomBehind, ChaosCollisions.layerUpperWall);
            if (behind.collider != null)
            {
                Test.Fail(name, $"nothing was tested: {behind.collider.name} stands {behind.distance:F1} units behind {place.Value}. Look at the step first, not at the mod");
                yield break;
            }
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            string where = place.Value.x.ToString("F2", invariant) + ";" + place.Value.y.ToString("F2", invariant) + (isTheRooms ? ";0" : ";1") + (late ? ";late" : meets ? ";" + Met : ";");
            var wrong = new List<string>();
            int good = 0;
            int idle = 0; // casts in which nothing was tested: they are played again
            for (int cast = 1; cast <= Casts + idle; cast++)
            {
                HostPlaces.Put(Wizard(caster), place.Value);
                Order("arm", caster.ToString(), atWall ? "wall" : "room", cast.ToString(), where);
                yield return Within(LimitSec, () => HostSays(Ready) && GuestSays() == Ready);
                Order("go", caster.ToString(), atWall ? "wall" : "room", cast.ToString(), where);
                string expected = Saw + (atWall || meets ? "1 off 0" : "1 off 1");
                string guests = (late ? Saw + "1 off 1" : expected) + (meets ? " wrong 0" : " wrong 1") + (late ? " late 1" : " late 0"); // late: it has gone off before the word came
                yield return Within(LimitSec, () => _mine != "" && GuestSays().StartsWith(Saw, StringComparison.Ordinal));
                last = $"host '{_mine}', guest '{GuestSays()}'";
                bool flew = _mine.StartsWith(Saw + "1 ", StringComparison.Ordinal) && GuestSays().StartsWith(Saw + "1 ", StringComparison.Ordinal) && (!late || GuestSays().Contains(" late 1"));
                bool isBeyond = _mine.Contains(Beyond) || GuestSays().Contains(Beyond);
                if (isBeyond) Test.Note("beyond", $"{name} cast {cast}: nothing was tested, a ball found no wall where it stood: {last}");
                if ((!flew || isBeyond) && idle < Casts)
                {
                    idle++;
                    continue;
                }
                // "saw 1 off 0 wrong 1 late 0"
                if (_mine != expected + " wrong 0 late 0" || GuestSays() != guests) wrong.Add($"cast {cast}: {(isBeyond ? "nothing was tested: a ball stood beyond the wall. Look at the step first, not at the mod. " : flew ? "" : "nothing was tested: no ball flew on both screens, or no word came late. Look at the step first, not at the mod. ")}{last}");
                else good++;
            }
            Order("rest", caster.ToString(), atWall ? "wall" : "room", "0", where);
            yield return Within(GoneSec, () => GuestSays() == Gone);
            bool isGone = GuestSays() == Gone;
            if (!isGone) wrong.Add("the test's wall was not taken away on the guest's screen");
            HostPlaces.Put(Wizard(caster), home);
            last += isTheRooms ? "; the room's wall" : "; a wall of the test's own";
            if (good == Casts && isGone) Test.Pass(name, $"{Casts} balls, the last: {last}");
            else Test.Fail(name, string.Join("; ", wrong.ToArray()));
        }

        private string _mine = "";

        public new void Tick(float now)
        {
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.All<BossRoomEventHandler>().FirstOrDefault();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        private void LookAt(ChaosBasic ball)
        {
            int number = ball.GetInstanceID();
            _seen.Add(number);
            if (Shrunk(ball) && !ball.goThroughWalls) _off.Add(number); // so it flies the second time only
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (order.Length < 7 || Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            _caster = int.Parse(order[2]);
            _atWall = order[3] == "wall";
            if (order[1] == "rest")
            {
                if (isNew) TestWall.Remove();
                if (_late) Diagnostics.SyncRecorder.StepOver(EndedLate);
                _go = _late = false;
                Answer(order, Gone);
                return;
            }
            string[] at = order[5].Split(';');
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            var place = new Vector2(float.Parse(at[0], invariant), float.Parse(at[1], invariant));
            var wizard = Wizard(_caster);
            var wanted = new RunArcana { Id = Basic };
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    _go = _pressed = false;
                    if (_late) Diagnostics.SyncRecorder.StepOver(EndedLate);
                    _late = false;
                    if (at[2] == "1") TestWall.Put(place.x + ToTheWall, place.y, Thick);
                    else TestWall.Remove();
                    _mine = "";
                    if (wizard == Own && !PlayerConfigSync.Is(wizard.assignedSkills[BasicSlot], wanted)) Equip(wanted);
                }
                if (Vector2.Distance(wizard.transform.position, place) > NearEnough || Mathf.Abs(TestWall.Ahead(wizard.transform.position, 10f) - ToTheWall) > NearEnough) return;
                if (PlayerConfigSync.Is(wizard.assignedSkills[BasicSlot], wanted) && IsFree(Wizard(0)) && IsFree(Wizard(Guest)) && !SceneThings.All<ChaosBasic>().Any()) Answer(order, Ready);
                return;
            }
            if (isNew)
            {
                _go = true;
                _meets = at[3] == Met;
                _hasMet = false;
                RoomForStroke.Lies = !Test.IsHostRole && !_meets;
                _thrownAt = -1f;
                _old.Clear();
                _seen.Clear();
                _off.Clear();
                _stoppedAt.Clear();
                _words.Clear();
                _late = !Test.IsHostRole && at[3] == "late";
                _readLate = 0;
                _beyond = "";
                foreach (var ball in SceneThings.All<ChaosBasic>()) _old.Add(ball.GetInstanceID());
                _correctedBefore = RoomForStroke.Corrected[_caster];
            }
            // Its strike is not named: it is over before anybody is near.
            if (_late && _atWall) Diagnostics.SyncRecorder.StepApart(EndedLate, "cos/ChaosBurst,cos/DashAirBurst,snd/ChaosBall", "");
            if (_thrownAt < 0f && _seen.Count > 0) _thrownAt = now;
            if (_thrownAt < 0f || now - _thrownAt < AfterSec || _mine != "") return;
            _mine = $"{Saw}{_seen.Count} off {_off.Count} wrong {RoomForStroke.Corrected[_caster] - _correctedBefore} late {_readLate}{_beyond}";
            Answer(order, _mine);
        }

        private static void Equip(RunArcana wanted)
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, BasicSlot, wanted);
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private InputState Poll()
        {
            float now = Time.unscaledTime;
            var state = new InputState { AimVector = _atWall ? Vector3.right : Vector3.left };
            string button = InputCapture.GameplayActions[BasicSlot];
            if (_down)
            {
                _down = now < _releaseAt;
                (_down ? state.HeldButtons : state.ReleasedButtons).Add(button);
                return state;
            }
            if (!_go || _pressed || _caster != InputCapture.LocalSlot || Own == null || !IsFree(Own)) return state;
            _pressed = _down = true;
            _releaseAt = now + TapSec;
            state.PressedButtons.Add(button);
            state.HeldButtons.Add(button);
            return state;
        }

        protected override void Judge(bool isHost)
        {
            RoomForStroke.Lies = false;
            _running = null;
            TestWall.Remove();
        }
    }
}
#endif

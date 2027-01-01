#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // boss-speech   a boss with its speeches, which every other scenario switches off (by-hand has the first ones too)
    //   waiting-told      the guest is through first: after a second it reads that it waits for the host, not before
    //   waiting-gone      the line goes when the host is through, and the fight begins for both
    //   speech-ends-with-session  the session ends while the guest waits: the speech it has read does not open again
    // boss-speech-behind   the same first speech, then the guest's screen is held back. So the screens differ for seconds, and
    //                      they are not compared; the invariants hold all the same
    //   last-words-end    the host is through with the last words and its boss is gone, and the guest hears of both in one frame,
    //                     as after a long frame: its dialog closes at once, not only when the room is cleared after 3 s
    //   behind-sees-intro the guest's screen is seconds behind: nobody has crossed the strip there when the host's first speech is
    //                     over. It sees the intro, and is not taken for one that joined late. Once the host's boss fights, the
    //                     intro is cut short, and its wizard is free within BossForms.MostLateSec and a few frames
    // boss-speech-last   the last boss: each of his three intros stands still on the guest until the host's boss fights
    //   cut-1, -2, -3     as in behind-sees-intro
    // boss-speech-joiner  the guest loses its connection, and comes back while the host's boss speaks and nobody reads:
    //   joiner-held       its wizard stands still, as the host's copy of it does, and does not walk about to be pulled back
    //   joiner-fights     once the host has read, it is free and in the fight
    // boss-speech-behind and -last: whole-fight-*  after a cut nothing is missing and nothing is there twice: strip, wall, boss, his bar and form, arena, camera,
    //                      music as on the host
    //   one-leads         the game's own coroutine wants to go on in every frame of a cut, as it may when its wait ends just then, and must not
    // Every scenario: whole-intro  an intro that the guest saw in time is not cut
    //
    // Without the fixes: BossFightJoin.cs, no ShowLine: waiting-told fails, and speech-ends-with-session too, as the guest leaves
    // when it reads the line. HideLine leaves the text: waiting-gone fails. BossDuelPatch.cs, OnOrder without Hear: last-words-end fails.
    // BossForms.MissedTheIntro always true: behind-sees-intro fails.
    // BossForms.IntroIsLate always false: behind-sees-intro and cut-* fail with some 3 s. MostLateSec 0: whole-intro fails.
    // OnSessionEnd only Forget(): the last one fails. No HoldWithHost: joiner-held fails.
    // No StepPrefix: one-leads and whole-fight-* fail.
    [Scenario("boss-speech")]
    [Scenario("boss-speech-behind")]
    [Scenario("boss-speech-last")]
    [Scenario("boss-speech-joiner")]
    internal sealed class BossSpeechProof : SweepSession, IAutoTestScenario
    {
        private const string First = "IceBossLevel", Second = "EarthBossLevel", LastRoom = "FinalBossLevel";
        private const string Read = "read", Hold = "hold", Behind = "behind", Stall = "stall", Whole = "whole", Leave = "leave", Drop = "drop", Held = "held", Free = "free", Ready = "ready";
        private const float LimitSec = 30f, TapSec = 0.1f, GapSec = 0.4f, WatchSec = 1.5f;
        private const float ToldFrom = 0.8f, ToldTo = 2.5f, AtOnceSec = 1f, SettledSec = 1.5f;
        private const float FreeSec = BossForms.MostLateSec + 0.25f; // and a few frames, also on a busy computer

        private static BossSpeechProof? _running;
        private static readonly MethodInfo OnOrder = AccessTools.DeclaredMethod(typeof(BossDuel), "OnOrder");
        private static readonly MethodInfo Crossed = AccessTools.DeclaredMethod(typeof(BossRoomEventHandler), "OnTriggerEnter2D");

        private readonly bool _heldBack, _last, _joiner; // which of the scenarios
        private bool _reads;          // this copy's player presses Confirm
        private bool _down;
        private float _nextKey;

        // Guest
        private string _task = "";
        private float _taskAt;
        private const float HeldWithinSec = 5f;
        private bool _spoke, _holds, _wonHere, _behind, _joinedLate, _left, _again, _heardAny;
        private float _closedAt = -1f, _toldAt = -1f, _releasedAt = -1f, _leftAt;
        private readonly List<KeyValuePair<int, byte[]>> _held = new List<KeyValuePair<int, byte[]>>();
        private Collider2D? _first; // who crossed the strip first
        private bool _told, _nobody; // the host's word of the intro has been followed; no one had crossed the strip
        private bool _stalls;
        private object? _stands; // the intro that does
        private float _foughtAt = -1f, _freeAt = -1f; // the host's word that his boss fights, and the own wizard after that
        private int _cuts;             // that this test has asked for
        private int _gameSteps, _gameLed; // steps of the game's coroutine during a cut, and those that moved the intro on
        private bool _fightIsWhole;    // host: the last cut left nothing out
        private BossRoomEventHandler? _room;

        public BossSpeechProof(IScenarioHost test) : base(test, false)
        {
            _running = this;
            _heldBack = test.ScenarioName == "boss-speech-behind";
            _last = test.ScenarioName == "boss-speech-last";
            _joiner = test.ScenarioName == "boss-speech-joiner";
            InputCapture.SetScriptedProvider(Poll);
            if (test.IsHostRole) return;
            F4Patches.Harmony.Patch(OnOrder, prefix: new HarmonyMethod(typeof(BossSpeechProof), nameof(HoldOrder)));
            F4Patches.Harmony.Patch(Crossed, prefix: new HarmonyMethod(typeof(BossSpeechProof), nameof(HoldBack)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(BossFightJoin), "Join"), prefix: new HarmonyMethod(typeof(BossSpeechProof), nameof(JoinsLate)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(BossFightJoin), "Follow"), postfix: new HarmonyMethod(typeof(BossSpeechProof), nameof(Followed)));
            if (_heldBack || _last)
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(BossFightJoin), "Step"), postfix: new HarmonyMethod(typeof(BossSpeechProof), nameof(GameStepsToo)));
            if (!_last) return;
            foreach (string intro in new[] { "BossIntro", "ChaosIntro", "SuperIntro" })
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FinalBossRoomEventHandler).GetNestedTypes(AccessTools.all)
                    .First(t => t.Name.StartsWith("<" + intro + ">"), "the speech " + intro), "MoveNext"), prefix: new HarmonyMethod(typeof(BossSpeechProof), nameof(StandsStill)));
        }

        protected override bool MayLoseConnection => !_heldBack && !_last;
        protected override bool ComesBack => _joiner;

        private static bool Speaks => GameUI.dialogManager != null && GameUI.dialogManager.IsActive;
        private static bool SaysWaiting => GameUI.noticeText == RunOverWait.WaitingText;

        private static T Get<T>(BossRoomEventHandler room, string name) => (T)AccessTools.Field(room.GetType(), name).GetValue(room);
        private static bool Fights(BossRoomEventHandler? room) => room != null && Get<bool>(room, "bossSpawned");

        // -- Host ------------------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            if (_joiner) { yield return Joiner(); yield break; }
            Say.Settled = true;
            if (_last) { yield return LastBoss(); yield break; }
            yield return Enter(First);
            Order("arm", Read);
            WalkIn();
            yield return Until("host-speech", LimitSec, () => Speaks);
            yield return Within(LimitSec, () => GuestSays() != "");
            float told = Number(GuestSays());
            Check("waiting-told", told >= ToldFrom && told <= ToldTo && Speaks, told < 0f ? "never" : $"after {told:F1} s");
            Order("go", Read);
            _reads = true;
            yield return Within(LimitSec, () => GuestSays() != "" && Fights(_room));
            _reads = false;
            Check("waiting-gone", GuestSays() == "gone" && Fights(_room), $"the guest says \"{GuestSays()}\"");
            yield return _heldBack ? HoldsBack() : Leaves();
        }

        private IEnumerator HoldsBack()
        {
            Order("arm", Hold);
            yield return Until("guest-holds", LimitSec, () => GuestSays() == Ready);
            yield return Fell();
            yield return Until("host-last-words", LimitSec, () => Speaks);
            yield return Wait(1f);
            _reads = true;
            yield return Until("host-boss-gone", LimitSec, () => BossDuel.Current > BossDuel.Phase.Boss);
            _reads = false;
            Order("go", Hold);
            yield return Within(LimitSec, () => GuestSays() != "");
            float closed = Number(GuestSays());
            Check("last-words-end", closed >= 0f && closed < AtOnceSec, closed < 0f ? $"the guest says \"{GuestSays()}\"" : $"closed after {closed:F2} s");

            yield return Enter(Second);
            Order("arm", Behind);
            yield return Until("guest-behind", LimitSec, () => GuestSays() == Ready);
            WalkIn();
            yield return Until("host-speech", LimitSec, () => Speaks);
            _reads = true;
            yield return Until("host-fights", LimitSec, () => Fights(_room));
            _reads = false;
            yield return IsCut("behind-sees-intro", Behind, "1");
        }

        // Say.Settled stays off until the fight: the host's boss stands there during his speech, and a joiner has none yet.
        private IEnumerator Joiner()
        {
            yield return Enter(First);
            WalkIn();
            yield return Until("host-speech", LimitSec, () => Speaks);
            Order("go", Drop);
            yield return Until("guest-came-back", ComeBackLimitSec + 10f, () => EveryGuest(g => g.CameBack));
            Order("go", Held);
            yield return Within(LimitSec, () => GuestSays() != "");
            Check("joiner-held", GuestSays() == Ready && Speaks && !IsFree(Wizard(Guest)), $"the guest says \"{GuestSays()}\", the host's boss speaks: {Speaks}, the host's copy is free: {IsFree(Wizard(Guest))}");
            _reads = true;
            yield return Until("host-fights", LimitSec, () => Fights(_room));
            _reads = false;
            Order("go", Free);
            yield return Within(LimitSec, () => GuestSays() != "");
            Check("joiner-fights", GuestSays() == Ready, $"the guest says \"{GuestSays()}\"");
        }

        private IEnumerator LastBoss()
        {
            yield return Enter(LastRoom);
            for (int form = 1; form <= 3; form++)
            {
                int wanted = form;
                foreach (var wizard in GameController.activePlayers) wizard.health.CurrentHealthValue = (int)wizard.health.healthStat.CurrentValue;
                Order("arm", Stall);
                yield return Until("guest-stalls", LimitSec, () => GuestSays() == Ready);
                if (form == 1) WalkIn(1.5f); // the way to his throne is narrow
                else yield return Fell();
                yield return Until("host-speech-" + form, LimitSec, () => Speaks);
                _reads = true;
                yield return Until("host-fights-" + form, LimitSec, () => Fights(_room) && BossSyncProof.FormOf((FinalBoss)Get<Boss>(_room!, "boss")) == wanted);
                _reads = false;
                if (form == 1)
                {
                    // As if every lamp had been broken.
                    AccessTools.Field(typeof(FinalBossRoomEventHandler), "superModeAvailable").SetValue(_room, true);
                    ((FinalBoss)Get<Boss>(_room!, "boss")).superModeAvailable = true;
                }
                yield return IsCut("cut-" + form, Stall, form.ToString());
                if (!_fightIsWhole) yield break; // the guest sees no other intro then, and meanwhile the boss has beaten both
            }
        }

        // The host's fight has just begun, and the guest's intro still runs.
        private IEnumerator IsCut(string name, string task, string form)
        {
            Order("go", task);
            yield return Within(LimitSec, () => GuestSays() != "");
            float free = Number(GuestSays());
            Check(name, free >= 0f && free <= FreeSec, free < 0f ? $"the guest says \"{GuestSays()}\"" : $"free {free:F2} s after it heard of the host's fight, {FreeSec:F2} allowed");
            yield return Wait(SettledSec); // also for the music, which comes slowly
            Order("arm", Whole, form, BossSyncProof.Music(), BossSyncProof.Arena());
            yield return Within(SettledSec, () => GuestSays() == Ready);
            _fightIsWhole = GuestSays() == Ready;
            Check("whole-fight-" + form, _fightIsWhole, $"the guest says \"{GuestSays()}\"");
        }

        private IEnumerator Leaves()
        {
            Order("arm", Leave);
            yield return Until("guest-ready", LimitSec, () => GuestSays() == Ready);
            yield return Fell();
            // The guest reads, waits, and its connection ends. It judges by itself.
            yield return Within(LimitSec, () => !NetManager.IsSlotConnected(Guest));
            yield return Wait(WatchSec + 1f);
        }

        private IEnumerator Enter(string scene)
        {
            yield return Load(scene);
            yield return Until("wizards-free", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            _room = SceneThings.One<BossRoomEventHandler>();
        }

        // Not in the middle: something round stands there.
        private void WalkIn(float aside = 2f) => HostPlaces.PutQuietly(Wizard(0), (Vector2)_room!.GetComponent<Collider2D>().bounds.center + aside * Vector2.right);

        private IEnumerator Fell()
        {
            var boss = Get<Boss>(_room!, "boss");
            float next = 0f;
            yield return Until("boss-falls", LimitSec, () =>
            {
                if (boss == null || boss.health.CurrentHealthValue <= 0) return true;
                if (Time.unscaledTime < next) return false;
                next = Time.unscaledTime + 0.5f;
                boss.health.TakeDamage(new AttackInfo { skillID = "BossSpeechTest", damage = 99999 });
                return false;
            });
        }

        private static float Number(string text) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ? number : -1f;

        // -- Both ------------------------------------------------------------------------------

        public new void Tick(float now)
        {
            base.Tick(now);
            DebugMenu.godModeOn = false; // on: no speech
            if (Test.IsHostRole) return;
            if (_foughtAt >= 0f && _freeAt < 0f && Own != null && Own.fsm != null && Own.fsm.defaultStateName != "Paused" && !BossFightJoin.IntroIsHere && Fights(_room)) _freeAt = now;
            if (Speaks)
            {
                _spoke = _heardAny = true;
                _closedAt = _toldAt = -1f;
                if (_left) _again = true;
            }
            else if (_spoke && _closedAt < 0f) _closedAt = now;
            if (_closedAt >= 0f && _toldAt < 0f && SaysWaiting) _toldAt = now;
        }

        private InputState Poll()
        {
            var state = new InputState();
            float now = Time.unscaledTime;
            if (_down)
            {
                if (now < _nextKey) state.HeldButtons.Add("Confirm");
                else
                {
                    state.ReleasedButtons.Add("Confirm");
                    _down = false;
                    _nextKey = now + GapSec;
                }
            }
            else if (_reads && Speaks && now >= _nextKey)
            {
                state.PressedButtons.Add("Confirm");
                state.HeldButtons.Add("Confirm");
                _down = true;
                _nextKey = now + TapSec;
            }
            return state;
        }

        // -- Guest -----------------------------------------------------------------------------

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Test.IsHostRole || _left || Wizard(0) == null || Wizard(Guest) == null) return;
            bool arms = order[1] == "arm";
            if (isNew) Begin(order, arms);
            if (arms)
            {
                if (_task == Read && _toldAt >= 0f) Answer(order, Text(_toldAt - _closedAt));
                if (_task == Leave && _toldAt >= 0f) EndSession(now);
                if (_task == Whole) Answer(order, Missing(order));
                return;
            }
            switch (_task)
            {
                case Drop:
                    if (!isNew) break;
                    Diagnostics.SyncRecorder.EndFile(forGood: false); // cut off, this screen cannot show what the host shows
                    Test.Note("dropped", F4HardDrop.Execute());
                    break;
                case Held:
                    if (Own.fsm.defaultStateName == "Paused" && Own.fsm.currentStateName == "Paused") Answer(order, Ready);
                    else if (now - _taskAt > HeldWithinSec) Answer(order, "it can walk about: " + Own.fsm.currentStateName);
                    break;
                case Free:
                    if (_room == null) _room = SceneThings.One<BossRoomEventHandler>();
                    if (Fights(_room) && IsFree(Own)) Answer(order, Ready);
                    else if (now - _taskAt > HeldWithinSec) Answer(order, $"fight: {Fights(_room)}, wizard: {Own.fsm.currentStateName}");
                    break;
                case Read:
                    if (!SaysWaiting && Fights(_room)) Answer(order, "gone");
                    break;
                case Hold:
                    // The host is past the fight already, and that order must be here too.
                    if (_holds && Speaks && _held.Any(o => o.Value[0] > (byte)BossDuel.Phase.Boss)) Release(now);
                    if (_releasedAt >= 0f && _closedAt >= _releasedAt) Answer(order, Text(_closedAt - _releasedAt));
                    break;
                case Behind:
                    if (_nobody) Answer(order, "nobody crossed the strip");
                    else if (_joinedLate) Answer(order, "joined late");
                    else if (_freeAt >= 0f) Answer(order, Text(_freeAt - _foughtAt));
                    break;
                case Stall:
                    if (_joinedLate) Answer(order, "joined late");
                    else if (_freeAt >= 0f) Answer(order, Text(_freeAt - _foughtAt));
                    break;
            }
        }

        private void Begin(string[] order, bool arms)
        {
            _task = order[2];
            _taskAt = Time.unscaledTime;
            if (!arms || _task == Whole) return;
            _room = SceneThings.One<BossRoomEventHandler>();
            _spoke = _joinedLate = _told = _nobody = false;
            _closedAt = _toldAt = _releasedAt = -1f;
            _reads = _task == Read || _task == Leave;
            _holds = _task == Hold;
            _wonHere = false;
            _behind = _task == Behind;
            _stalls = _task == Stall;
            if (_behind || _stalls) _cuts++;
            _foughtAt = _freeAt = -1f;
            _first = null;
            _held.Clear();
            if (_task != Read) Answer(order, Ready);
        }

        private void Release(float now)
        {
            _holds = false;
            _releasedAt = now;
            foreach (var order in _held) OnOrder.Invoke(null, new object[] { order.Key, order.Value });
        }

        private void EndSession(float now)
        {
            _left = true;
            _leftAt = now;
            NetManager.Disconnect();
        }

        private static bool HoldOrder(int __0, byte[] __1)
        {
            var test = _running!;
            if (!test._holds && __1[0] == (byte)BossDuel.Phase.Boss && (__1[1] & BossFightJoin.FormBits) != 0 && test._foughtAt < 0f)
            {
                test._foughtAt = Time.unscaledTime;
                test._stalls = false;
            }
            if (test._holds && !test._wonHere && __1[0] == (byte)BossDuel.Phase.Boss && (__1[1] & BossForms.Beaten) != 0)
            {
                test._wonHere = true; // without that word the guest's boss has no last words
                return true;
            }
            if (test._holds) test._held.Add(new KeyValuePair<int, byte[]>(__0, __1));
            if (test._holds) Diagnostics.SyncRecorder.StepApart("the orders of the boss fight are held");
            return !test._holds;
        }

        // This screen is so far behind that its intro has not begun when the host's is over.
        // Its first step has been made, so that the player is held already.
        private static bool StandsStill(object __instance, ref bool __result)
        {
            if (!_running!._stalls) return true;
            if (!ReferenceEquals(_running._stands, __instance))
            {
                _running._stands = __instance;
                return true;
            }
            Diagnostics.SyncRecorder.StepApart("the intro stands still");
            __result = true;
            return false;
        }

        // The intro waits for the next frame, and the wait of the game's own coroutine ends in this one.
        private static void GameStepsToo(IEnumerator __1, bool __result)
        {
            if (!__result || __1.Current != null) return;
            var place = AccessTools.Field(__1.GetType(), "$PC");
            object before = place.GetValue(__1);
            _running!._gameSteps++;
            __1.MoveNext();
            if (!Equals(place.GetValue(__1), before)) _running._gameLed++;
        }

        // Ready = the fight is here as after a whole intro. order: form, the host's music and arena
        private string Missing(string[] order)
        {
            var room = _room!;
            var boss = Get<Boss>(room, "boss");
            if (room.GetComponent<Collider2D>().enabled) return "the strip still stands";
            if (Get<bool>(room, "useTriggerWall") && !Get<GameObject>(room, "triggerWall").activeInHierarchy) return "no wall";
            if (!Fights(room) || boss == null) return "no fight";
            int bosses = SceneThings.All<Boss>().Length;
            if (bosses != 1) return bosses + " bosses";
            if (Own.fsm.defaultStateName == "Paused") return "the wizard is held";
            if (Speaks || SaysWaiting) return "words on the screen";
            if (GameController.cameraController.overrideCameraUpdate) return "the camera is still under way";
            if (!boss.healthBar.gameObject.activeInHierarchy || boss.healthBar.GetComponentsInChildren<UnityEngine.UI.Graphic>().Any(g => g.canvasRenderer.GetAlpha() < 0.9f))
                return "the boss's bar is not shown";
            if (((UnityEngine.UI.Text)AccessTools.Field(typeof(EnemyHealthBar), "enemyNameText").GetValue(boss.healthBar)).text.Length == 0) return "no name on the bar";
            if (!_last && boss.health.invulnerable) return "the boss cannot be hurt";
            if (boss is FinalBoss last)
            {
                int form = BossSyncProof.FormOf(last);
                if (form.ToString() != order[3]) return "form " + form;
                if (last.superAuraObj.activeInHierarchy != (form == 3)) return "his aura is wrong";
                if (GameController.activePlayers.Any(w => w.health.evadeStat.GetModIndex("SuperSura") >= 0 != (form == 3))) return "a wizard's evasion is wrong";
                if (GameObject.Find("FinalBossStageObjects") != null) return "the throne room is still there";
            }
            if (BossSyncProof.Arena() != order[5]) return "arena " + BossSyncProof.Arena();
            return BossSyncProof.Music() == order[4] ? Ready : "music " + BossSyncProof.Music();
        }

        private static void Followed() => _running!._told |= _running._behind;

        // As soon as the host's word has been followed, somebody crosses the strip on this screen too, as when a stalled game goes
        // on: the wizards stand on the strip there. Any later, and the boss would be missing for longer than the invariants allow.
        protected override void EachFrame()
        {
            if (!_behind || !_told) return;
            _behind = false;
            _nobody = _first == null;
            if (!_nobody) Crossed.Invoke(_room, new object[] { _first! });
        }

        private static bool HoldBack(Collider2D __0)
        {
            var test = _running!;
            if (!test._behind) return true;
            Diagnostics.SyncRecorder.StepApart("the wizard has not crossed the door");
            // The game takes only these two for a crossing.
            if (test._first == null && __0.CompareTag("Player") && (__0.name == "AllyFloorContact" || __0.name == "IgnoreFloorContact")) test._first = __0;
            return false;
        }

        private static void JoinsLate() => _running!._joinedLate = true;

        protected override void Judge(bool isHost)
        {
            if (isHost || _joiner) return;
            Check("whole-intro", (_heardAny || _cuts > 0) && BossFightJoin.Cuts == _cuts && !_joinedLate, $"{(_heardAny ? "a boss spoke here" : "no boss spoke here")}, {BossFightJoin.Cuts} intros cut, {_cuts} of them held back by this test");
            if (_heldBack || _last) Check("one-leads", _gameSteps > 0 && _gameLed == 0, $"{_gameSteps} steps of the game's coroutine during a cut, {_gameLed} moved the intro on");
            if (_heldBack || _last) return;
            bool watched = _left && Time.unscaledTime - _leftAt >= WatchSec;
            Check("speech-ends-with-session", watched && !_again,
                !_left ? "it never waited in the last speech" : !watched ? "not watched for long enough" : _again ? "the speech opened again" : "closed");
        }

        private static string Text(float sec) => sec.ToString("F2", CultureInfo.InvariantCulture);

        private void Check(string name, bool good, string detail)
        {
            if (good) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }
    }
}
#endif

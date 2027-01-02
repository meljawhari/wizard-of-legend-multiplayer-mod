#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    internal enum BotMode : byte { Idle, Stroll, Fight, Confirm, Buy }

    // The state of a versus round, read from the game's own controller.
    internal static class Arena
    {
        internal const string Scene = "PvPArena";
        private static readonly FieldInfo Ready = AccessTools.Field(typeof(PvpController), "playersReady");
        private static readonly FieldInfo Over = AccessTools.Field(typeof(PvpController), "matchOver");
        private static readonly FieldInfo WinCounts = AccessTools.Field(typeof(PvpController), "playerWinCounts");

        private static PvpController? Controller => PvpMatchEnd.Controller != null ? PvpMatchEnd.Controller : null;

        internal static bool RoundRunning => Controller != null && (bool)Ready.GetValue(Controller) && !(bool)Over.GetValue(Controller);

        // The bell has rung for everybody: until then the game keeps the wizards invulnerable.
        internal static bool RoundFresh(IEnumerable<int> slots)
        {
            if (!RoundRunning) return false;
            foreach (int slot in slots)
            {
                var p = GameController.playerScripts[slot];
                if (p == null || p.IsDead || p.health == null || p.health.invulnerable) return false;
            }
            return true;
        }

        internal static int[] Wins()
        {
            var counts = Controller != null ? WinCounts.GetValue(Controller) as int[] : null;
            return counts != null ? (int[])counts.Clone() : new int[0];
        }
    }

    // Host: what the wizards' own blows did to enemies, or in versus to other wizards.
    internal static class Blows
    {
        internal static readonly int[] DamageBy = new int[NetManager.MaxSlots];
        internal static int WizardsFelled { get; private set; } // by another wizard
        internal static int FelledByEnemies { get; private set; } // wizards; one of the arenas has enemies
        internal static int FelledByHazards { get; private set; } // wizards; the arenas' ice, fire and the like
        internal static string LastFall { get; private set; } = "none seen"; // what felled a wizard last, as the game names it
        internal static bool Counting;

        internal static void Apply() =>
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(Health), "TakeDamage"),
                prefix: new HarmonyMethod(typeof(Blows), nameof(Before)) { priority = Priority.First },
                postfix: new HarmonyMethod(typeof(Blows), nameof(After)));

        private static void Before(Health __instance, out int __state) => __state = __instance.CurrentHealthValue;

        private static void After(Health __instance, AttackInfo givenAttackInfo, Entity attackEntity, int __state)
        {
            if (!Counting) return;
            Entity attacker = attackEntity != null ? attackEntity : givenAttackInfo.entity;
            var by = attacker as Player;
            var target = __instance.entityScript;
            bool fell = target is Player && __state > 0 && __instance.CurrentHealthValue <= 0;
            if (fell && attacker is Enemy) FelledByEnemies++;
            else if (fell && givenAttackInfo.skillID != null && givenAttackInfo.skillID.StartsWith("Hazard", StringComparison.Ordinal)) FelledByHazards++;
            if (fell)
                LastFall = $"{givenAttackInfo.skillID} of '{givenAttackInfo.skillCategory}'{(givenAttackInfo.isStatusEffect ? " (burning or the like)" : "")}, attacker {(attackEntity != null ? attackEntity.name : "none")}";
            if (by == null || target == by || !(target is Enemy || target is Player)) return;
            DamageBy[by.playerID] += Math.Max(0, __state - __instance.CurrentHealthValue);
            if (fell) WizardsFelled++;
        }
    }

    // Plays this copy's own wizard, through the same input path as a person. It runs at the nearest
    // target and hits it; blocked, it steps aside for a moment. There is no path finding: the
    // director (SoakSession) puts the party next to its enemies.
    internal sealed class SoakBot
    {
        private const float MeleeRange = 1.8f;
        private const float FollowRange = 2.2f;     // walks on only beyond this, or it would set off and stop every other frame
        private const float TapSec = 0.06f;         // a quick finger; a press of one frame can fall into the end of another state
        private const float MeleeHoldSec = 0.9f;    // one three-hit combo
        private const float AttackGapSec = 0.2f;
        private const float RetargetSec = 0.2f;
        private const float StallSec = 1.5f;
        private const float StallProgress = 0.3f;
        private const float SidestepSec = 0.6f;
        private const float ConfirmEverySec = 1f; // also Interact while buying
        private static readonly Vector2[] StrollPath = { Vector2.right, Vector2.up, Vector2.left, Vector2.down };

        internal BotMode Mode;
        internal bool Versus;               // fights the other wizards
        internal bool AnswersPrompt = true; // the winner of a match is asked whether to play again
        internal string Spell = Others[0];  // the button between two blows, if not everything
        internal bool Everything;           // casts what is on each button, dash and signature too, and gets up when its ghost can
        internal Func<IEnumerable<Entity>> Foes = SoakSession.LivingEnemies;
        internal bool Holding => _held != null;
        internal int Attacks { get; private set; }

        private Entity? _target;
        private bool _near;
        private float _retargetAt, _closest, _progressAt, _sidestepUntil, _releaseAt, _nextAttackAt, _nextConfirmAt;
        private float _side = 1f;
        private string? _held;
        private bool _meleeNext = true;
        private static readonly string[] Others = { "Skill2", "Skill3", "Skill1", "Skill4", "Skill5" };
        private int _other;

        internal SoakBot(bool versus) { Versus = versus; }

        /// <summary>It names nobody any more.</summary>
        internal void LetGo() => _target = null;

        internal InputState Poll()
        {
            var state = new InputState();
            float now = Time.unscaledTime;
            if (_held != null && (now >= _releaseAt || Mode != BotMode.Fight))
            {
                state.ReleasedButtons.Add(_held);
                _held = null;
                _nextAttackAt = now + AttackGapSec;
            }
            bool asked = AnswersPrompt && PvpMatchEnd.PromptActive();
            if (AnswersPrompt) ScriptedKeyboard.Active = asked;
            if (Mode == BotMode.Confirm || asked)
            {
                if (now >= _nextConfirmAt)
                {
                    _nextConfirmAt = now + ConfirmEverySec;
                    Press(state, "Confirm", now);
                }
                return state;
            }

            var players = GameController.playerScripts;
            int slot = InputCapture.ScriptedAlone ? 0 : InputCapture.LocalSlot;
            var me = players != null && slot < players.Length ? players[slot] : null;
            if (me == null || me.fsm == null) return state;
            if (me.IsDead)
            {
                if (Everything && Mode == BotMode.Fight && _held == null && now >= _nextConfirmAt)
                {
                    _nextConfirmAt = now + ConfirmEverySec;
                    Press(state, "Confirm", now);
                }
                return state;
            }
            if (Mode == BotMode.Stroll) state.MoveVector = StrollPath[(int)now % StrollPath.Length];
            if (Mode == BotMode.Fight) Fight(state, me, now);
            if (Mode == BotMode.Buy && now >= _nextConfirmAt)
            {
                _nextConfirmAt = now + ConfirmEverySec;
                Press(state, "Interact", now);
            }
            return state;
        }

        private void Fight(InputState state, Player me, float now)
        {
            if (now >= _retargetAt || _target == null)
            {
                _retargetAt = now + RetargetSec;
                var nearest = Nearest(me);
                if (nearest != _target) { _target = nearest; _closest = float.MaxValue; }
            }
            if (_target == null) return;

            Vector2 to = _target.transform.position - me.transform.position;
            float distance = to.magnitude;
            Vector2 toward = distance > 0.01f ? to / distance : Vector2.right;
            state.AimVector = toward;
            _near = distance <= (_near ? FollowRange : MeleeRange);
            if (!_near) state.MoveVector = Steer(toward, distance, now);

            if (_held != null) { state.HeldButtons.Add(_held); return; }
            if (!_near || now < _nextAttackAt) return;
            string doing = me.fsm.currentStateName;
            if (doing != "Idle" && doing != "Run") return;
            Press(state, _meleeNext ? "Skill0" : Everything ? Others[_other++ % Others.Length] : Spell, now);
            if (_meleeNext) _releaseAt = now + MeleeHoldSec;
            _meleeNext = !_meleeNext;
            Attacks++;
        }

        // A short tap unless the caller sets a later time.
        private void Press(InputState state, string button, float now)
        {
            state.PressedButtons.Add(button);
            state.HeldButtons.Add(button);
            _held = button;
            _releaseAt = now + TapSec;
        }

        private Vector2 Steer(Vector2 toward, float distance, float now)
        {
            if (distance < _closest - StallProgress)
            {
                _closest = distance;
                _progressAt = now;
            }
            else if (now - _progressAt > StallSec)
            {
                _progressAt = now + SidestepSec;
                _sidestepUntil = now + SidestepSec;
                _side = -_side;
            }
            return now < _sidestepUntil ? new Vector2(-toward.y, toward.x) * _side : toward;
        }

        private Entity? Nearest(Player me)
        {
            Entity? best = null;
            float distance = float.MaxValue;
            foreach (var e in Versus ? OtherWizards(me) : Foes())
            {
                float d = Vector2.Distance(me.transform.position, e.transform.position);
                if (d >= distance) continue;
                distance = d;
                best = e;
            }
            return best;
        }

        private static IEnumerable<Entity> OtherWizards(Player me)
        {
            foreach (var p in GameController.playerScripts)
                if (p != null && p != me && !p.IsDead && !Departures.IsAway(p.playerID)) yield return p;
        }
    }

    // A whole session played by bots. The host's game holds the script (Play) and tells the guests
    // over LaneLink what to do; the guests follow and compare their screen with the host's.
    //
    // What the bots do themselves: join, walk, fight, press the button that buys, answer prompts.
    // What the script does for them, because they cannot find their way: it starts level loads, puts
    // the party beside enemies and the buyer at the counter, and ends lives through
    // Health.TakeDamage. All of it runs on the host, as the real thing would.
    internal abstract class SoakSession : IAutoTestScenario, IStepTable
    {
        private const float ReportSec = 0.1f;
        private const float JoinTimeoutSec = 180f;
        private const string VersusLobbyScene = "PvP";
        private const float HubTimeoutSec = 210f;
        private const float DialRetrySec = 5f;
        protected const float LoadTimeoutSec = 90f;
        private const float HostSilenceLimitSec = 60f;
        private const float TitleTimeoutSec = 60f;
        protected const float ComeBackLimitSec = 120f; // the host keeps the place for 60 s, then a level loads
        private const float FreshReportSec = 3f;
        private const float PausedLimitSec = 5f;
        private const float CheckToleranceSec = 1f;
        private const float RefereeEverySec = 0.5f;
        private const int Lethal = 9999;
        private const int SeedGold = 500;

        private const int StallMs = 700;
        private bool _stalled; // guest: has done it

        private enum Phase { Start, Join, Hub, Play, Over }

        // One thing the script waits for. Running out of time fails the test by this name.
        private sealed class Step
        {
            public string Name = "";
            public Func<bool> Done = () => true;
            public float TimeoutSec;
        }

        protected readonly IScenarioHost Test;
        protected readonly bool Versus;
        protected readonly int Guests;
        protected readonly HostReport Say = new HostReport();
        protected readonly SoakBot _bot;
        private readonly F4HostBootstrapper _boot;
        private readonly Stack<IEnumerator> _script = new Stack<IEnumerator>();
        private Phase _phase = Phase.Start;
        /// <summary>Every wizard was in the hub, and the script runs.</summary>
        protected bool ScriptRuns => _phase == Phase.Play;
        private float _phaseAt, _dialAt, _reportAt, _stepAt, _droppedAt = -1f, _pausedSince = -1f;
        private Step? _step;
        private bool _concluded, _checkingSeen;
        private byte _placed;
        /// <summary>Guest: so often it has put its own wizard where the host's test wanted it.</summary>
        protected byte PlacedHere => _placed;
        private string _unpausedScene = "";
        protected readonly GuestReport _me = new GuestReport();
        private readonly Dictionary<int, int> _enemyHp = new Dictionary<int, int>();

        // What happened, for the summary and for "a run that did nothing must fail".
        protected int Loads, Buys, Kills, Rounds, RoundsWon, BotDamage;

        // Guest: checks passed.
        private int _checksPassed;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        private readonly bool _versusMenu;

        // versusMenu: start as players start versus, by the title menu, so that the wizards are made in its lobby.
        // Without it a versus test loads the arena from the co-op hub, with the wizards made there.
        protected SoakSession(IScenarioHost test, bool versus, bool versusMenu = false)
        {
            _versusMenu = versusMenu;
            Test = test;
            Versus = versus;
            Guests = Plugin.AutoTestExpectedClients.Value;
            _bot = new SoakBot(versus);
            _boot = new F4HostBootstrapper(test, "host-bootstrap", versusMenu ? 2 : -1);
            DebugMarkers.Ensure(test.ScenarioName, test.IsHostRole ? "host" : "client");
            if (!test.IsHostRole) F4Notices.Apply();
            ScriptedKeyboard.Apply();
            if (test.IsHostRole)
            {
                Blows.Apply();
                StoreItem.globalBuyEventHandlers += (p, item) => _lastBuyer = p != null ? p.playerID : -1;
            }
            InputCapture.SetScriptedProvider(() => _bot.Poll());
        }

        // Host: the script. Yields Until(...), Wait(...) or another IEnumerator.
        protected abstract IEnumerator Play();

        // -- Steps that can be played alone (run-autotest.ps1 -Cells "<name>,<name>" -Times 5) ---

        /// <summary>The names of the steps of this scenario, in all of its parts. Without them none can be chosen.</summary>
        public virtual Func<IEnumerable<string>>? StepNames => null;
        /// <summary>Why -Times does not go with it: it plays each step several times by itself, for example.</summary>
        public virtual string WhyNotOften => "";
        /// <summary>For -Times: true = the whole script again, with only the chosen steps in it, and not each step by itself. For steps that need their room loaded anew.</summary>
        protected virtual bool AllAgain => false;
        /// <summary>Before the script begins again.</summary>
        protected virtual void BeginsAgain() { }

        /// <summary>One step: left out if others were asked for, and played as often as was asked for.</summary>
        protected IEnumerator Only(string name, Func<IEnumerator> step) => Test.Wants(name) ? Begin(name, step) : None();

        private IEnumerator Begin(string name, Func<IEnumerator> step)
        {
            SaysWhatIsLeft(name);
            yield return EachTime(step);
        }

        /// <summary>Host, as a step begins: which arcana and relics the wizards have on that they had not when the first step began. A step that fails says it too.</summary>
        protected void SaysWhatIsLeft(string name)
        {
            var now = new Dictionary<string, string>();
            foreach (int slot in Party())
            {
                if (!(GameController.playerScripts[slot] is Player wizard) || wizard.assignedSkills == null || wizard.inventory == null) continue;
                for (int i = 0; i < wizard.assignedSkills.Length; i++) now[$"P{slot} arcana {i}"] = PlayerConfigSync.ArcanaOf(wizard.assignedSkills[i]).Id;
                now[$"P{slot} relics"] = Wardrobe.Carried(wizard);
            }
            // A step of seekers counted two minions of the step before (helpers-4 2026-12-30_22-51-35).
            now["helpers"] = string.Join(" ", EnemyStateSync.Puppets.Where(one => one != null && one.Entity != null && one.gameObject.activeInHierarchy && WizardHelpers.IsOne(one.Entity)).Select(one => one.Entity.GetType().Name).ToArray());
            var places = new Dictionary<string, float[]>();
            foreach (int slot in Party())
                if (GameController.playerScripts[slot] is Player wizard) places[$"P{slot}"] = new[] { wizard.transform.position.x, wizard.transform.position.y };
            string stand = LeftOver.Stand(name, UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, places);
            string left = LeftOver.Begins(now);
            if (left != "") Plugin.Log.LogInfo($"[AUTOTEST] {name} begins with {left}");
            if (stand != "") Plugin.Log.LogInfo($"[AUTOTEST] {name} begins elsewhere: {stand}");
        }

        /// <summary>A step that asks Test.Wants itself, as often as was asked for.</summary>
        protected IEnumerator EachTime(Func<IEnumerator> step)
        {
            for (int i = 0; i < (AllAgain ? 1 : Test.Times); i++)
            {
                if (Test.Times > 1) MakesWhole();
                yield return Settled();
                yield return step();
            }
        }

        // The comparison of the screens judges what is seen and heard only from 4 s after a room is ready until 2 s before the recording ends (Timeline.Steady: a thing may come 2 s later on the
        // other screen, and both are given 2 s after loading). A step played once lay wholly outside of that, and "0 rows" said nothing: 16 of 81 rehearsals of 31 December
        // (missile-cloud-versus 2026-12-31_18-15-56: 0 rows, and six with five laps).
        private const float SettledSec = 4.5f, JudgedToTheEndSec = 2.5f;
        private float _loadedAt = float.MinValue;
        private bool _tailShown;

        private void WatchLoading(float now)
        {
            bool loads = LoadingScreen.loading || GameController.queuedLevelName != string.Empty;
            foreach (var guest in LaneLink.Guests.Values) loads |= guest.World.Loading && now - guest.ReceivedAt <= FreshReportSec; // one that left on purpose says nothing any more
            if (loads) _loadedAt = now;
        }

        /// <summary>Until what comes now is judged by the comparison. Nothing to wait for if the room has been there for a while.</summary>
        private object Settled() => Until("room-settled", 60f, () => Time.unscaledTime - _loadedAt >= SettledSec);

        // Host. In the whole test a step costs a wizard 50 to 100 health, once. Played ten times over it killed the host's wizard, and nine laps found nobody (shots-meet 2026-12-31_14-08-02).
        private void MakesWhole()
        {
            foreach (int slot in Party())
                if (GameController.playerScripts[slot] is Player wizard && !wizard.IsDead && wizard.health != null)
                    wizard.health.CurrentHealthValue = (int)wizard.health.healthStat.ModifiedValue;
        }

        private static IEnumerator None() { yield break; }

        private readonly LeftUndone _undone = new LeftUndone();

        /// <summary>This part of a lap does nothing, as something is missing for it. isUsual: often so and right, so only the count at the end says it.</summary>
        protected void DoesNotCount(string what, string why, bool isUsual = false)
        {
            string said = _undone.Add(what, why);
            if (!isUsual) Test.Note("does-not-count", said);
        }

        private IEnumerator Script()
        {
            if (Test.OnlySome && StepNames is Func<IEnumerable<string>> names && !Test.StepsAreThere(names()))
            {
                Finish();
                yield break;
            }
            for (int i = 0; i < (AllAgain ? Test.Times : 1); i++)
            {
                if (i > 0) BeginsAgain();
                yield return Play();
            }
        }
        // Both roles, at the end: the checks that decide the test.
        protected abstract void Judge(bool isHost);
        // Both roles, every frame from the start of the script on.
        protected virtual void EachFrame() { }

        private Collider2D? _strip;

        // For bots that fight others in a boss's room: they run over the strip at its door, and then the boss fights along (crowd-cost 2027-01-01_19-22-20). In each frame, on every screen.
        protected void KeepBossAway(string scene)
        {
            if (_strip != null || SceneManager.GetActiveScene().name != scene || !(SceneThings.One<BossRoomEventHandler>() is BossRoomEventHandler room) || room == null) return;
            _strip = room.GetComponent<Collider2D>();
            _strip.enabled = false;
        }

        // Called by the laps at the points where a test may want to look closer.
        protected virtual IEnumerator After(string moment) { yield break; }
        protected virtual string? CannotRun => null;
        // Where the script is, for the picture and for a run that stands still.
        protected virtual string Whereabouts => "";
        // A versus fight must not be over before After("") is reached.
        protected virtual bool ChecksDuringFight => false;
        protected virtual bool MayLoseConnection => false;
        // A guest that lost the connection must be back in the session by itself.
        protected virtual bool ComesBack => false;

        // -- Every frame -------------------------------------------------------------------------

        public void Tick(float now)
        {
            if (_phase == Phase.Over) return;
            try
            {
                LaneLink.HeldUp.Frame(now);
                LaneLink.Receive((report, at) => SyncWatch.HostShowed(report.World, at));
                switch (_phase)
                {
                    case Phase.Start: TickStart(now); break;
                    case Phase.Join: TickJoin(now); break;
                    case Phase.Hub: TickHub(now); break;
                    case Phase.Play:
                        EachFrame();
                        if (Test.IsHostRole) TickScript(now); else TickFollow(now);
                        break;
                }
                if (_phase == Phase.Over) return;
                if (now >= _reportAt)
                {
                    _reportAt = now + ReportSec;
                    SendReport();
                }
                var orders = Test.IsHostRole ? Say : LaneLink.Host;
                _bot.Mode = orders?.Mode ?? BotMode.Idle;
                if (_bot.Mode == BotMode.Buy && orders!.Shopper != InputCapture.LocalSlot) _bot.Mode = BotMode.Idle;
                Blows.Counting = Say.Mode == BotMode.Fight;
                SayWhere(now);
            }
            catch (Exception e)
            {
                Thrown.Log("the test itself failed", e);
                Abort("test-code", Thrown.Short(e));
            }
        }

        // Only when something in it is another: with a long order in it this made more garbage in every frame than the test itself.
        private void SayWhere(float now)
        {
            string whereabouts = Whereabouts;
            int waits = _step == null ? -1 : (int)(now - _stepAt + 0.5f);
            if (_saidAny && _saidPhase == _phase && _saidMode == _bot.Mode && _saidWaits == waits && ReferenceEquals(_saidStep, _step) && _saidWhere == whereabouts) return;
            _saidAny = true;
            _saidPhase = _phase;
            _saidMode = _bot.Mode;
            _saidWaits = waits;
            _saidStep = _step;
            _saidWhere = whereabouts;
            DebugMarkers.StatusText = _step == null ? $"{_phase} {_bot.Mode} {whereabouts}" : $"{_phase} {_bot.Mode} {whereabouts} waits {waits} s for: {_step.Name}";
        }

        private bool _saidAny;
        private Phase _saidPhase;
        private BotMode _saidMode;
        private int _saidWaits;
        private Step? _saidStep;
        private string _saidWhere = "";

        private void Enter(Phase phase, float now) { _phase = phase; _phaseAt = now; }

        protected void Abort(string check, string detail)
        {
            Test.Fail(check, detail);
            Finish();
        }

        private void Finish()
        {
            if (_phase == Phase.Over) return;
            _phase = Phase.Over;
            if (_undone.Any) Test.Note("did-not-count", _undone.All());
            Invariants.Stop();
            Say.Done = true;
            _me.Finished = true;
            for (int i = 0; i < 3; i++) SendReport(); // nothing is sent after this
            Test.Finish();
        }

        private void SendReport()
        {
            var world = WorldView.Capture();
            if (Test.IsHostRole)
            {
                Say.World = world;
                LaneLink.SendToGuests(Say);
                return;
            }
            if (NetManager.OwnSlot > 0 && _droppedAt < 0f) _me.Slot = NetManager.OwnSlot;
            if (_me.Slot == 0) return; // the host could not tell who this is
            if (_phase == Phase.Play && NetManager.IsConnected) SyncWatch.Compare(world);
            _me.World = world;
            LaneLink.SendToHost(_me);
        }

        private void TickStart(float now)
        {
            Plugin.Log.LogInfo($"[AUTOTEST] scenario={Test.ScenarioName} role={(Test.IsHostRole ? "host" : "client")} started");
            if (Guests < 1) { Abort("setup", "this test needs at least one guest"); return; }
            if (CannotRun != null) { Abort("setup", CannotRun); return; }
            LaneLink.Open(Test.IsHostRole);
            Enter(Phase.Join, now);
        }

        private void TickJoin(float now)
        {
            if (NetManager.State == ConnectionState.Idle && now >= _dialAt)
            {
                _dialAt = now + DialRetrySec;
                F4Mesh.StartOurRole(Test.IsHostRole);
            }
            if (F4Mesh.Joined(Test.IsHostRole, Guests))
            {
                Test.Pass("joined", Test.IsHostRole ? $"{Guests} guests" : $"slot {NetManager.OwnSlot}");
                Enter(Phase.Hub, now);
            }
            else if (now - _phaseAt > JoinTimeoutSec) Abort("joined", $"not everybody joined within {JoinTimeoutSec:F0} s");
        }

        private void TickHub(float now)
        {
            if (_boot.Pump(now) == F4HostBootstrapper.Status.Failed) { Finish(); return; }
            if (!_me.Ready && Present(AllSlots()) && !LoadingScreen.loading && InGame)
            {
                var gate = !_versusMenu ? ScenarioGates.PollHub(Test, now)
                    : SceneManager.GetActiveScene().name == VersusLobbyScene ? Gate.Open : Gate.Waiting;
                if (gate == Gate.Failed) { _phase = Phase.Over; return; } // it has finished the run
                _me.Ready = gate == Gate.Open;
            }
            bool go = Test.IsHostRole ? _me.Ready && EveryGuest(g => g.Ready) : _me.Ready;
            if (go)
            {
                DebugMenu.godModeOn = true; // read only by the boss room: no dialog, which a bot cannot answer
                Invariants.Start();
                SyncWatch.Reset();
                if (Test.IsHostRole) _script.Push(Script());
                Enter(Phase.Play, now);
            }
            else if (now - _phaseAt > HubTimeoutSec) Abort("hub", $"not everybody was ready in the hub within {HubTimeoutSec:F0} s");
        }

        // -- Guest -------------------------------------------------------------------------------

        private void TickFollow(float now)
        {
            if (_droppedAt < 0f && !NetManager.IsConnected)
            {
                _droppedAt = now;
                Invariants.Stop();
                Test.Note("connection-lost", $"in {SceneManager.GetActiveScene().name}");
                if (!MayLoseConnection) { Abort("connection", "lost, and nothing in this test should cause that"); return; }
            }
            if (_droppedAt >= 0f && ComesBack)
            {
                if (NetManager.IsConnected && InGame && !LoadingScreen.loading && Present(new[] { NetManager.OwnSlot }))
                {
                    Test.Pass("came-back", $"in {SceneManager.GetActiveScene().name} as slot {NetManager.OwnSlot} after {now - _droppedAt:F1} s");
                    if (NetManager.OwnSlot != _me.Slot) Test.Fail("same-slot", $"was slot {_me.Slot}, is now {NetManager.OwnSlot}");
                    _droppedAt = -1f;
                    _me.CameBack = true;
                    SyncWatch.Reset();
                    Invariants.Start();
                }
                else if (now - _droppedAt > ComeBackLimitSec)
                {
                    Abort("came-back", $"not back {ComeBackLimitSec:F0} s after the connection was lost (scene {SceneManager.GetActiveScene().name}, {F4Notices.Describe()})");
                    return;
                }
            }
            else if (_droppedAt >= 0f && !_me.AtTitle)
            {
                if (SceneManager.GetActiveScene().name == "TitleScreen" && !LoadingScreen.loading && F4Notices.ContainsSub("Connection lost"))
                {
                    _me.AtTitle = true;
                    ReconnectFlow.Stop(); // these tests are about a guest who stays away
                    Test.Pass("title-with-message", $"back at the title screen after {now - _droppedAt:F1} s; {F4Notices.Describe()}");
                }
                else if (now - _droppedAt > TitleTimeoutSec)
                {
                    Abort("title-with-message", $"not at the title screen with a message {TitleTimeoutSec:F0} s after the connection was lost " +
                                                $"(scene {SceneManager.GetActiveScene().name}, {F4Notices.Describe()})");
                    return;
                }
            }
            if (now - LaneLink.HostHeardAt > HostSilenceLimitSec) { Abort("host-alive", $"nothing from the host's game for {HostSilenceLimitSec:F0} s"); return; }

            var host = LaneLink.Host;
            if (host == null) return;
            Invariants.Settled = host.Settled;
            if (host.Stall && !_stalled) LaneLink.Nap(StallMs);
            _stalled = host.Stall;
            int own = NetManager.OwnSlot;
            if (own > 0 && host.Placed[own] != _placed)
            {
                _placed = host.Placed[own];
                var me = GameController.playerScripts[own];
                if (me != null)
                {
                    SetBody(me, host.PlacedAt[own]);
                    OwnActionPrediction.Forget(); // the host's news from before it say nothing any more
                }
            }
            if (!_me.AtTitle) FollowCheck(host);
            Unpause(now);
            if (!host.Done) return;
            Judge(false);
            JudgeInvariants();
            Finish();
        }

        private void FollowCheck(HostReport host)
        {
            if (host.Checking && !_checkingSeen)
            {
                _comparedBefore = SyncWatch.Compared;
                _me.Problem = "";
            }
            if (host.Checking)
            {
                _me.Compared = SyncWatch.Compared - _comparedBefore;
                var lasting = SyncWatch.Lasting(key => CheckToleranceSec);
                if (lasting != null && _me.Problem == "") _me.Problem = lasting.Value.Value.Text;
            }
            else if (_checkingSeen)
            {
                if (GoodCheck(_me)) { _checksPassed++; Test.Pass("in-sync", $"{_me.Compared} comparisons without a lasting difference"); }
                else Test.Fail("in-sync", ProblemOf(_me));
            }
            _checkingSeen = host.Checking;
        }

        private int _comparedBefore;

        protected bool WasChecked => _checksPassed > 0 || _me.AtTitle;

        private void JudgeInvariants()
        {
            if (Invariants.Breaches == 0 && Invariants.Looks > 0) Test.Pass("invariants", $"none broken in {Invariants.Looks} looks");
            else Test.Fail("invariants", $"{Invariants.Breaches} broken in {Invariants.Looks} looks, first: {Invariants.First}");
        }

        // -- Host: the script --------------------------------------------------------------------

        private void TickScript(float now)
        {
            if (!_boot.PumpRejoin(now)) { Finish(); return; }
            Invariants.Settled = Say.Settled;
            Unpause(now);
            CountBotDamage();
            WatchLoading(now);
            if (_step != null)
            {
                if (!_step.Done())
                {
                    if (now - _stepAt > _step.TimeoutSec) Abort(_step.Name, $"not reached within {_step.TimeoutSec:F0} s; {Situation()}");
                    return;
                }
                _step = null;
            }
            // Runs until the script waits for something again.
            while (_step == null && _phase == Phase.Play)
            {
                if (_concluded || _script.Count == 0) { Conclude(); return; }
                var top = _script.Peek();
                if (!top.MoveNext()) _script.Pop();
                else if (top.Current is IEnumerator inner) _script.Push(inner);
                else if (top.Current is Step step) { _step = step; _stepAt = now; }
                else if (top.Current == null) return; // goes on in the next frame, as in a coroutine
                else throw new InvalidOperationException("the script yielded something else");
            }
        }

        private void Conclude()
        {
            if (!_tailShown && StepNames != null)
            {
                _tailShown = true;
                _step = (Step)Wait(JudgedToTheEndSec);
                _stepAt = Time.unscaledTime;
                return;
            }
            if (!Say.Done)
            {
                Invariants.Stop();
                Say.Done = true;
                _step = new Step { Name = "guests-finished", TimeoutSec = 15f, Done = () => AllReports(g => g.Finished) };
                _stepAt = Time.unscaledTime;
                return;
            }
            Judge(true);
            JudgeInvariants();
            Finish();
        }

        // Ends the script at the next step.
        protected void EndScript() => _concluded = true;

        // Longer by as much as one of the games stands still meanwhile.
        protected static object Wait(float sec)
        {
            var wait = LaneLink.HeldUp.Begin(Time.unscaledTime, sec);
            return new Step { Name = "wait", TimeoutSec = sec + HeldUp.MostSec + 1f, Done = () => wait.Over(Time.unscaledTime) };
        }

        protected static object Until(string name, float timeoutSec, Func<bool> done) =>
            new Step { Name = name, TimeoutSec = timeoutSec, Done = done };

        private string Situation()
        {
            var parts = new List<string> { $"host in {SceneManager.GetActiveScene().name}{(LoadingScreen.loading ? " (loading)" : "")}" };
            for (int slot = 1; slot <= Guests; slot++)
                parts.Add(!LaneLink.Guests.TryGetValue(slot, out var g) ? $"slot {slot} never reported"
                    : g.AtTitle ? $"slot {slot} at the title screen"
                    : $"slot {slot} in {g.World.Scene}{(g.World.Loading ? " (loading)" : "")}, {g.World.Wizards.Count} wizards, " +
                      $"last heard {Time.unscaledTime - g.ReceivedAt:F0} s ago");
            return string.Join("; ", parts.ToArray());
        }

        // -- Who takes part ----------------------------------------------------------------------

        private static bool InGame => SceneManager.GetActiveScene().name != "InitialLoad" && SceneManager.GetActiveScene().name != "TitleScreen";

        private IEnumerable<int> AllSlots()
        {
            for (int slot = 0; slot <= Guests; slot++) yield return slot;
        }

        // Host: the players still in the session. One that fell back to the title screen has left.
        protected List<int> Party()
        {
            var party = new List<int> { 0 };
            for (int slot = 1; slot <= Guests; slot++)
                if (!LaneLink.Guests.TryGetValue(slot, out var g) || !g.AtTitle) party.Add(slot);
            return party;
        }

        protected bool SomebodyLeft => Party().Count <= Guests;

        private static bool Present(IEnumerable<int> slots)
        {
            var players = GameController.playerScripts;
            if (players == null) return false; // at the title
            foreach (int slot in slots)
                if (slot >= players.Length || players[slot] == null) return false;
            return true;
        }

        // Every guest still in the session has reported lately, and this holds for it.
        protected bool EveryGuest(Predicate<GuestReport> test)
        {
            foreach (int slot in Party())
            {
                if (slot == 0) continue;
                if (!LaneLink.Guests.TryGetValue(slot, out var g) || Time.unscaledTime - g.ReceivedAt > FreshReportSec || !test(g)) return false;
            }
            return true;
        }

        private bool AllReports(Predicate<GuestReport> test)
        {
            for (int slot = 1; slot <= Guests; slot++)
                if (!LaneLink.Guests.TryGetValue(slot, out var g) || !test(g)) return false;
            return true;
        }

        protected bool EverybodyIn(string scene)
        {
            var party = Party();
            return SceneManager.GetActiveScene().name == scene && !LoadingScreen.loading && GameController.queuedLevelName == string.Empty
                && Present(party)
                && EveryGuest(g => g.World.Scene == scene && !g.World.Loading && party.TrueForAll(g.World.Wizards.ContainsKey));
        }

        // -- Checking ----------------------------------------------------------------------------

        private const float SettleSec = 10f;
        private const float CheckSec = 10f;
        private const int MinCompared = 50;

        private static bool GoodCheck(GuestReport g) => g.Problem == "" && g.Compared >= MinCompared;
        private static string ProblemOf(GuestReport g) =>
            g.Problem != "" ? g.Problem : $"only {g.Compared} comparisons were possible, {MinCompared} are needed";

        // Ten seconds to recover, then ten seconds in which every guest must show what the host shows.
        protected IEnumerator CheckSync()
        {
            Say.Mode = Versus && !Arena.RoundRunning ? BotMode.Idle : BotMode.Stroll;
            yield return Wait(SettleSec);
            // Read by scripts/compare-run.ps1: after a fault the recordings must agree from here
            // on. Without a fault they must agree from the start.
            if (!Say.Settled) Test.Note("sync-from", NetManager.LocalClockMs.ToString());
            Say.Settled = true;
            Say.Checking = true;
            yield return Wait(CheckSec);
            Say.Checking = false;
            Say.Mode = BotMode.Idle; // they stand when the script moves them next
            yield return Wait(1f); // the last reports
            foreach (int slot in Party())
            {
                if (slot == 0) continue;
                if (!LaneLink.Guests.TryGetValue(slot, out var g)) Test.Fail($"in-sync-{slot}", "never reported");
                else if (GoodCheck(g)) Test.Pass($"in-sync-{slot}", $"{g.Compared} comparisons without a lasting difference");
                else Test.Fail($"in-sync-{slot}", ProblemOf(g));
            }
        }

        // -- Things to do ------------------------------------------------------------------------

        /// <summary>Before a room is left: until the last boss is up in his next form. His health fills meanwhile, each screen notes it at other moments, and what a guest noted last had no partner
        /// on the host (attack-meets-4 2026-12-30_19-59-14, 30.9 s: 1035 there, 1036 and 1047 here; FinalBoss-rise-place before). In a game no level ends then.</summary>
        protected static object UntilTheLastBossIsUp() =>
            Until("last-boss-up", 30f, () => !SceneThings.All<FinalBoss>().Any(his => his.fsm?.currentState is FinalBoss.FinalBossIntroState));

        protected IEnumerator Load(string scene)
        {
            Say.Mode = BotMode.Idle;
            yield return UntilTheLastBossIsUp();
            yield return Until("free-to-load", 30f, () => !LoadingScreen.loading && GameController.queuedLevelName == string.Empty);
            GameController.LoadLevel(scene);
            yield return Until("everybody-in-" + scene, LoadTimeoutSec, () => EverybodyIn(scene));
            Loads++;
            _loadedAt = Time.unscaledTime;
            yield return StepNames != null ? Settled() : Wait(2f);
        }

        internal static IEnumerable<Entity> LivingEnemies()
        {
            foreach (var pair in EnemyStateSync.SnapshotIds())
            {
                var e = pair.Value;
                if (e is TrainingDummy) continue; // it has a number too, but nobody can kill it, and it fights nobody
                if (e != null && e.health != null && e.health.CurrentHealthValue > 0 && (e.fsm == null || e.fsm.currentStateName != "Dead"))
                    yield return e;
            }
        }

        /// <summary>Does it attack anybody? By the game's own criteria: a dove or a rat takes itself off the list of enemies as it appears, and a pinata, which stays on
        /// it to be hit, is left out by type as the game does itself (HealOnCrit). Whoever waits for an enemy to do something asks this: the nearest of LivingEnemies
        /// was a dove, which flew off (menus-game 2027-01-02_10-33-45).</summary>
        internal static bool IsFighter(Entity e) => !(e is Pinata) && GameController.enemies.Contains(e.gameObject);

        /// <summary>Those who attack, the nearest first.</summary>
        internal static List<Entity> Fighters(Vector2 from) =>
            LivingEnemies().Where(IsFighter).OrderBy(e => Vector2.Distance(e.transform.position, from)).ToList();

        // One lap of a co-op run: a floor, some fights, a purchase, a death, a boss, everybody dies,
        // back in the hub.
        protected IEnumerator CoopLap(int lap)
        {
            string floor = GameController.levelNameList[lap % GameController.levelNameList.Count];
            yield return Load(floor);
            yield return After(FaultPoints.MidLoad);
            for (int group = 0; group < 3; group++) yield return FightNearest(12f);
            yield return After("");
            yield return Buy(lap);
            yield return After(FaultPoints.Purchase);
            yield return Kill(WhoDoes.Falls(Party(), lap));
            yield return After(FaultPoints.Death);

            yield return Load(GameController.bossLevelNameDict[floor]);
            yield return After(FaultPoints.BossStart);
            var room = SceneThings.One<BossRoomEventHandler>();
            if (room == null) { Abort("boss-room", $"no boss room in {SceneManager.GetActiveScene().name}"); yield break; }
            yield return Until("free-to-walk", 15f, () => !AnyPaused());
            // Walking in brings the boss. The room's own position is where the wizards arrive, far from its
            // door. Beside the middle of the door, as in JourneyProof.
            Gather(room.GetComponent<Collider2D>().bounds.center + 2f * Vector3.right);
            Entity? boss = null;
            yield return Until("boss-appears", 60f, () => (boss = FindBoss()) != null);
            Say.Mode = BotMode.Fight;
            float until = Time.unscaledTime + 20f;
            // It must live: after its death comes the duel, and the run would not end below.
            yield return Until("boss-fight", 25f, () => Time.unscaledTime >= until || !IsLiving(boss)
                || boss!.health.CurrentHealthValue < 0.4f * boss.health.healthStat.ModifiedValue);
            Say.Mode = BotMode.Idle;
            yield return EndRun(lap);
        }

        // Everybody dies, and the party is back in the hub.
        protected IEnumerator EndRun(int lap)
        {
            string there = SceneManager.GetActiveScene().name;
            foreach (int slot in WhoDoes.InTurn(Party(), lap)) yield return Kill(slot);
            Say.Mode = BotMode.Confirm; // leaves the summary screen, and brings back a wizard that carries something to get up with
            float nextBlow = 0f;
            yield return Until("back-in-the-hub", LoadTimeoutSec, () =>
            {
                if (Time.unscaledTime >= nextBlow && SceneManager.GetActiveScene().name == there && !LoadingScreen.loading)
                {
                    nextBlow = Time.unscaledTime + RefereeEverySec;
                    foreach (int slot in Party()) if (IsLiving(GameController.playerScripts[slot])) GameController.playerScripts[slot].health.TakeDamage(Blow(null));
                }
                return EverybodyIn(ScenarioGates.HubScene);
            });
            Say.Mode = BotMode.Idle;
            yield return Wait(3f);
        }

        protected static Entity? FindBoss()
        {
            foreach (var e in LivingEnemies()) if (e is Boss) return e;
            return null;
        }

        protected bool AnyPaused() => Party().Exists(slot =>
        {
            var p = GameController.playerScripts[slot];
            return p != null && p.fsm != null && p.fsm.currentStateName == "Paused";
        });

        // The bots get some seconds with the enemy nearest to the host; then it is over for that enemy.
        protected IEnumerator FightNearest(float sec)
        {
            Entity? enemy = Fighters(GameController.playerScripts[0].transform.position).FirstOrDefault();
            if (enemy == null)
            {
                DoesNotCount("fight", "no enemy lives on this floor");
                yield break;
            }
            Gather(enemy.transform.position);
            // Each guest is told of the new places and shows them 30 to 400 ms later. A bot that cast in the very frame of the jump did so at two places
            // (soak-coop-3p 2026-12-29_22-02-08: seven jumps, 31 differences).
            yield return Wait(ArrivedSec);
            if (!IsLiving(enemy))
            {
                DoesNotCount("fight", "the enemy died before it began");
                yield break;
            }
            Say.Mode = BotMode.Fight;
            float until = Time.unscaledTime + sec;
            yield return Until("fight", sec + 5f, () => Time.unscaledTime >= until || !IsLiving(enemy));
            Say.Mode = BotMode.Idle;
            if (IsLiving(enemy)) yield return Fell(enemy, "enemy-dies");
            yield return Wait(1f);
        }

        protected static bool IsLiving(Entity? e) =>
            e != null && e.health != null && e.health.CurrentHealthValue > 0 && (e.fsm == null || e.fsm.currentStateName != "Dead");

        private const float ArrivedSec = 0.6f; // until every screen shows them where Gather put them

        protected void Gather(Vector2 at)
        {
            foreach (int slot in Party())
            {
                var p = GameController.playerScripts[slot];
                if (p != null && !p.IsDead) PlaceEverywhere(p, at + new Vector2(0.6f * (slot - 1), 0f));
            }
        }

        // A guest leads with its own wizard, so its game moves it as well (TickFollow).
        // The move is not counted, so a copy less than 6 units off glides to the new place, and round a wall if one is in between. New tests: HostPlaces.Put (HarnessTests).
        protected void PlaceEverywhere(Player p, Vector2 to)
        {
            to = Ground.For(p, to);
            SetBody(p, to);
            Say.PlacedAt[p.playerID] = to;
            Say.Placed[p.playerID]++;
            SendReport();
        }

        protected static void Place(Player p, Vector2 to) => SetBody(p, Ground.For(p, to));

        private static void SetBody(Player p, Vector2 to)
        {
            var rb = p.GetComponent<Rigidbody2D>();
            if (rb != null) { rb.position = to; rb.velocity = Vector2.zero; }
            p.transform.position = new Vector3(to.x, to.y, p.transform.position.z);
        }

        private readonly Dictionary<int, Enemy> _enemiesNow = new Dictionary<int, Enemy>();

        private void CountBotDamage()
        {
            EnemyStateSync.SnapshotIds(_enemiesNow);
            foreach (var pair in _enemiesNow)
            {
                if (pair.Value == null || pair.Value.health == null) continue;
                int hp = pair.Value.health.CurrentHealthValue;
                if (Say.Mode == BotMode.Fight && _enemyHp.TryGetValue(pair.Key, out int before) && hp < before) BotDamage += before - hp;
                _enemyHp[pair.Key] = hp;
            }
        }

        // A ghost buys nothing, and is not carried from shelf to shelf. One with 5 health left from the fight died of its poison 0.13 s after it had come to the shop
        // (soak-coop-3p 2026-12-30_16-33-58, 340.2 s): "bought nothing", and "dead wizard moves" on all screens. Then the next one who lives buys.
        private IEnumerator Buy(int lap)
        {
            while (true)
            {
                var living = Party().FindAll(one => IsLiving(GameController.playerScripts[one]));
                if (living.Count == 0)
                {
                    DoesNotCount("buy", "nobody lives");
                    yield break;
                }
                int slot = WhoDoes.Buys(living, lap);
                _lastBuyer = -1;
                yield return BuyFor(slot);
                if (WhoDoes.BuyingIsOver(IsLiving(GameController.playerScripts[slot]), _lastBuyer == slot)) yield break;
                Test.Note("buyer-fell", $"slot {slot}, before it had bought anything");
            }
        }

        private IEnumerator BuyFor(int slot)
        {
            var buyer = GameController.playerScripts[slot];
            bool offered = false;
            foreach (var item in SceneThings.All<StoreItem>())
            {
                // Arcana and robes can open a dialog, which a bot cannot answer.
                if (item.usePlatinumCost || !(item is ItemStoreItem || item is HealStoreItem)) continue;
                if (item.promptTrigger == null) continue;
                if (!IsLiving(buyer)) yield break;
                offered = true;
                int gift = item.Cost + SeedGold - Player.goldWallet.balance;
                if (gift > 0)
                {
                    // For everybody, as when the host picks it up.
                    Player.goldWallet.Deposit(gift);
                    PickupSyncPatch.SendGold(0, gift);
                }
                _lastBuyer = -1;
                Say.Shopper = slot;
                Say.Mode = BotMode.Buy;
                float until = Time.unscaledTime + BuyTrySec, place = 0f;
                int spot = 0;
                yield return Until("buy", BuyTrySec + 5f, () =>
                {
                    if (_lastBuyer == slot || Time.unscaledTime >= until || item == null || !IsLiving(buyer)) return true;
                    if (Time.unscaledTime < place || ((List<Player>)Shoppers.GetValue(item)).Contains(buyer)) return false;
                    // The counter pushes a wizard away, on a side that differs from shop to shop.
                    place = Time.unscaledTime + 1.5f;
                    var area = item.promptTrigger.bounds;
                    PlaceEverywhere(buyer, (Vector2)area.center + Vector2.Scale(CounterSides[spot++ % CounterSides.Length], area.extents));
                    return false;
                });
                Say.Mode = BotMode.Idle;
                if (_lastBuyer != slot) continue;
                Buys++;
                yield return Wait(2f);
                yield break;
            }
            if (!IsLiving(buyer)) yield break;
            if (offered) Test.Fail("wizard-buys", $"the wizard of slot {slot} stood at every shelf in {SceneManager.GetActiveScene().name} and bought nothing");
            else Test.Note("nothing-to-buy", $"in {SceneManager.GetActiveScene().name}");
        }

        private const float BuyTrySec = 10f;
        private static readonly Vector2[] CounterSides = { Vector2.zero, new Vector2(0f, -0.6f), new Vector2(0f, 0.6f), new Vector2(-0.6f, 0f), new Vector2(0.6f, 0f) };
        private static readonly FieldInfo Shoppers = AccessTools.Field(typeof(StoreItem), "shoppers");
        private static int _lastBuyer = -1;

        protected IEnumerator Kill(int slot)
        {
            var p = GameController.playerScripts[slot];
            if (p == null || p.IsDead)
            {
                DoesNotCount($"fall of slot {slot}", p == null ? "it has no wizard" : "it has fallen already");
                yield break;
            }
            yield return Fell(p, $"slot-{slot}-dies");
            Kills++;
        }

        // Repeated, because a hit does nothing while the target is dashing or being introduced.
        // by: whose blow the last one is, null = nobody's.
        protected static IEnumerator Fell(Entity target, string name, Player? by = null)
        {
            float next = 0f;
            yield return Until(name, 45f, () =>
            {
                if (!IsLiving(target)) return true;
                if (Time.unscaledTime < next || !target.gameObject.activeInHierarchy) return false;
                next = Time.unscaledTime + RefereeEverySec;
                target.health.TakeDamage(Blow(by));
                return false;
            });
        }

        private static AttackInfo Blow(Player? by) => new AttackInfo
        {
            entity = by, skillCategory = by != null ? by.skillCategory : "", skillID = "SoakReferee", damage = Lethal, showDamageEffect = false
        };

        // A level that is loaded directly leaves everybody paused, because the walk through the portal
        // that ends the pause did not happen. Each copy releases its wizards once per scene. Not one that
        // a menu holds: it would walk about under the menu.
        private void Unpause(float now)
        {
            string scene = SceneManager.GetActiveScene().name;
            var players = GameController.playerScripts;
            int slot = InputCapture.LocalSlot;
            var me = players != null && slot < players.Length ? players[slot] : null;
            bool paused = !Versus && !LoadingScreen.loading && Globals.InGameScene(scene) && scene != _unpausedScene &&
                          me != null && me.fsm != null && LevelPause.Holds(me.fsm.currentStateName, me.fsm.defaultStateName) && !MenuUse.HoldsOwn;
            if (!paused) { _pausedSince = -1f; return; }
            if (_pausedSince < 0f) _pausedSince = now;
            if (now - _pausedSince < PausedLimitSec) return;
            _unpausedScene = scene;
            GameController.PauseAllPlayers(false);
            Test.Note("unpaused", $"in {scene}");
        }

        // One versus round, up to the bell of the next one. fightSec: how long the bots may take.
        // The script then removes one wizard after the other until one is left.
        protected IEnumerator Round(float fightSec)
        {
            yield return Bell();
            string wins = WinsNow();
            Say.Mode = BotMode.Fight;
            float until = Time.unscaledTime + fightSec;
            yield return Until("fight", fightSec + 5f, () => Time.unscaledTime >= until || !Arena.RoundRunning
                || (ChecksDuringFight && Standing().Count <= 2));
            if (Arena.RoundRunning)
            {
                yield return After("");
                for (int left = Standing().Count; left > 1 && Arena.RoundRunning; left = Standing().Count)
                {
                    yield return Kill(WhoDoes.NextToFall(Party(), Standing(), Rounds));
                    if (left > 2) yield return After(FaultPoints.Death);
                }
            }
            Say.Mode = BotMode.Idle;
            // Either a win was counted or, if the last two fell together, nobody won.
            yield return Until("round-over", 30f, () => !Arena.RoundRunning);
            yield return After(FaultPoints.RoundEnd);
            yield return Bell();
            if (WinsNow() == wins) Test.Note("no-winner", $"round {Rounds + 1} ended without a win");
            else RoundsWon++;
            Rounds++;
        }

        protected object Bell() => Until("bell", 60f, () => EverybodyIn(Arena.Scene) && Arena.RoundFresh(Party()));

        private static string WinsNow() => string.Join("-", Array.ConvertAll(Arena.Wins(), n => n.ToString()));

        private List<int> Standing() => Party().FindAll(slot =>
            GameController.playerScripts[slot] != null && !GameController.playerScripts[slot].IsDead);

        protected int BotAttacks => _bot.Attacks;
    }

    // Hours of play without a fault. The number is the length in minutes; the last lap is finished.
    // In each lap every wizard has another build from the seed (RandomBuild): outfit, hand and three to six relics, and in each versus round an outfit and
    // a hand, because the game has no relics in the arena. The bots press every button. In a co-op fight one of them in turn is hurt but does not fall, or
    // three with a cursed relic each could end the run before the boss. The notes build-<lap> name what was worn: -Seed with the seed there deals the same.
    [Scenario("soak-coop-3p", 30)]
    [Scenario("soak-coop-3p-night", 480)]
    [Scenario("soak-versus-4p", 30)]
    internal sealed class SoakProof : SoakSession
    {
        private const float LongestLapMinutes = 8f;
        private const float FightSec = 75f;
        private readonly int _minutes;
        private int _laps;

        private const float DressSec = 25f, DressAgainSec = 0.5f, RelicsSettleSec = 0.5f;
        private BuildDeck? _deck;
        private int _dressed;      // host: builds that every screen has shown
        private string[] _dress = new string[0];
        private bool _ownWorn;
        private float _dressAt;

        public SoakProof(IScenarioHost test, int minutes) : base(test, test.ScenarioName.StartsWith("soak-versus"))
        {
            _minutes = minutes;
            _bot.Everything = true;
            GuestClaims.BelieveAll = true; // the hands are not what a loadout allows
        }

        protected override IEnumerator After(string moment)
        {
            if (!Versus && moment == FaultPoints.MidLoad) yield return Dress();
        }

        private IEnumerator Dress()
        {
            if (_deck == null) _deck = new BuildDeck(Wardrobe.Seed, Guests + 1, Versus ? new List<RelicCard>() : Wardrobe.Relics(), Wardrobe.Outfits());
            var builds = _deck.Round(_laps);
            var hands = System.Array.ConvertAll(builds, build => Wardrobe.HandOf(build.Hand));
            string name = $"seed {Wardrobe.Seed}: {string.Join(" / ", builds.Select((build, slot) => Wardrobe.Describe(build, hands[slot])).ToArray())}";
            Test.Note("build-" + _laps, name);
            Wardrobe.KeepAll(true);
            if (!Versus)
                foreach (int slot in Party())
                {
                    Wardrobe.TakeOff(GameController.playerScripts[slot]);
                    Wardrobe.PutOn(GameController.playerScripts[slot], builds[slot].Relics);
                }
            yield return Wait(RelicsSettleSec);
            int number = _laps + 1;
            float until = Time.unscaledTime + DressSec;
            yield return Until("dressed", DressSec + 5f, () =>
            {
                // As they are now: sets have formed, and some relics have put others in their place.
                Say.Dress = $"{number}|{WhoDoes.Stands(Party(), _laps)}|" + string.Join("|", builds.Select((build, slot) =>
                    $"{build.Outfit};{hands[slot]};{Wardrobe.Carried(GameController.playerScripts[slot])}").ToArray());
                return Time.unscaledTime >= until || _me.Dressed == number && EveryGuest(guest => guest.Dressed == number);
            });
            Wardrobe.KeepAll(false);
            if (_me.Dressed == number && EveryGuest(guest => guest.Dressed == number)) _dressed++;
            else Test.Fail("dressed", $"not every screen showed the builds within {DressSec:F0} s: the host {_me.Dressed}, " +
                $"{string.Join(", ", LaneLink.Guests.Select(guest => $"slot {guest.Key} {guest.Value.Dressed}").ToArray())} of {number}; {name}");
        }

        // Every screen.
        protected override void EachFrame()
        {
            var orders = Test.IsHostRole ? Say : LaneLink.Host;
            if (orders == null || orders.Dress == "") return;
            string[] dress = orders.Dress.Split('|');
            if (_dress.Length == 0 || dress[0] != _dress[0]) _ownWorn = false;
            _dress = dress;
            if (!Versus) Wardrobe.KeepStanding(orders.Mode == BotMode.Fight ? int.Parse(dress[1]) : -1);
            int number = int.Parse(dress[0]);
            if (_me.Dressed == number || LoadingScreen.loading || Time.unscaledTime < _dressAt) return;
            _dressAt = Time.unscaledTime + DressAgainSec;
            bool all = true;
            for (int slot = 0; slot < dress.Length - 2; slot++)
            {
                Player? wizard = GameController.playerScripts[slot];
                if (!SessionLoadout.HasStarted(wizard)) return;
                string[] build = dress[slot + 2].Split(';');
                var hand = Wardrobe.Arcana(build[1]);
                if (slot == InputCapture.LocalSlot && !_ownWorn)
                {
                    Wardrobe.PutOnOwn(wizard!, build[0], hand);
                    _ownWorn = Wardrobe.Wears(wizard!, build[0], hand);
                }
                all &= Wardrobe.Wears(wizard!, build[0], hand) && Wardrobe.Carried(wizard!) == build[2];
            }
            if (all) _me.Dressed = number;
        }

        protected override IEnumerator Play()
        {
            float end = Time.unscaledTime + _minutes * 60f;
            Say.Settled = true;
            if (Versus) yield return Load(Arena.Scene);
            while (Time.unscaledTime < end)
            {
                if (Versus)
                {
                    yield return Bell();
                    yield return Dress();
                }
                yield return Versus ? Round(FightSec) : CoopLap(_laps);
                _laps++;
                Test.Note("lap", $"{_laps}: {Summary}");
            }
            yield return CheckSync();
        }

        private string Summary => $"{Loads} loads, {Rounds} rounds, {Buys} purchases, {Kills} script kills, " +
                                  $"{BotDamage} bot damage to enemies, {BotAttacks} own attacks, {Invariants.Breaches} broken invariants";

        protected override void Judge(bool isHost)
        {
            Decide("bot-fought", BotAttacks > 0, $"{BotAttacks} attacks by this copy's wizard");
            if (!isHost)
            {
                Decide("compared-all-along", SyncWatch.Compared >= _minutes * 60, $"{SyncWatch.Compared} comparisons with the host");
                Decide("checked", WasChecked, "final comparison with the host");
                return;
            }
            for (int slot = 0; slot <= Guests; slot++)
                Decide($"wizard-{slot}-hits", Blows.DamageBy[slot] > 0, $"{Blows.DamageBy[slot]} damage by the wizard of slot {slot}");
            Decide("builds", _laps > 0 && _dressed == _laps, $"{_dressed} of {_laps} were on every screen, seed {Wardrobe.Seed}");
            Decide("laps", _laps >= _minutes / LongestLapMinutes, $"{_laps} laps in {_minutes} minutes; {Summary}");
            if (Versus)
            {
                // Two that fall together win nothing, but that is the exception.
                Decide("rounds-won", RoundsWon * 2 >= Rounds, $"{RoundsWon} of {Rounds} rounds counted a win");
                return;
            }
            Decide("bought", Buys > 0, $"{Buys} purchases");
            Decide("bots-hit-enemies", BotDamage > 0, $"{BotDamage} damage");
        }

        private void Decide(string check, bool good, string detail)
        {
            if (good) Test.Pass(check, detail);
            else Test.Fail(check, detail);
        }
    }
}
#endif

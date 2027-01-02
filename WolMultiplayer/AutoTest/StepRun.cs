#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;
using Object = UnityEngine.Object;

namespace WolMultiplayer.AutoTest
{
    // A long scenario as a list of steps that all instances go through together (JourneyProof,
    // PlaythroughProof, VersusMatchProof). The host opens a step for everybody once all are done with
    // the one before (StageFile, so it works while a player is away). Every instance checks its own
    // screen; a check carries the name of its step. What the instances report about a step must be equal on all.
    // Two kinds of failure, and both make the run a FAIL: Wrong writes it down and the run goes on, so that one
    // run tells as much as possible; Fail ends the run, for what the steps to come cannot do without. A step
    // that takes too long ends the run too, unless it is marked as not needed.
    internal abstract class StepRun : IAutoTestScenario, IStepTable
    {
        protected sealed class Step
        {
            public readonly string Name;
            public readonly float Limit;
            public readonly Func<float, bool> Tick; // true once this instance is done; keeps being called
            // By the steps to come. This does not say that a step may fail: a run in which any step is late or wrong is a FAIL.
            // One that is not needed only lets the run go on, so that it also tells about the rest.
            public readonly bool Needed;

            public Step(string name, float limit, Func<float, bool> tick, bool needed = true)
            {
                Needed = needed;
                Name = name;
                Limit = limit;
                Tick = tick;
            }
        }

        protected const string TitleScene = "TitleScreen", HubScene = "Hub", RoomScene = "PlayerRoom";
        protected const string LobbyScene = "PvP", ArenaScene = "PvPArena";
        private const string Stop = "stop", Failed = "failed";

        private const float HostExtraSec = 5f;         // a guest reports its own failure first
        private const float HostSilentExtraSec = 60f;  // beyond the longest step
        private const float TapSec = 0.7f;
        protected const float Reach = WalkPlan.Reach;
        private const float StrikeRange = 1.5f;
        private const float RefereeSec = 0.5f;
        private const float SilenceSec = 8f;       // both sides notice the silence after 5 s
        private const float ReturnByHandSec = 25f;

        protected static int Players { get; private set; }
        // Slots without a wizard for now, because their player has left. That player goes along with the
        // steps and reports NotHere, which is not compared.
        protected static readonly HashSet<int> Absent = new HashSet<int>();
        protected const string NotHere = "not here";

        protected Step[] Steps = new Step[0]; // set by the constructor of the scenario
        protected readonly IScenarioHost _host;
        protected readonly bool _isHost;
        private readonly float _totalLimitSec;
        private readonly StageFile _stage;
        private readonly StageFile[] _done, _talks, _chosen;
        protected readonly SoakBot _bot = new SoakBot(versus: false) { AnswersPrompt = false };

        private int _at;
        private bool _begun;
        protected bool _stopped;
        private float _runStart;
        protected float _stepStart;
        private float _doneAt;
        protected bool _ownDone;
        protected string _report = "";
        private string _ownResult = ""; // what the others are told: step|report
        private readonly HashSet<string> _wrong = new HashSet<string>(); // in this step

        // Whole run.
        protected int _slot;
        protected int _loads;
        private float _nextDial;
        protected Dictionary<string, string> _saveAtStart = new Dictionary<string, string>();
        protected Dictionary<string, string> _saveInHub = new Dictionary<string, string>();
        protected string _ownSaveEntry = "";

        // Current step.
        protected int _loadsBefore;
        private float _since;
        protected bool _acted, _seen, _seenToo;
        protected float _seenAt;
        protected bool _returnedByHand; // this player's game did not reconnect by itself
        private Player? _wizardBefore;  // of the player who drops out, on the host
        private float _nextAct, _walkStart;
        private bool _carried;
        private readonly HashSet<int> _enemiesBefore = new HashSet<int>();

        // Scripted input, set anew by every tick.
        protected Vector2? _goal;
        protected string? _tap;
        protected bool _fights;  // the bot plays this wizard
        protected bool _strikes; // aims at the goal and stops within reach of a blow
        private string? _down;
        private float _nextTap;
        private readonly SimulatedHands? _hands; // by hand: these press buttons instead of the scripted input
        protected bool _swapHands; // the host has a controller and the guest keyboard and mouse, or the other way round

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        // files: a name for the files in which the instances meet.
        // byHand: everything goes the way of a real press, from a simulated device through the game's and the mod's own code.
        protected StepRun(IScenarioHost host, string files, int players, float totalLimitSec, bool byHand = false)
        {
            _host = host;
            _isHost = host.IsHostRole;
            Players = players;
            Absent.Clear();
            _totalLimitSec = totalLimitSec;
            _stage = new StageFile(files + "-step");
            _done = new StageFile[players];
            _talks = new StageFile[players];
            _chosen = new StageFile[players];
            for (int slot = 0; slot < players; slot++)
            {
                _done[slot] = new StageFile(files + "-done-" + slot);
                _talks[slot] = new StageFile(files + "-talk-" + slot);
                _chosen[slot] = new StageFile(files + "-chosen-" + slot);
            }
            if (_isHost)
            {
                _stage.Clear();
                foreach (StageFile file in _done.Concat(_talks).Concat(_chosen)) file.Clear();
            }

            DebugMarkers.Ensure(host.ScenarioName, _isHost ? "host" : "client");
            DebugMenu.godModeOn = true; // only read by the boss room: no speech
            SceneManager.sceneLoaded += OnSceneLoaded;
            if (byHand)
            {
                _hands = new SimulatedHands();
                return;
            }
            InputCapture.SetScriptedProvider(PollInput);
            ScriptedKeyboard.Apply();
        }

        // -- What a scenario may add ------------------------------------------------------------

        /// <summary>Those that can be played alone (run-autotest.ps1 -Cells). Null: none. The scenario then leaves the others out of Steps, on every screen alike.</summary>
        public virtual System.Func<System.Collections.Generic.IEnumerable<string>>? StepNames => null;
        public virtual string WhyNotOften => "";
        protected IScenarioHost Test => _host; // the name that it has in SoakSession

        protected string StepName => Steps[_at].Name;
        // This step answers its dialogues by itself.
        protected virtual bool TalksItself => false;
        // A guest without a connection ends the run, except here.
        protected virtual bool MayBeOffline => _at == Steps.Length - 1;
        // The run may unlock some.
        protected virtual bool NewOutfits => false;
        protected virtual void EveryFrame() { }
        // Before the save is looked at for the first time.
        protected virtual void BeforeRun() { }
        protected virtual void StepBegins() { }
        // At the end of the run, also of one that failed.
        protected virtual void CleanUp() { }

        // -- Input ------------------------------------------------------------------------------

        /// <summary>The host joins at a panel: by hand if the run is.</summary>
        protected F4HostBootstrapper Bootstrap(string checkName, int menuIndex)
        {
            var panel = new F4HostBootstrapper(_host, checkName, menuIndex);
            if (_hands != null) panel.PressConfirm = () => _tap = "Confirm";
            return panel;
        }

        private InputState PollInput()
        {
            _bot.Mode = _fights ? BotMode.Fight : BotMode.Idle;
            if (_fights || _bot.Holding) return _bot.Poll();
            var state = new InputState();
            Player? me = Wizard(_slot);
            if (_down != null)
            {
                state.ReleasedButtons.Add(_down);
                _down = null;
            }
            if (_goal != null && me != null)
            {
                // Where the host has this wizard, since the host decides who is close enough.
                Vector2 at = _isHost ? (Vector2)me.transform.position : PlayerStateSync.LastStreamPos[_slot];
                Vector2 to = _goal.Value - at;
                if (_strikes) state.AimVector = to.normalized;
                if (to.magnitude > (_strikes ? StrikeRange : Reach))
                {
                    state.MoveVector = to.normalized;
                    _nextTap = Time.unscaledTime + TapSec; // stands still before pressing anything
                    return state;
                }
            }
            if (_tap != null && state.ReleasedButtons.Count == 0 && Time.unscaledTime >= _nextTap)
            {
                _nextTap = Time.unscaledTime + TapSec;
                _down = _tap;
                state.PressedButtons.Add(_tap);
                state.HeldButtons.Add(_tap);
            }
            return state;
        }

        // The text of a sign closes when the wizard walks on; no button does that.
        protected static bool ReadsSign() => SceneThings.All<MuseumPlacard>()
            .Any(sign => (bool)AccessTools.Field(typeof(MuseumPlacard), "displayActive").GetValue(sign));

        // -- Steps ------------------------------------------------------------------------------

        public void Tick(float now)
        {
            if (_stopped || (_hands != null && !_hands.Ready())) return;
            if (!_begun) Begin(now);
            long from = System.Diagnostics.Stopwatch.GetTimestamp();
            EveryFrame();
            Took("every frame", ref from);

            if (!_isHost && _at > 0 && !NetManager.IsConnected && !MayBeOffline)
            {
                Fail("the connection to the host is gone");
                return;
            }
            Step step = Steps[_at];
            DebugMarkers.StatusText = "step=" + step.Name + (_ownDone ? " done" : "");
            _goal = null;
            _tap = null;
            _fights = _strikes = false;
            ScriptedKeyboard.Active = false;
            bool done;
            try { done = step.Tick(now); }
            catch (NotThereException e)
            {
                if (step.Needed) { Fail(e.Message); return; }
                Wrong(e.Message);
                done = true;
            }
            Took("step " + step.Name, ref from);
            if (_stopped) return;
            if (DialogManager.dialogInProgress && !TalksItself && !ReadsSign())
            {
                _goal = null;
                _tap = "Confirm";
            }

            if (!done && !_ownDone && now - _stepStart > step.Limit)
            {
                string late = $"not done within {step.Limit:F0}s";
                if (step.Needed) { Fail(late); return; }
                Wrong(late);
                done = true;
            }
            if (done && !_ownDone)
            {
                _ownDone = true;
                _doneAt = now;
                _ownResult = _at + "|" + _report;
                string? wrongPrompt = OwnPrompts.Wrong();
                if (wrongPrompt != null) Wrong(wrongPrompt);
                string unlike = SceneThings.UnlikeASearch();
                if (unlike != "") Wrong("SceneThings: " + unlike);
                if (OwnHud.AsksInVain()) Wrong("a join panel that is of no use here");
                string end = $"after {now - _stepStart:F1}s {_report}; {Describe()}";
                if (_wrong.Count > 0) _host.Note("went-on", $"{step.Name} {end}");
                else
                {
                    _host.Pass(step.Name, end);
                    Plugin.Log.LogInfo("[AUTOTEST-CAPTURE] label=" + step.Name);
                }
            }
            _hands?.Do(PollInput(), _slot == 0 == _swapHands, _strikes ? _goal : null);
            if (_ownDone) _done[_slot].Write(_ownResult);
            Took("input and result", ref from);
            if (_isHost) Lead(now, step);
            else Follow(now);
            Took("lead or follow", ref from);
            if (_cost.Look(now) is string slow) _host.Note("harness-slow", slow);
        }

        private readonly HarnessCost _cost = new HarnessCost(System.Diagnostics.Stopwatch.Frequency / 1000.0);

        private void Took(string part, ref long from)
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            _cost.Took(part, now - from);
            from = now;
        }

        private void Begin(float now)
        {
            _begun = true;
            _runStart = now;
            _stepStart = now;
            BeforeRun();
            _saveAtStart = Fields(SaveSandbox.Fingerprint());
            _host.Note("save-at-start", SaveSandbox.Fingerprint());
        }

        private void Next(int step, float now)
        {
            _at = step;
            _stepStart = now;
            _ownDone = false;
            _report = "";
            _loadsBefore = _loads;
            _since = -1f;
            _acted = _seen = _seenToo = _carried = _talked = false;
            _seenAt = _walkStart = -1f;
            _nextAct = 0f;
            _returnedByHand = false;
            _wizardBefore = null;
            _enemiesBefore.Clear();
            _wrong.Clear();
            StepBegins();
        }

        private void Lead(float now, Step step)
        {
            _stage.Write(_at.ToString());
            if (now - _runStart > _totalLimitSec)
            {
                Fail($"the whole run takes more than {_totalLimitSec:F0}s");
                return;
            }
            var missing = new List<string>();
            for (int slot = 1; slot < Players; slot++)
            {
                string text = _done[slot].Read();
                if (text == Failed)
                {
                    Fail($"slot {slot} failed, see its log");
                    return;
                }
                if (!text.StartsWith(_at + "|")) missing.Add("slot " + slot);
                else if (_ownDone && text != _ownResult && text != _at + "|" + NotHere) Wrong($"slot {slot} reports '{text}', the host '{_ownResult}'");
            }
            if (!_ownDone) return;
            if (missing.Count > 0)
            {
                if (now - _stepStart > step.Limit + HostExtraSec) Fail("not done: " + string.Join(", ", missing.ToArray()));
                return;
            }
            if (_at + 1 < Steps.Length)
            {
                Next(_at + 1, now);
                return;
            }
            _host.Pass("total-time", $"{now - _runStart:F0}s");
            End();
        }

        private void Follow(float now)
        {
            // Until this guest has joined, the file may be left over from an earlier run.
            if (_at == 0 && !_ownDone) return;
            string text = _stage.Read();
            if (text == Stop)
            {
                if (!_ownDone || _at < Steps.Length - 1) _host.Note("stopped", "the host ended the run in " + Steps[_at].Name);
                End();
            }
            else if (_ownDone && int.TryParse(text, out int step) && step == _at + 1) Next(step, now);
            else if (_ownDone && now - _doneAt > Steps.Max(s => s.Limit) + HostSilentExtraSec) Fail("done, but the host never went on");
        }

        // Once per step and text.
        protected void Wrong(string detail)
        {
            if (_stopped || !_wrong.Add(detail)) return;
            _host.Fail(Steps[_at].Name, $"{detail} {_report}; {Describe()}");
            if (_wrong.Count == 1) Plugin.Log.LogInfo("[AUTOTEST-CAPTURE] label=wrong-" + Steps[_at].Name);
        }

        protected void Fail(string detail)
        {
            _host.Fail(Steps[_at].Name, $"{detail} {_report}; {Describe()}");
            Plugin.Log.LogInfo("[AUTOTEST-CAPTURE] label=failed-" + Steps[_at].Name);
            if (!_isHost && _slot > 0) WriteLast(_done[_slot], Failed);
            End();
        }

        // There is no next tick to try again in when the file is being read.
        private static void WriteLast(StageFile file, string text)
        {
            for (int i = 0; i < 20 && file.Read() != text; i++)
            {
                file.Write(text);
                System.Threading.Thread.Sleep(5);
            }
        }

        protected void End()
        {
            _stopped = true;
            if (_isHost) WriteLast(_stage, Stop);
            _goal = null;
            _tap = null;
            _fights = false;
            _hands?.LetGo();
            CleanUp();
            if (_cost.Worst != "") _host.Note("harness-cost", _cost.Worst);
            SceneManager.sceneLoaded -= OnSceneLoaded;
            F4Patches.UnpatchAll();
            _host.Finish();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single) _loads++;
        }

        // True once the condition has held for this long without a break.
        protected bool Held(bool condition, float seconds, float now)
        {
            if (!condition) _since = -1f;
            else if (_since < 0f) _since = now;
            return condition && now - _since >= seconds;
        }

        // True once this has been the report for two seconds. The screens' reports must be the same.
        protected bool Steady(string text, float now)
        {
            bool same = text == _report;
            _report = text;
            return Held(same, 2f, now);
        }

        // Once per step, this long after its start.
        /// <summary>Guest: whether a portal inside the floor opened here in time. Late, the own wizard is seen flying to where it leads.</summary>
        protected void FollowsAtOnce()
        {
            if (!_isHost && !_ownDone && ExitPortalSync.LongestLook > LongestLookSec)
                Wrong($"followed the host into a portal only after {ExitPortalSync.LongestLook * 1000f:0} ms");
            ExitPortalSync.LongestLook = 0f;
        }

        private const float LongestLookSec = 0.2f; // some slow frames

        protected bool Once(float now, float wait)
        {
            if (_acted || now - _stepStart < wait) return false;
            return _acted = true;
        }

        protected bool Due(float now)
        {
            if (now < _nextAct) return false;
            _nextAct = now + RefereeSec;
            return true;
        }

        // -- What is on this screen ---------------------------------------------------------------

        protected static string SceneName => SceneManager.GetActiveScene().name;

        protected static Player? Wizard(int slot)
        {
            Player[] all = GameController.playerScripts;
            return all != null && slot >= 0 && slot < all.Length && all[slot] != null ? all[slot] : null;
        }

        protected static bool AllWizards(Func<Player, bool> check)
        {
            for (int slot = 0; slot < Players; slot++)
            {
                if (Absent.Contains(slot)) continue;
                Player? p = Wizard(slot);
                if (p == null || p.fsm == null || !check(p)) return false;
            }
            return true;
        }

        protected static bool Ready => !LoadingScreen.loading && AllWizards(p => true);

        protected static bool Dead(int slot)
        {
            Player? p = Wizard(slot);
            return p != null && p.fsm != null && p.IsDead;
        }

        // While a boss falls his health may already be that of his next form.
        protected static bool Falling(Boss boss) => boss.fsm.currentStateName == "Dead";

        protected static bool Paused(Player p) => (p.fsm.currentStateName ?? "").Contains("Paused");

        // Where the game takes the wizards away: they come only when the host has joined again (PumpRejoin).
        protected bool ArrivedWithoutWizards(string scene) => _loads > _loadsBefore && !LoadingScreen.loading && SceneName == scene;
        protected bool NewScene => _loads > _loadsBefore && Ready;
        protected bool Arrived(string scene) => NewScene && SceneName == scene;
        protected static bool OnFloor => NextLevelLoader.InTierScene(string.Empty);

        // Whoever was dead is up again on the next floor.
        protected bool ArrivedOnFloor() => NewScene && OnFloor && AllWizards(p => !p.IsDead);
        protected bool ArrivedAtBoss() => NewScene && SceneName.Contains("BossLevel") && AllWizards(p => !p.IsDead);

        protected static string LookOf(Player p) => p.outfitID + "/" + ScenarioGates.LoadoutOf(p);

        protected static string Looks() =>
            string.Join(" ", Enumerable.Range(0, Players).Where(slot => !Absent.Contains(slot)).Select(slot => LookOf(Wizard(slot)!)).ToArray());

        protected static string Describe()
        {
            string text = $"scene={SceneName} loading={LoadingScreen.loading} net={NetManager.State} time={Time.timeScale} " +
                          $"dialogue={(DialogManager.dialogInProgress ? DialogManager.currentDialogID : "none")} " +
                          $"duel={BossDuel.Current} runOver={Spectate.RunOver} worldPaused={PauseSync.WorldPaused}";
            for (int slot = 0; slot < Players; slot++)
            {
                Player? p = Wizard(slot);
                text += p == null ? $" s{slot}=none"
                    : $" s{slot}=({p.fsm?.currentStateName},{(Vector2)p.transform.position},menu={PauseSync.IsMenuOpen(slot)})";
            }
            return text;
        }

        // -- Helping along (host) -------------------------------------------------------------------

        protected static void Place(Player p, Vector2 spot) => HostPlaces.Put(p, spot);

        protected static AttackInfo Lethal() => new AttackInfo { skillID = "StepRun", damage = 9999, showDamageEffect = false };

        protected static void Fell(int slot)
        {
            Player? p = Wizard(slot);
            if (p == null || p.IsDead) return;
            p.health.CurrentHealthValue = 0; // the next floor looks at the health
            p.fsm.ChangeState("Dead", false);
        }

        // On every screen: a boss's ice lance drags along whoever is not protected on that screen.
        protected void KeepPartyUnhurt()
        {
            for (int slot = 0; slot < Players; slot++)
            {
                Player? p = Wizard(slot);
                if (p != null && p.health != null) p.health.invulnerable = true;
            }
        }

        // This player walks there and presses Interact, the others step out of the way: portals
        // listen to the first wizard in them. The host puts the walker close by, and right there if
        // something stood in its way.
        protected void WalkAndInteract(Vector2 spot, int walker, float now)
        {
            Player? own = Wizard(_slot);
            Player? p = Wizard(walker);
            if (p == null) return;
            float distance = ((Vector2)p.transform.position - spot).magnitude;
            var help = WalkPlan.Next(_slot == walker, _isHost, distance, _walkStart < 0f ? -1f : now - _walkStart, _carried, out bool walks);
            if (walks)
            {
                _goal = spot;
                _tap = "Interact";
            }
            else if (_slot != walker && own != null && ((Vector2)own.transform.position - spot).magnitude < WalkPlan.WalkUnits)
                _goal = spot + new Vector2(_slot == 0 ? -4f : 4f, -1f);

            if (!_isHost) return;
            if (_walkStart < 0f) _walkStart = now;
            if (help == WalkPlan.Help.PutNear) Place(p, spot + Vector2.down * WalkPlan.WalkUnits);
            if (help != WalkPlan.Help.PutThere) return;
            _carried = true;
            Place(p, spot);
            _host.Note("carried", $"slot {walker} did not get to {spot} on foot in {Steps[_at].Name}");
        }

        // Always true, so that a step can ask in the same line whether everybody has arrived.
        // arena: which of the lobby's doors.
        protected bool TakePortal(string target, int walker, float now, string arena = "")
        {
            if (_loads > _loadsBefore || LoadingScreen.loading) return true;
            NextLevelLoader? portal = PortalTo(target, arena);
            if (portal != null) WalkAndInteract(portal.transform.position, walker, now);
            return true;
        }

        // The portal in the hub that starts a run has no target; neither has the arena's default door.
        internal static NextLevelLoader? PortalTo(string target, string arena = "")
        {
            foreach (NextLevelLoader portal in SceneThings.All<NextLevelLoader>())
            {
                if (portal is PvpStageLoader stage)
                {
                    if (target == ArenaScene && ((string)AccessTools.Field(typeof(PvpStageLoader), "pvpRoomName").GetValue(stage) ?? "") == arena)
                        return portal;
                }
                else if ((string)AccessTools.Field(typeof(NextLevelLoader), "nextLevelName").GetValue(portal) == target) return portal;
            }
            return null;
        }

        // -- People who change the run ------------------------------------------------------------------

        private static readonly Vector2 InFrontOf = new Vector2(0f, -0.8f);

        // The one of this kind on this screen, or null: it is not there for a save that has not unlocked it.
        protected static Npc? Person(Type kind) => SceneThings.All<Npc>().FirstOrDefault(kind.IsInstanceOfType);

        // What the run has been given, for a step that asks in every frame. RunChoiceSync.InForce() searches the scene each time: run-people took 300 ms of each second for it.
        protected static byte InForce() => RunChoiceSync.InForce(SceneThings.All<LoopNpc>());

        // Also one who is not there for this save: the hub keeps the closed areas switched off, everybody at their place. Not a prefab.
        private static Npc? PersonElsewhere(Type kind)
        {
            bool Here(Npc npc) => npc.gameObject.scene.IsValid() && npc.gameObject.scene == SceneManager.GetActiveScene();
            if (_elsewhere != null && kind.IsInstanceOfType(_elsewhere) && Here(_elsewhere)) return _elsewhere;
            // A search of everything that is loaded: not in every frame for one who is not there at all.
            if (kind != _missing || Time.unscaledTime >= _nextSearch)
            {
                _missing = kind;
                _nextSearch = Time.unscaledTime + 0.25f;
                _elsewhere = Resources.FindObjectsOfTypeAll(kind).Cast<Npc>().FirstOrDefault(Here);
                return _elsewhere;
            }
            return null;
        }

        private static Npc? _elsewhere; // the last one asked for
        private static Type? _missing;
        private static float _nextSearch;

        // This player's wizard is put in front of somebody and answers yes to everything, until the talk is over.
        // The host moves it as well, as it decides who is near enough. True once the talk is over, on
        // every screen: whoever only looks on would else judge before anybody has asked.
        protected bool Talk(Type kind, int talker, float now)
        {
            Player? wizard = Wizard(talker);
            Npc? npc = Person(kind);
            string talk = _at + "|" + kind.Name;
            if (wizard == null || !(_isHost || _slot == talker)) return _slot == talker || _talks[talker].Read() == talk;
            // The talker waits until the host has put it there (below), also in front of somebody whom only the talker sees.
            if (npc == null && _slot != talker) npc = PersonElsewhere(kind);
            if (npc == null)
            {
                if (_slot == talker && now - _stepStart > 5f) Wrong($"there is no {kind.Name} on this screen");
                return _slot != talker && _talks[talker].Read() == talk;
            }
            Vector2 spot = (Vector2)npc.transform.position + InFrontOf;
            // The host first: a talker that goes there before it would stand elsewhere on every other screen.
            if (((Vector2)wizard.transform.position - spot).magnitude > Reach && !Paused(wizard)
                && (_isHost || ((Vector2)PlayerStateSync.LastStreamPos[talker] - spot).magnitude <= Reach) && Due(now)) Place(wizard, spot);
            if (_slot != talker) return _talks[talker].Read() == talk;
            // Not only paused: a portal inside the floor pauses everybody too, and takes them along.
            if (Paused(wizard) && Speaks(npc)) _talked = true;
            else if (!_talked && now - _stepStart > 2f) _tap = "Interact";
            bool over = _talked && !Paused(wizard) && !DialogManager.dialogInProgress;
            if (over) _talks[talker].Write(talk);
            return over;
        }

        private bool _talked;

        // From the press on, until the wizard leaves.
        private static bool Speaks(Npc npc) => (bool)AccessTools.Field(typeof(Npc), "isSpeaking").GetValue(npc);

        // -- Shared steps -----------------------------------------------------------------------

        protected bool Join(float now)
        {
            Dial(now);
            if (!F4Mesh.Joined(_isHost, Players - 1)) return false;
            _slot = InputCapture.LocalSlot;
            return true;
        }

        protected void Dial(float now)
        {
            if (NetManager.State != ConnectionState.Idle || now < _nextDial) return;
            _nextDial = now + 5f;
            F4Mesh.StartOurRole(_isHost);
        }

        // The friend's connection breaks and the mod brings it back; the host keeps the wizard meanwhile.
        // True once the friend is connected again. On its screen the scene may still have to come.
        protected bool DropAndReconnect(float now, int friend)
        {
            if (_slot == friend)
            {
                if (Once(now, 2f))
                {
                    // Cut off, this screen cannot show what the host shows. It records again when back.
                    WolMultiplayer.Diagnostics.SyncRecorder.EndFile(forGood: false);
                    _host.Note("dropped", F4HardDrop.Execute());
                    _seenAt = now;
                }
                if (!_acted) return false;
                // Only if the mod does not reconnect by itself.
                if (now - _seenAt > ReturnByHandSec && NetManager.State == ConnectionState.Idle)
                {
                    if (!_returnedByHand) Wrong("did not reconnect by itself"); // the run goes on, to see the rest
                    _returnedByHand = true;
                    Dial(now);
                }
                if (_loads == _loadsBefore || !F4Mesh.Joined(false, 0)) return false;
                if (NetManager.OwnSlot != friend) { Fail($"came back as slot {NetManager.OwnSlot}"); return false; }
                return true;
            }
            if (!_isHost) return now - _stepStart >= 2f * SilenceSec;
            if (_wizardBefore == null) _wizardBefore = Wizard(friend);
            if (Departures.IsAway(friend)) _seen = true;
            if (Wizard(friend) != _wizardBefore) { Fail("the wizard was not kept for the player who dropped"); return false; }
            return _seen && NetManager.IsSlotConnected(friend);
        }

        // Every reset of the arena removes the wizards. The guests' come back by themselves.
        protected void HostJoinsAgain(F4HostBootstrapper panel, float now)
        {
            if (!panel.PumpRejoin(now)) End();
        }

        protected static string BasicOf(Player p) => ScenarioGates.LoadoutOf(p).Split('|')[0];

        // The same shelf on every screen. The goods arrive a moment after the floor.
        protected static ItemStoreItem? RelicForSale(int buyer, int gold) =>
            SceneThings.All<StoreItem>().OfType<ItemStoreItem>().Where(shelf => Buyable(shelf, gold) && CarriedAs(Wizard(buyer)!, shelf.ID) == "" && !Wardrobe.IsRuledOut(Wizard(buyer)!, shelf.ID))
                .OrderBy(s => s.transform.position.y).ThenBy(s => s.transform.position.x).FirstOrDefault();

        // Two relics of a group become one as soon as the second is bought, so the bag alone does not say it.
        protected static string CarriedAs(Player wizard, string relic)
        {
            var bag = wizard.inventory.itemDict;
            return RelicSweepPlan.CarriedAs(relic, bag.Keys, id => RunRestore.PartsOf(bag[id])?.itemDict.Keys.ToArray() ?? new string[0], ItemRecipe.recipes);
        }

        /// <summary>Whether every screen has chosen this one, each by itself. Only then may it be bought: a game that began the step seconds later found the shelf sold, chose another relic
        /// and waited for that until the end of the step (playthrough-air 2026-12-29_21-23-36, 873.4 s).</summary>
        protected bool AllChose(string what)
        {
            string own = _at + "|" + what;
            _chosen[_slot].Write(own);
            bool all = true;
            for (int slot = 0; slot < Players; slot++)
            {
                if (slot == _slot || Absent.Contains(slot)) continue;
                string its = _chosen[slot].Read();
                if (its == own) continue;
                all = false;
                if (its.StartsWith(_at + "|", StringComparison.Ordinal)) Wrong($"slot {slot} chose '{its}', this screen '{own}'");
            }
            return all;
        }

        // Host and buyer both move the wizard: it is predicted on its own screen, and what the host does
        // alone to one that stands close by does not count. The host first, as in Talk.
        protected void BuyFrom(StoreItem shelf, int buyer, float now)
        {
            Player? wizard = Wizard(buyer);
            if (wizard == null || !(_isHost || _slot == buyer)) return;
            Vector2 spot = shelf.promptTrigger.bounds.center;
            if (!shelf.promptTrigger.OverlapPoint(wizard.transform.position))
            {
                if ((_isHost || shelf.promptTrigger.OverlapPoint(PlayerStateSync.LastStreamPos[buyer])) && Due(now)) Place(wizard, spot);
            }
            else if (_slot == buyer && now - _stepStart > 4f) _tap = "Interact";
        }

        // Without the relics that would change the steps to come: getting up alone, and no duel. Without those that cost
        // nothing (a room with cursed relics gives one of five away): they are no purchase, and no gold goes.
        private static bool Buyable(ItemStoreItem shelf, int gold) =>
            !shelf.usePlatinumCost && shelf.Cost > 0 && shelf.Cost <= gold && shelf.promptTrigger != null
            && LootManager.completeItemDict.TryGetValue(shelf.ID ?? "", out Item item)
            && !(item is ResurrectItem) && shelf.ID != BuffWithFriendship.staticID;

        // One player calls the floor's guardian from the exit room. Its death opens the portal. With
        // bots the wizards fight it for that time, else they only look at it.
        protected bool Guardian(float now, int caller, float fightSec, bool bots)
        {
            KeepPartyUnhurt();
            var circle = MiniBossActivationCircle.currentMiniBossActivationCircle;
            if (circle == null || !Ready) return false;
            Vector2 spot = circle.transform.position;
            bool portal = SceneThings.All<ExitPortal>().Any();
            if (!SurvivalRoomSync.Called(circle))
            {
                if (portal) Wrong("there is an exit portal before the guardian was called");
                foreach (var pair in EnemyStateSync.SnapshotIds()) _enemiesBefore.Add(pair.Key);
                if (_isHost && Once(now, 1f))
                    for (int slot = 0; slot < Players; slot++)
                        if (!Dead(slot)) Place(Wizard(slot)!, spot + new Vector2(2f * (slot == 0 ? -1 : slot - 1), -3.5f));
                if (now - _stepStart > 2f) WalkAndInteract(spot, caller, now);
                return false;
            }

            var guards = EnemyStateSync.SnapshotIds().Where(pair => !_enemiesBefore.Contains(pair.Key) && pair.Value != null
                && pair.Value.health != null && pair.Value.health.CurrentHealthValue > 0).Select(pair => pair.Value).ToList();
            if (guards.Count > 0 && !_seen)
            {
                _seen = true;
                _seenAt = now;
            }
            _fights = bots && guards.Count > 0;
            if (_isHost && _seen && now - _seenAt > fightSec && Due(now))
                foreach (Enemy guard in guards.Where(g => g.gameObject.activeInHierarchy)) guard.health.TakeDamage(Lethal()); // no attack hits one that a card still brings
            if (portal && !_seen) Wrong("the exit portal opened, but no guardian was seen here");
            return portal;
        }

        // Through the exit portal, and through the summary that follows on the host's screen.
        protected bool LeaveFloor(float now, int walker)
        {
            if (_loads > _loadsBefore || LoadingScreen.loading) return true;
            KeepPartyUnhurt();
            LevelSummary summary = GameController.levelSummary;
            if (summary != null && (bool)AccessTools.Field(typeof(LevelSummary), "activated").GetValue(summary))
            {
                if (!_seen)
                {
                    _seen = true;
                    _seenAt = now;
                }
                if (_isHost && now - _seenAt > 2f)
                {
                    ScriptedKeyboard.Active = true;
                    _tap = "Confirm";
                }
                return true;
            }
            var portal = SceneThings.All<ExitPortal>().FirstOrDefault();
            var loader = portal != null ? portal.GetComponentInChildren<NextLevelLoader>() : null;
            if (loader != null) WalkAndInteract(loader.transform.position, walker, now);
            return true;
        }

        // Null until his entrance is over.
        protected static Boss? FightingBoss(BossRoomEventHandler room) =>
            (bool)AccessTools.Field(typeof(BossRoomEventHandler), "bossSpawned").GetValue(room)
                ? AccessTools.Field(typeof(BossRoomEventHandler), "boss").GetValue(room) as Boss : null;

        protected void WalkIntoBossRoom(BossRoomEventHandler room)
        {
            var trigger = room.GetComponent<Collider2D>();
            // Not along the middle: something round stands there, and who walks exactly at its centre is stuck.
            if (trigger != null && trigger.enabled) _goal = trigger.bounds.center + 2f * Vector3.right;
        }

        protected static string Relics(Player p) =>
            string.Join(",", p.inventory.itemDict.Keys.OrderBy(id => id, StringComparer.Ordinal).ToArray());

        protected static string Score => string.Join("-", Arena.Wins().Select(wins => wins.ToString()).ToArray());

        // The own loadout is saved, nothing of the friends is.
        protected bool CheckSaves(float now)
        {
            // Without the own wizard the game has nothing to save.
            if (_ownDone || SessionLoadout.OwnWizard() == null) return _ownDone;
            GameDataManager.Save(true, true);
            CompareSave();
            return true;
        }

        // What is on the disk.
        protected void CompareSave()
        {
            string line = SaveSandbox.ReloadFromDisk();
            _host.Note("save-at-end", line);
            var end = Fields(line);
            var wrong = new List<string>();
            Compare(wrong, "p0", _ownSaveEntry, end);
            Compare(wrong, "p1", _saveAtStart["p1"], end);
            foreach (string entry in new[] { "p2", "p3" })
                if (end.ContainsKey(entry)) wrong.Add($"the file has {entry}, which the game without the mod does not know (SaveShape)");
            Compare(wrong, "tutorialCleared", _saveInHub["tutorialCleared"], end);
            if (!NewOutfits) Compare(wrong, "outfits", _saveInHub["outfits"], end);
            if (int.Parse(end["platinum"]) < int.Parse(_saveInHub["platinum"]))
                wrong.Add($"platinum went from {_saveInHub["platinum"]} to {end["platinum"]}");
            if (wrong.Count > 0) Wrong(string.Join("; ", wrong.ToArray()));
        }

        private static void Compare(List<string> wrong, string field, string expected, Dictionary<string, string> actual)
        {
            if (actual[field] != expected) wrong.Add($"{field} is {actual[field]}, expected {expected}");
        }

        protected static Dictionary<string, string> Fields(string line) =>
            line.Split(' ').Where(part => part.IndexOf('=') > 0)
                .ToDictionary(part => part.Substring(0, part.IndexOf('=')), part => part.Substring(part.IndexOf('=') + 1));

        // The wizards still stand there after it, and the display must stay the own one's: LayoutWatch looks at the bars,
        // for which something has to be wrong for a second. Without the fix (NetManager.LocalSlot falls back to host 0,
        // guest 1 as soon as OwnSlot is -1) this fails for the third and fourth player.
        protected bool Leave(float now)
        {
            if (_isHost) return NetManager.PeerSlotCount == 0 && NetManager.State == ConnectionState.Hosting;
            if (Once(now, _slot * 2f))
            {
                NetManager.OrderlyExit();
                NetManager.Disconnect();
            }
            if (_acted && InputCapture.LocalSlot != _slot)
                Wrong($"after leaving, the display takes wizard {InputCapture.LocalSlot} for the own one, which is {_slot}");
            // Nothing may ask to join in the arena that is left behind.
            return Held(_acted && NetManager.State == ConnectionState.Idle, 2f, now);
        }
    }
}
#endif

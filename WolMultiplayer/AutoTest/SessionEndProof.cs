#if DEBUG
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // How a session ends or goes on for a guest (2 instances, or 3 where it says so). All begin in the hub.
    //   reconnect-auto     the guest's line drops: "Reconnecting...", then back in its place by itself
    //   reconnect-give-up  the host falls silent: the guest tries, gives up and reads why
    //   host-leaves        the host leaves: the guest reads it at the title screen, does not try to
    //                      reconnect, and the platinum earned before is on its disk
    //   host-leaves-summary  the same while the host's level summary holds both games: it closes and the guest's game runs again
    //   guest-leaves       the guest goes to the title screen as from the pause menu: it has left, its
    //                      wizard goes with it, the host reads that it left (not that the line dropped
    //                      or that the place is kept), and somebody else can have the place at once.
    //                      Nothing of the session stays: waiting loot, enemies, the camera without limits
    //   guest-leaves-3p    the same, and the guest who stays reads the same notice on its own screen
    //   host-quits (3)     the host chooses Quit in the pause menu, which kills its game: the guests
    //                      know at once, as in host-leaves, and the host's save on the disk is whole
    //                      It stands at the trophies of the hub then. question-stays: "Are you sure?" waits for the answer. Without the fix (MenuQuestion.cs)
    //                      the trophy shelf takes it away at once, as it did when the broom swept by there
    //   host-leaves-tcp, host-quits-tcp (3)   the same over TCP, and each guest is behind with reading as the host goes (SlowReader). It still reads
    //                      that the host left. Without the fix (TcpTransport.Send notes the goodbye) its line just ends, and it dials for the whole Rejoin Time
    //   run-over-wait      after a lost run the guest confirms the summary, several times: it stays and
    //                      says that the guest waits, until the host moves everybody on; its pause menu opens on top of the summary, and the line ends inside the screen.
    //                      Then the next run of the same evening: own room, hub, portal, first floor, one fight.
    //                      It begins as the first one, with nothing of the lost run, on every screen.
    //                      Each save holds only the own deeds and the group's (SaveLedger)
    // At the end of host-leaves, host-leaves-summary, run-over-wait, and for the guest of reconnect-give-up and host-quits, back at the title screen:
    //   nothing-left-behind   the statics of the mod are as before the session, but for those in SessionResidue.Harmless. Without the fix: in
    //                      RunNumbersSync.OnSessionEnd leave out "_hostCleared = null;" (on the guest)
    [Scenario("reconnect-auto", (int)Case.Reconnect)]
    [Scenario("reconnect-give-up", (int)Case.GiveUp)]
    [Scenario("host-leaves", (int)Case.HostLeaves)]
    [Scenario("host-leaves-tcp", (int)Case.HostLeaves)]
    [Scenario("host-leaves-summary", (int)Case.HostLeaves)]
    [Scenario("guest-leaves", (int)Case.GuestLeaves)]
    [Scenario("guest-leaves-3p", (int)Case.GuestLeaves)]
    [Scenario("host-quits", (int)Case.HostQuits)]
    [Scenario("host-quits-tcp", (int)Case.HostQuits)]
    [Scenario("run-over-wait", (int)Case.RunOver)]
    internal sealed class SessionEndProof : IAutoTestScenario
    {
        private enum Case { Reconnect, GiveUp, HostLeaves, HostQuits, GuestLeaves, RunOver }
        private enum Step { Boot, Join, Hub, Ready, Act, Watch, Back, Floor, Fall, Summary, OwnRoom, RunPortal, Fight, NewFriend, Hold, Title, Done }

        private const byte GraceSetting = 8;
        private const int LongGrace = 60, ShortGrace = 15;
        private const string FloorScene = "Ice";
        private const int Earned = 7;
        private const float LimitSec = 210f, StepSec = 90f;
        private const float DialSec = 5f, SettleSec = 5f, TapSec = 0.8f;
        private const float StaySec = 5f; // no reconnecting may start in this time
        private const float GoneSec = 5f;  // far less than the rejoin time
        private const int AtOnceMs = 1500; // a silent host is only given up after 5 s
        private const int Presses = 3;     // of the guest, on the host's open summary
        private const int LostGold = 77;   // of the first run
        private const float FightSec = 8f, FightTapSec = 0.4f;
        private const float HoldBeforeSec = 0.5f, BehindSec = 0.2f; // the guests stop reading so long before the host goes, and read on so long after
        private const string Go = "go", GoesSoon = "goes-soon", Goes = "goes", MenuShown = "menu-shown", HostConfirms = "host-confirms";

        private readonly IScenarioHost _host;
        private readonly Case _case;
        private readonly F4HostBootstrapper _boot;
        private readonly HubRendezvous _hubReady = new HubRendezvous(Guests);
        private readonly StageFile _file = new StageFile("session-end");
        private readonly StageFile _quit = new StageFile("session-end-quit"); // when, which save file, what is in it
        private PauseMenuChoice? _menu;
        private const float TrophiesSec = 1f, ThinksSec = 0.5f;
        private float _trophiesAt = -1f, _askedAt = -1f; // host-quits, host: it was put in front of the trophies; the menu asked
        private int _keptBefore;

        private static readonly FieldInfo NextDial = AccessTools.Field(typeof(ReconnectFlow), "_nextDial");

        private Step _step = Step.Boot;
        private float _pictureTaken, _pressSeen;
        private float _start, _nextDial, _nextTap;
        private int _graceBefore, _platinum;
        private string? _tapped;
        private int _guestPresses;
        private bool _acted, _seen, _left, _watched;
        private bool _presses, _resumed;  // the guest chooses Resume while the summary waits
        private float _menuAt;
        private bool _stays; // guest-leaves-3p: the guest who does not leave
        private Player? _wizard;
        private SaveLedger? _ledger;
        private readonly TitleTwice? _title;
        private SlowReader? _slow;         // over TCP, guest
        private float _soonAt = -1f, _wentAt = -1f; // over TCP: the host said that it goes soon; the guest saw that it went
        private int _enemies;              // on the floor of the second run

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public SessionEndProof(IScenarioHost host, int arg)
        {
            _host = host;
            _case = (Case)arg;
            _boot = new F4HostBootstrapper(host, "hub");
            if (_case == Case.HostLeaves || _case == Case.RunOver || !IsHost && (_case == Case.GiveUp || Quits)) _title = new TitleTwice();
            DebugMarkers.Ensure(host.ScenarioName, IsHost ? "host" : "client");
            F4Notices.Apply();
            if (IsHost)
            {
                _file.Clear();
                _quit.Clear();
                _graceBefore = Settings.GetInt(GraceSetting);
                Settings.Set(GraceSetting, _case == Case.GiveUp ? ShortGrace : LongGrace);
            }
            InputCapture.SetScriptedProvider(Script);
        }

        private bool IsHost => _host.IsHostRole;
        private static int Guests => Plugin.AutoTestExpectedClients.Value;
        private bool Quits => _case == Case.HostQuits;
        private bool OverTcp => _host.ScenarioName.EndsWith("-tcp");
        private bool WithSummary => _host.ScenarioName == "host-leaves-summary";
        private static bool SummaryOpen => GameController.levelSummary != null && GameController.levelSummary.activated;
        private static long ClockMs => System.DateTime.UtcNow.Ticks / System.TimeSpan.TicksPerMillisecond;
        private static string Scene => SceneManager.GetActiveScene().name;
        private static bool AtTitle => Scene == "TitleScreen" && !LoadingScreen.loading;
        private static bool InHub => Scene == ScenarioGates.HubScene && !LoadingScreen.loading;
        private static Player? Wizard(int slot) => GameController.playerScripts?[slot];
        private static bool AllWizards
        {
            get
            {
                for (int slot = 0; slot <= Guests; slot++) if (Wizard(slot) == null) return false;
                return true;
            }
        }

        private InputState Script()
        {
            var state = new InputState();
            if (!IsHost && _step == Step.Ready) { _hubReady.Beat(state); return state; }
            // The host waits: for the guest's picture, and for its presses, which must not count.
            bool confirm = _step == Step.Summary && !GameUI.pauseMenu.paused && (IsHost ? _file.Read() == HostConfirms : _resumed);
            if (_tapped != null)
            {
                state.ReleasedButtons.Add(_tapped);
                _tapped = null;
            }
            else if (_presses)
            {
                _presses = false;
                Press(state, "Confirm");
            }
            else if ((_step == Step.OwnRoom || _step == Step.RunPortal) && IsHost && _acted && !LoadingScreen.loading && Time.unscaledTime >= _nextTap)
            {
                _nextTap = Time.unscaledTime + TapSec;
                Press(state, "Interact");
            }
            else if (_step == Step.Fight)
            {
                Player? own = Wizard(InputCapture.LocalSlot);
                Entity? enemy = own != null ? NearestEnemy(own.transform.position) : null;
                if (enemy == null) return state;
                state.AimVector = ((Vector2)(enemy.transform.position - own!.transform.position)).normalized;
                if (Time.unscaledTime < _nextTap) return state;
                _nextTap = Time.unscaledTime + FightTapSec;
                Press(state, "Skill0");
            }
            else if (confirm && Scene == FloorScene && Time.unscaledTime >= _nextTap)
            {
                _nextTap = Time.unscaledTime + TapSec;
                Press(state, "Confirm");
            }
            return state;
        }

        private void Press(InputState state, string button)
        {
            _tapped = button;
            state.PressedButtons.Add(button);
            state.HeldButtons.Add(button);
        }

        public void Tick(float now)
        {
            DebugMarkers.StatusText = $"{_case} step={_step}";
            _ledger?.Watch();
            _title?.Watch();
            if (!IsHost && OverTcp) ReadLate(now);
            if (!IsHost && WithSummary && SummaryOpen && Time.timeScale == 0f) _seen = true;
            switch (_step)
            {
                case Step.Boot:
                    if (_title != null && !_title.LooksBefore()) { Limit("title-before", now, StepSec); return; }
                    // Before it dials: as soon as the patches are in, the camera of a session is free, however long the way into the host's game takes (guest-leaves-3p 2026-12-30_18-14-46).
                    if (!IsHost)
                    {
                        if (GameController.cameraController == null) { Limit("camera-before", now, StepSec); return; }
                        _limits = CameraLimits();
                    }
                    if (NetManager.State == ConnectionState.Idle) F4Mesh.StartOurRole(IsHost);
                    Enter(Step.Join, now);
                    break;
                case Step.Join:
                    if (!IsHost && NetManager.State == ConnectionState.Idle && now >= _nextDial)
                    {
                        _nextDial = now + DialSec;
                        NetManager.StartClient(Plugin.HostIP.Value);
                    }
                    Await("joined", F4Mesh.Joined(IsHost, Guests), Step.Hub, now, LimitSec);
                    break;
                case Step.Hub:
                    if (IsHost && !_watched) { _watched = true; SetDownWatch.Arm(); } // not earlier: patching wizards before the game's data is there breaks them
                    if (IsHost && _boot.Pump(now) == F4HostBootstrapper.Status.Failed) { Finish(); return; }
                    if (!InHub || !AllWizards) { Limit("hub", now, LimitSec); return; }
                    Gate gate = ScenarioGates.PollHub(_host, now, Finish);
                    if (gate == Gate.Open) Enter(Step.Ready, now);
                    break;
                case Step.Ready: TickReady(now); break;
                case Step.Act: TickAct(now); break;
                case Step.Watch: if (IsHost) HostWatch(now); else GuestWatch(now); break;
                case Step.Back: TickBack(now); break;
                case Step.Floor:
                    if (IsHost && !_acted) { _acted = true; GameController.LoadLevel(FloorScene); }
                    Await("floor", Scene == FloorScene && !LoadingScreen.loading && AllWizards, Step.Fall, now, StepSec);
                    break;
                case Step.Fall:
                    if (IsHost && !_acted && now - _start > 2f * SettleSec)
                    {
                        _acted = true;
                        Player.goldWallet.Deposit(LostGold);
                        for (int slot = 0; slot < 2; slot++)
                        {
                            Wizard(slot)!.health.CurrentHealthValue = 0;
                            Wizard(slot)!.fsm.ChangeState("Dead", false);
                        }
                    }
                    Await("run-over", Spectate.RunOver, Step.Summary, now, StepSec);
                    break;
                case Step.Summary:
                    if (!IsHost && !_resumed && Scene == FloorScene) ResumeOverSummary(now);
                    if (!IsHost && RunOverWait.Waiting && !_seen)
                    {
                        _seen = true;
                        Check("waits-for-host", Scene == FloorScene && NetManager.IsConnected, "the summary stays open");
                        Picture.Take("waiting-for-host");
                        _pictureTaken = now + Picture.HoldSec;
                    }
                    if (!IsHost && _seen && Scene == FloorScene) ShowMenuOnSummary(now);
                    if (IsHost) WatchGuestPresses(now);
                    if (InHub) Check("host-decides", _file.Read() == HostConfirms, "nobody moved on before the host confirmed");
                    if (InHub && !IsHost) Check("wait-over", _seen && !RunOverWait.Waiting, $"waited={_seen}");
                    Await("back-in-hub", InHub, Step.OwnRoom, now, StepSec);
                    break;
                case Step.OwnRoom:
                    // The game has taken the wizards away; they come when the host joins again.
                    if (!_boot.PumpRejoin(now)) { Finish(); return; }
                    TakePortal("Hub", now);
                    Await("to-the-hub", Scene == "Hub" && !LoadingScreen.loading && AllWizards, Step.RunPortal, now, StepSec);
                    break;
                case Step.RunPortal:
                    TakePortal("", now);
                    bool begun = NextLevelLoader.InTierScene(string.Empty) && !LoadingScreen.loading && AllWizards && NearestEnemy(Vector2.zero) != null;
                    if (begun) CheckNewRun();
                    Await("second-run", begun, Step.Fight, now, StepSec);
                    break;
                case Step.Fight: TickFight(now); break;
                case Step.NewFriend: TickNewFriend(now); break;
                case Step.Hold:
                    if (now - _start <= SettleSec) break;
                    if (IsHost) Check("set-down-apart", SetDownWatch.Wrong == "" && SetDownWatch.Joined > 0 && (_case != Case.RunOver || SetDownWatch.Begun > 0), $"{SetDownWatch.Joined} times joined, {SetDownWatch.Begun} levels begun;{SetDownWatch.Wrong}");
                    if (_ledger != null)
                    {
                        string foreign = _ledger.Judge(_host);
                        Check("save-ledger", foreign == "", foreign == "" ? "only own deeds and the group's" : foreign);
                    }
                    if (_title != null) Enter(Step.Title, now);
                    else Finish();
                    break;
                case Step.Title: TickTitle(now); break;
            }
        }

        // ---- the run after a lost one ----

        // The host's wizard stands at the portal and presses Interact (Script).
        private void TakePortal(string target, float now)
        {
            if (!IsHost || LoadingScreen.loading || now - _start < SettleSec || !AllWizards) return;
            NextLevelLoader? portal = StepRun.PortalTo(target);
            if (portal == null || _acted) return;
            _acted = true;
            HostPlaces.Put(Wizard(0)!, portal.transform.position);
        }

        private static Entity? NearestEnemy(Vector2 from)
        {
            Entity? nearest = null;
            foreach (Entity enemy in SoakSession.LivingEnemies())
                if (nearest == null || Vector2.Distance(enemy.transform.position, from) < Vector2.Distance(nearest.transform.position, from)) nearest = enemy;
            return nearest;
        }

        private void CheckNewRun()
        {
            string wrong = "";
            if (GameController.tierCount != 0 || GameController.stageCount != 1) wrong += $" tier {GameController.tierCount} stage {GameController.stageCount}";
            if (Player.goldWallet.balance >= LostGold) wrong += $" gold {Player.goldWallet.balance}";
            for (int slot = 0; slot <= Guests; slot++)
            {
                Player wizard = Wizard(slot)!;
                float health = wizard.health.CurrentHealthValue, full = wizard.health.healthStat.ModifiedValue;
                if (wizard.IsDead || health < full) wrong += $" wizard {slot} has {health} of {full} health";
            }
            Check("nothing-left-of-the-lost-run", wrong == "" && !Spectate.RunOver && !RunOverWait.Waiting, wrong == "" ? "the run begins anew" : wrong);
        }

        // Both hit the nearest enemy; the host ends it if they do not. The comparison of the screens judges the rest.
        private void TickFight(float now)
        {
            int living = 0;
            foreach (Entity _ in SoakSession.LivingEnemies()) living++;
            if (!_acted)
            {
                _acted = true;
                _enemies = living;
                Entity? first = NearestEnemy(Wizard(0)!.transform.position);
                if (IsHost && first != null)
                    for (int slot = 0; slot <= Guests; slot++) HostPlaces.Put(Wizard(slot)!, first.transform.position + new Vector3(slot == 0 ? -1.2f : 1.2f, 0f));
            }
            if (IsHost && now - _start > FightSec && living >= _enemies)
                NearestEnemy(Wizard(0)!.transform.position)?.health.TakeDamage(new AttackInfo { skillID = "SecondRunTest", damage = 9999 });
            Await("enemy-falls", living < _enemies && now - _start > FightSec, Step.Hold, now, StepSec);
        }

        private void TickReady(float now)
        {
            if (IsHost)
            {
                Gate gate = _hubReady.Poll(_host, now - _start);
                if (gate == Gate.Failed) { Restore(); _step = Step.Done; }
                if (gate != Gate.Open) return;
                _file.Write(Go);
                _wizard = Wizard(1);
            }
            else if (_file.Read() != Go) { Limit("started", now, StepSec); return; }
            _stays = !IsHost && _case == Case.GuestLeaves && NetManager.OwnSlot != 1;
            if (_case == Case.RunOver) _ledger = new SaveLedger(gifts: 0);
            Enter(_case == Case.RunOver ? Step.Floor : Step.Act, now);
        }

        // Host: every guest has stopped reading by now.
        private bool GuestsAreBehind(float now)
        {
            if (!OverTcp) return true;
            if (_soonAt < 0f)
            {
                Check("over-tcp", !NetManager.UsingUdp, $"udp={NetManager.UsingUdp}");
                _soonAt = now;
                _file.Write(GoesSoon);
            }
            if (now - _soonAt < HoldBeforeSec) return false;
            _file.Write(Goes);
            return true;
        }

        // Guest: its game goes on, only the network thread stands still, from just before the host goes until a little after that.
        private void ReadLate(float now)
        {
            string stage = _file.Read();
            if (_slow == null)
            {
                if (stage == GoesSoon && NetManager.IsConnected) _slow = new SlowReader();
                return;
            }
            if (stage != Goes) return;
            if (_wentAt < 0f) _wentAt = now;
            if (now - _wentAt >= BehindSec) _slow.LetGo();
        }

        private void TickAct(float now)
        {
            if (!IsHost && (_case == Case.HostLeaves || Quits) && !_acted)
            {
                _acted = true;
                _platinum = Player.platWallet.balance + Earned;
                Player.platWallet.Deposit(Earned);
            }
            if (IsHost && WithSummary && !_acted)
            {
                _acted = true;
                GameController.levelSummary.Activate(string.Empty);
            }
            if (now - _start < SettleSec) return;

            if (IsHost && Quits) { QuitByMenu(now); return; }
            if (IsHost && _case == Case.HostLeaves && !GuestsAreBehind(now)) return;
            if (IsHost && _case == Case.GiveUp) _host.Note("silent", F4HardDrop.Execute());
            else if (IsHost && _case == Case.HostLeaves) Check("quit-says-goodbye", SayGoodbyeAsOnQuit(), "the goodbye runs before the game's own Quit");
            else if (!IsHost && _case == Case.Reconnect) _host.Note("dropped", F4HardDrop.Execute());
            else if (!IsHost && _case == Case.GuestLeaves && !_stays)
            {
                LeaveTraces();
                GameController.LoadLevel("TitleScreen");
            }
            Enter(Step.Watch, now);
        }

        // ---- host ----

        // The host stands at the trophies of the hub, whose shelf closes its list behind the open menu, and thinks about the answer for a moment.
        private bool StandsAtTrophies(float now)
        {
            if (_trophiesAt < 0f)
            {
                var shelf = SceneThings.One<TrophyShelf>();
                if (shelf == null || !(Ground.Inside(shelf) is Vector2 front)) { Abort("question-stays", "no place in front of the trophies was found"); return false; }
                Vector2 at = HostPlaces.Put(Wizard(0)!, front);
                _host.Note("at-trophies", $"{at}, looks {Wizard(0)!.facingDirection}");
                _trophiesAt = now;
            }
            return now - _trophiesAt >= TrophiesSec;
        }

        // Quit kills the process, so everything this game reports comes before the press.
        private void QuitByMenu(float now)
        {
            if (!StandsAtTrophies(now)) return;
            _menu ??= new PauseMenuChoice("pauseMenu-quit");
            bool asked = _menu.Asked(now);
            if (_askedAt < 0f)
            {
                if (!asked) { Limit("quit-asked", now, StepSec); return; }
                _askedAt = now;
                _keptBefore = MenuQuestion.Kept;
            }
            if (!asked) { Abort("question-stays", $"nobody answered, and the question was gone after {now - _askedAt:F2} s"); return; }
            if (now - _askedAt < ThinksSec) return;
            if (!GuestsAreBehind(now)) return;
            string save = SaveSandbox.FileOnDisk + "\n" + SaveSandbox.ReloadFromDisk();
            _quit.Write(ClockMs + "\n" + save);
            if (_quit.Read() == "") { Limit("quit-asked", now, StepSec); return; }
            _host.Pass("quit-asked", "the pause menu asks before it quits");
            int kept = MenuQuestion.Kept - _keptBefore;
            Check("question-stays", kept > 0, kept > 0 ? $"open for {now - _askedAt:F2} s, and the trophies closed their list {kept} times meanwhile"
                : "nothing was tested: the trophies never closed their list while the question was open");
            Finish();
            SaveSandbox.FlushLog();
            _quit.Write(ClockMs + "\n" + save);
            PauseMenuChoice.ConfirmAndWatch();
        }

        private void HostWatch(float now)
        {
            bool here = NetManager.IsSlotConnected(1);
            switch (_case)
            {
                case Case.Reconnect:
                    if (!here) _seen = true;
                    if (!_seen || !here || Wizard(1) == null) { Limit("guest-back", now, StepSec); return; }
                    Check("guest-back", ReferenceEquals(Wizard(1), _wizard), "the guest has the wizard it left");
                    Enter(Step.Hold, now);
                    break;
                case Case.GuestLeaves:
                    if (!_seen)
                    {
                        if (here) { Limit("guest-gone", now, StepSec); return; }
                        _seen = true;
                        _start = now;
                    }
                    bool gone = !here && Wizard(1) == null && !Departures.IsAway(1);
                    if (gone) CheckGoodbye();
                    Await("guest-gone", gone, Step.NewFriend, now, GoneSec);
                    break;
                default:
                    // Long enough for the guest to give up.
                    if (now - _start < ShortGrace + 4f * SettleSec) return;
                    // The one who gave up is no longer waited for; after the goodbye nothing is hosted any more.
                    bool over = _case == Case.HostLeaves ? NetManager.State == ConnectionState.Idle
                        : NetManager.IsHost && !Departures.IsAway(1) && Wizard(1) == null;
                    Check("stayed-silent", over && !here, $"state={NetManager.State} guest here={here} away={Departures.IsAway(1)} wizard={Wizard(1) != null}");
                    if (_title != null) Enter(Step.Title, now);
                    else Finish();
                    break;
            }
        }

        // ---- guest ----

        private void GuestWatch(float now)
        {
            // "Reconnecting..." would be over before its picture: the next dial is put off until then.
            if (_case == Case.Reconnect && ReconnectFlow.Active && (!_seen || now < _pictureTaken))
                NextDial.SetValue(null, now + 1f);
            bool message = LobbyScreen.Current == LobbyScreen.View.Message;
            switch (_case)
            {
                case Case.Reconnect:
                case Case.GiveUp:
                    if (!_seen)
                    {
                        if (LobbyScreen.Current != LobbyScreen.View.Reconnecting) { Limit("reconnecting-shown", now, StepSec); return; }
                        _seen = true;
                        Check("reconnecting-shown", ReconnectFlow.Active && LobbyScreen.StatusText.Contains("Reconnecting...")
                            && F4Notices.ContainsSub("Connection lost"), Describe());
                        Picture.Take("reconnecting");
                        _pictureTaken = now + Picture.HoldSec;
                    }
                    if (_case == Case.Reconnect)
                        Await("reconnected", NetManager.IsConnected && !ReconnectFlow.Active && NetManager.OwnSlot == 1
                                             && InHub && AllWizards, Step.Hold, now, StepSec);
                    else if (message)
                    {
                        if (!_left)
                        {
                            _left = true;
                            _start = now;
                            Check("gave-up", !ReconnectFlow.Active && NetManager.State == ConnectionState.Idle
                                && LobbyScreen.StatusText == "Could not reconnect. The host did not answer.", Describe());
                            Picture.Take("message");
                        }
                        if (now - _start >= Picture.HoldSec) CloseMessage(now);
                    }
                    else Limit("gave-up", now, StepSec);
                    break;
                case Case.HostLeaves:
                case Case.HostQuits:
                    if (Quits && !_seen && !NetManager.IsConnected)
                    {
                        _seen = true;
                        string[] quit = _quit.Read().Split('\n');
                        if (quit.Length != 3) { Abort("told-at-once", "the connection ended before the host quit"); return; }
                        long after = ClockMs - long.Parse(quit[0]);
                        Check("told-at-once", after <= AtOnceMs, $"{after} ms after the host's last press, allowed {AtOnceMs}");
                        string save = SaveSandbox.ReloadFromDisk(quit[1]);
                        Check("host-save-whole", save == quit[2], $"before: {quit[2]}; after: {save}");
                    }
                    if (ReconnectFlow.Active) { Abort("host-left", "tries to reconnect to a host who left"); return; }
                    if (!message) { Limit("host-left", now, StepSec); return; }
                    if (!_left)
                    {
                        _left = true;
                        _start = now;
                        if (OverTcp) Check("reads-late", _slow != null && _slow.HeldMs >= 1000f * BehindSec, $"read nothing for {(_slow == null ? 0 : _slow.HeldMs)} ms as the host went");
                        Check("host-left", AtTitle && LobbyScreen.StatusText == HostLeftNotice.Text, Describe());
                        string disk = SaveSandbox.ReloadFromDisk();
                        Check("platinum-kept", (disk + " ").Contains($" platinum={_platinum} "), $"earned up to {_platinum}; on disk: {disk}");
                        if (WithSummary) Check("summary-closed", _seen && !SummaryOpen && Time.timeScale > 0f,
                            $"it was open here: {_seen}, still is: {SummaryOpen}, time scale {Time.timeScale}");
                        Picture.Take("message");
                    }
                    if (now - _start < Picture.HoldSec) return; // longer than StaySec
                    CloseMessage(now);
                    break;
                case Case.GuestLeaves when _stays:
                    if (!F4Notices.ContainsSub(" left the game.") || Wizard(1) != null) { Limit("goodbye-told", now, StepSec); return; }
                    CheckGoodbye();
                    Enter(Step.NewFriend, now);
                    break;
                case Case.GuestLeaves:
                    if (!AtTitle) { Limit("left", now, StepSec); return; }
                    if (now - _start < SettleSec + StaySec) return;
                    Check("left", NetManager.State == ConnectionState.Idle && !ReconnectFlow.Active
                        && LobbyScreen.Current == LobbyScreen.View.None, Describe());
                    CheckNoTraces();
                    // From here on somebody else, as the host tells players apart.
                    AccessTools.Field(typeof(NetManager), "_sessionToken").SetValue(null, 0UL);
                    Enter(Step.NewFriend, now);
                    break;
            }
        }

        // -- What a session must not leave behind for the next one, or for local co-op --

        private string _limits = "";
        private int _lootLeft, _deadLeft; // by LeaveTraces

        private static string CameraLimits()
        {
            var camera = GameController.cameraController;
            return camera == null ? "no camera" : $"{camera.maxHorizontalDistBetweenPlayers} {camera.maxVerticalDistBetweenPlayers} {camera.teleportToOtherPlayerRange}";
        }

        private static System.Collections.IList Waiting => (System.Collections.IList)AccessTools.Field(typeof(PickupSyncPatch), "_held").GetValue(null);

        // A loot message that waits for a wizard, and an enemy that died here.
        private void LeaveTraces()
        {
            AccessTools.Method(typeof(PickupSyncPatch), "Hold").Invoke(null, new object[] { (byte)3, new byte[] { PickupSyncPatch.KindItem, 3, 0 } });
            object held = Waiting[Waiting.Count - 1];
            AccessTools.Field(held.GetType(), "WaitedSec").SetValue(held, -LimitSec); // it must not run out before the check
            EnemyStateSync.DeadStaticIds.Add(7);
            _lootLeft = Waiting.Count;
            _deadLeft = EnemyStateSync.DeadStaticIds.Count;
            Check("camera-free-in-session", CameraLimits() != _limits, $"before: {_limits}; in the session: {CameraLimits()}");
        }

        private void CheckNoTraces()
        {
            _host.None("no-loot-waits", Waiting.Count, _lootLeft, "loot messages of the old session still wait");
            _host.None("no-old-enemies", EnemyStateSync.DeadStaticIds.Count, _deadLeft, "dead enemies of the old session are still noted");
            Check("camera-limits-back", CameraLimits() == _limits, $"before: {_limits}; now: {CameraLimits()}");
        }

        // Those who stay read that the guest left, not that the line dropped or that its place is kept.
        private void CheckGoodbye() =>
            Check("goodbye-told", F4Notices.ContainsSub(" left the game.") && !F4Notices.ContainsSub("lost the connection")
                && !F4Notices.ContainsSub("place is kept"), F4Notices.Describe());

        // All, after guest-leaves: the first free place is that of the one who left.
        private void TickNewFriend(float now)
        {
            if (!IsHost && NetManager.State == ConnectionState.Idle && now >= _nextDial)
            {
                _nextDial = now + DialSec;
                NetManager.StartClient(Plugin.HostIP.Value);
            }
            bool joined = IsHost ? NetManager.IsSlotConnected(1) : NetManager.IsConnected && NetManager.OwnSlot >= 1;
            if (joined && !IsHost && !_stays && NetManager.OwnSlot != 1)
            {
                Abort("new-friend", $"got slot {NetManager.OwnSlot}: the place of the guest who left is still taken");
                return;
            }
            Await("new-friend", joined && InHub && AllWizards, Step.Hold, now, StepSec);
        }

        // GameController.Quit itself ends the process, so the patch in front of it is run alone. False if it is not in front of it.
        internal static bool SayGoodbyeAsOnQuit()
        {
            MethodInfo goodbye = AccessTools.Method(typeof(QuitGoodbyePatch), "Prefix");
            var patches = Harmony.GetPatchInfo(AccessTools.Method(typeof(GameController), "Quit"));
            bool patched = false;
            if (patches != null)
                foreach (Patch patch in patches.Prefixes) patched |= patch.PatchMethod == goodbye;
            goodbye.Invoke(null, null);
            QuitLog.GoesOn();
            return patched;
        }

        // The letters as they were drawn, not where the mod meant to put them. In a wide window the line fits on the screen
        // without being moved, so it is also asked whether it ends as far from the edge as the summary begins on the left.
        private void CheckLineOnScreen()
        {
            var line = (UnityEngine.UI.Text)AccessTools.Method(typeof(RunOverWait), "ConfirmLabel").Invoke(null, null);
            float left = float.MaxValue, right = float.MinValue;
            foreach (var corner in line.cachedTextGenerator.verts)
            {
                float x = CanvasPlace.Pixel(line.canvas, line.transform.TransformPoint(corner.position / line.pixelsPerUnit)).x;
                left = Mathf.Min(left, x);
                right = Mathf.Max(right, x);
            }
            var title = ((UnityEngine.UI.Image)AccessTools.Field(typeof(DeathSummaryUI), "statTopDivider").GetValue(GameUI.deathSummary)).rectTransform;
            float margin = CanvasPlace.Pixel(line.canvas, title.TransformPoint(title.rect.min)).x;
            float letters = Screen.width * 0.01f; // a letter is not drawn exactly as wide as the text counts it
            Check("line-on-screen", line.text == RunOverWait.WaitingText && left >= 0f && right > left && margin > 0f
                && right <= Screen.width - margin + Mathf.Min(letters, margin),
                $"\"{line.text}\" from {left:F0} to {right:F0} of {Screen.width}x{Screen.height}, the summary begins at {margin:F0}");
        }

        // The guest: the press that chooses Resume must not confirm the summary behind the menu.
        private void ResumeOverSummary(float now)
        {
            var confirm = (UnityEngine.UI.Text)AccessTools.Method(typeof(RunOverWait), "ConfirmLabel").Invoke(null, null);
            if (_menuAt == 0f)
            {
                if (!confirm.transform.parent.gameObject.activeInHierarchy) return;
                _menuAt = now;
                ScriptedKeyboard.Apply();
                GameUI.TogglePause();
            }
            else if (GameUI.pauseMenu.paused && now - _menuAt >= 1f && now >= _nextTap)
            {
                _nextTap = now + TapSec;
                ScriptedKeyboard.Active = _presses = true;
            }
            else if (!GameUI.pauseMenu.paused)
            {
                if (ScriptedKeyboard.Active) _menuAt = now; // closed just now
                ScriptedKeyboard.Active = false;
                if (now - _menuAt < 0.5f) return;
                Check("resume-is-not-confirm", !RunOverWait.Waiting, "the summary still asks after Resume");
                _resumed = true;
            }
        }

        // The guest: the pause menu on top of the summary, long enough for its picture.
        private void ShowMenuOnSummary(float now)
        {
            if (!_left && now >= _pictureTaken)
            {
                _left = true;
                CheckLineOnScreen();
                GameUI.TogglePause();
                Check("menu-above-summary", GameUI.pauseMenu.paused
                    && GameUI.pauseMenu.transform.GetSiblingIndex() > GameUI.deathSummary.transform.GetSiblingIndex(), "opened over it");
                Picture.Take("menu-on-summary");
                _pictureTaken = now + Picture.HoldSec;
            }
            else if (_left && now >= _pictureTaken && GameUI.pauseMenu.paused)
            {
                GameUI.TogglePause();
                _file.Write(MenuShown);
            }
        }

        // Host: the guest confirms while this summary waits for a button. It has to stay.
        private void WatchGuestPresses(float now)
        {
            var confirm = (UnityEngine.UI.Text)AccessTools.Method(typeof(RunOverWait), "ConfirmLabel").Invoke(null, null);
            if (Scene != FloorScene || !confirm.transform.parent.gameObject.activeInHierarchy) return;
            if (NetManager.RemoteInputs[1].PressedButtons.Contains("Confirm") && now - _pressSeen > TapSec * 0.5f)
            {
                _pressSeen = now;
                _guestPresses++;
            }
            if (_guestPresses < Presses || _file.Read() != MenuShown) return;
            _host.Pass("guest-cannot-decide", $"{_guestPresses} presses of the guest left the summary open");
            _file.Write(HostConfirms);
        }

        private void CloseMessage(float now)
        {
            if (LobbyScreen.Choose("Back")) Enter(Step.Back, now);
            else Abort("message-closed", "the message has no Back");
        }

        private void TickBack(float now)
        {
            if (now - _start < 1f) return;
            Check("message-closed", !LobbyScreen.IsOpen, Describe());
            if (_title != null) Enter(Step.Title, now);
            else Finish();
        }

        // What the session has left in the mod's memory. The host leaves as if it quit: by the pause menu it would take
        // everybody along to the lobby. Its guest reads that it left.
        private void TickTitle(float now)
        {
            if (IsHost && !_acted)
            {
                _acted = true;
                if (NetManager.State != ConnectionState.Idle) SayGoodbyeAsOnQuit();
                // host-leaves-summary: the game stands still while its summary is open, so its loading screen never ended
                // (2026-12-28_15-53-42). A player cannot be there: no pause menu opens over the host's summary, and Quit ends the game.
                if (SummaryOpen) CloseSummary();
                GameController.LoadLevel("TitleScreen");
            }
            if (AtTitle && LobbyScreen.Current == LobbyScreen.View.Message) LobbyScreen.Choose("Back");
            if (_title!.Judge(_host, now)) Finish();
            else Limit("nothing-left-behind", now, StepSec);
        }

        private static void CloseSummary()
        {
            TimeScaleController.Pause(false);
            GameController.pauseTimer = false;
            AccessTools.Method(typeof(LevelSummary), "Reset").Invoke(GameController.levelSummary, null);
        }

        // ---- both ----

        private static string Describe() =>
            $"scene={Scene} state={NetManager.State} window={LobbyScreen.Current} \"{LobbyScreen.StatusText.Replace('\n', ' ')}\" " +
            $"reconnecting={ReconnectFlow.Active}; {F4Notices.Describe()}";

        private void Enter(Step step, float now)
        {
            _step = step;
            _start = now;
            _acted = false;
        }

        private void Check(string name, bool ok, string detail)
        {
            if (ok) _host.Pass(name, detail);
            else _host.Fail(name, detail);
        }

        private void Await(string check, bool done, Step next, float now, float limit)
        {
            if (!done) { Limit(check, now, limit); return; }
            _host.Pass(check, Describe());
            Enter(next, now);
        }

        private void Limit(string check, float now, float limit)
        {
            if (now - _start > limit) Abort(check, $"not within {limit:F0}s: {Describe()}");
        }

        private void Abort(string check, string detail)
        {
            _host.Fail(check, detail);
            Finish();
        }

        private void Restore()
        {
            if (IsHost) Settings.Set(GraceSetting, _graceBefore);
            F4Patches.UnpatchAll();
        }

        private void Finish()
        {
            Restore();
            _step = Step.Done;
            _host.Finish();
        }
    }
}
#endif

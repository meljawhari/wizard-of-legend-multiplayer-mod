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
    // boss-duel: the duel between the players after a boss, on every instance.
    //   duel-started    the countdown ended: friendly fire is on, nobody stands on somebody else
    //   duel-bell       boss-duel: the guest's game stands still for a second as the title "fight" is there, and the host's bell rings meanwhile. Its wizards are free within BellSec of when
    //                   it can know. boss-duel-3p: the host's game stands still over the end of the title, and rings its bell as it is back. Without the fix (Countdown in
    //                   BossDuelPatch.cs: only "yield return vanilla.Current") both wait for 0.4 s and more
    //   duel-bell-hosts boss-duel-3p, both guests: their bell waits for the host's, which that standstill puts off. Without the fix (BossDuelPatch.cs, Countdown, leave out the part with
    //                   "title && Following") theirs rings before
    //   duel-winner     one player's copy fights by itself and every other wizard falls to its blows;
    //                   every instance names that winner
    //   duel-restored   everybody is up, with the health the host had set before; friendly fire is off
    //   duel-heals-heard  the countdown's healing sounds here for every wizard that stood. Without the fix: in BossDuelPatch.cs let AlreadyHealed
    //                   begin with "return;"; guests whose healed health came first then hear fewer
    //   duel-no-return-portal  -3p: the fallen wizard shows no portal of its own, the duel has one. Without the fix: in SpectatePatch.cs, ShowReturn,
    //                   leave out "&& teleported"; guests then show one
    //   exit-open       the exit portal is there
    //   summary-rows-<window>  the level summary with its row for the winner's bonus, in a 4:3, a 21:9 and a 32:9 window: every row beside its
    //                   numbers and none on another. Without the fix (FitRows in EveryoneSummary.cs: return at once) the wide ones fail
    //   summary-numbers  the bonus is the winner's alone, and every column adds up
    //   summary-rows-<language>  -4p: the same rows in the 21:9 window in every language of the game
    //   left-room       the host takes the exit, past the level summary, and everybody arrives
    // -3p: the third wizard has fallen in the boss fight and takes part in the duel all the same
    //   (fallen-is-back: down before the duel and up in it, on every screen).
    // -leave: the last guest leaves in the duel. With two players that ends it, with three the
    //   others go on. -leave-early: the guest leaves during the countdown, so nobody wins.
    // -alone-3p: the boss brings down the host and one guest, and only the other guest stands. As in the original game there is no duel then:
    //   no-duel         the way out opens without one; both still lie there and the third has the health it had
    //   up-by-souls-portal     then the fallen guest comes back by souls, on every screen through one portal. Without the fix (package EXITPORTAL) the guests show none: the duel's
    //                   last phase, Exit, was taken for a duel
    //   up-by-souls-no-portal  it falls and comes back once more while the host's game refuses the teleport and only puts it onto its friend: no portal on any screen. Without the
    //                   fix (SpectatePatch.cs, ShowReturn, leave out "&& teleported") the guests show one
    //   summary         that guest walks to the portal and presses Interact, though the host's own wizard lies there
    //   up-again        on the next floor everybody stands
    // Helped along: the boss dies through its own Dead state, the losers stand still and have one
    // health point left, the boss dialog is skipped, and portal and summary are confirmed by code.
    [Scenario("boss-duel", 1)]
    [Scenario("boss-duel-3p", 2)]
    [Scenario("boss-duel-4p", 3)]
    [Scenario("boss-duel-leave", 1 + LeaveInDuel)]
    [Scenario("boss-duel-leave-3p", 2 + LeaveInDuel)]
    [Scenario("boss-duel-leave-early", 1 + LeaveInCountdown)]
    [Scenario("boss-duel-alone-3p", 2 + OneStands)]
    internal sealed class BossDuelProof : IAutoTestScenario
    {
        private enum Phase { Boot, AwaitConnect, Setup, GoBoss, AwaitScene, Enter, KillBoss, Countdown, Duel, Exit, Souls, Leaving, Arrived }

        private const int LeaveInDuel = 10;
        private const int LeaveInCountdown = 20;
        private const int OneStands = 30;
        private const int Raised = 2; // who comes back by souls there
        private const float SoulsEverySec = 1f, StoodSec = 1.5f;
        private static int _portals;      // of wizards, on this screen
        private static bool _noTeleport;  // host: the game finds no way for a teleport
        private static bool _goes;        // host: the ghost goes back into its wizard at this moment, and no place is free for that
        private static int _refused;      // host: how often a place was asked for then
        private bool _confirms; // its player holds the button
        private int _letGo, _laps, _judged, _portalsBefore;
        private float _nextSoul, _upSince = -1f;
        private const int Alone = 1; // who stands there
        private const float PressEverySec = 0.5f, UpSettleSec = 3f;
        private const string BossScene = "IceBossLevel";
        private const string DeadState = "Dead";
        private const float ConnectTimeoutSec = 120f;
        private const float ConnectRetrySec = 5f;
        private const float SetupTimeoutSec = 120f;
        private const float SceneTimeoutSec = 60f;
        private const float EnterTimeoutSec = 90f;
        private const float StepTimeoutSec = 60f;
        private const float DuelTimeoutSec = 90f; // the winner has to walk to everybody
        private const float FallenSettleSec = 2f;
        private const float DuelHoldSec = 6f;     // the guests' countdown may end later than the host's
        private const float LeaveAfterSec = 2f;
        private const float RestoreSettleSec = 3f;
        private const float ArrivedHoldSec = 10f; // the host stays until slow guests have loaded
        private const float MinSpacing = 0.5f;

        private readonly IScenarioHost _host;
        private readonly int _clients;
        private readonly int _leave;
        private readonly bool _alone;
        private bool _calledDuel, _upJudged;
        private float _nextPress;
        private ExitPortal? _wayOut;
        private readonly F4HostBootstrapper _boot;
        private readonly HubRendezvous _hubReady;
        private Phase _phase = Phase.Boot;
        private float _phaseStart;
        private float _nextRetry;
        private BossRoomEventHandler? _room;
        private Collider2D? _trigger; // not at the room object's own position
        private readonly BotWalk _walk = new BotWalk();
        private bool _bossKilled;
        private bool _losersWeak;
        private bool _fallenSeen;
        private readonly SoakBot _fighter = new SoakBot(true) { Mode = BotMode.Fight };
        private bool _winnerSeen;
        private bool _countdownJudged;
        private const int GuestNapMs = 1000, HostNapMs = 600;
        private const float HostNapAfterSec = 0.2f, BellSec = 0.2f; // the title ends 0.36 s after its wait began
        private bool _napped;
        private float _titleAt, _awakeAt;
        private static int _heals; // "Heal" sounds of the countdown on this screen
        private float _exitAt = -1f;

        // 21:9 comes last: the languages are looked at in it.
        private static readonly int[][] Shapes = { new[] { 1024, 768 }, new[] { 1920, 540 }, new[] { 1720, 720 } };
        private const float ShapeSec = 2.5f, GuestsLaterSec = 3f; // the guests open the summary a little later, and must be through before the host goes on
        private readonly Queue<Action> _looks = new Queue<Action>();
        private bool _summaryOpen;
        private float _nextLook;
        private int _width, _height;
        private ChaosLang _language;

        private int Leaver => _leave != 0 ? _clients : -1;
        private int Fallen => _leave == 0 && _clients == 2 && !_alone ? 2 : -1;
        private bool Lies(int slot) => slot == Fallen || _alone && slot != Alone;
        private bool IsLeaver => !_host.IsHostRole && NetManager.OwnSlot == Leaver;

        // A guest wins where one is left, so that the host has to be revived as well.
        private int ExpectedWinner => _leave == LeaveInCountdown ? -1 : _leave != 0 ? 0 : 1;

        // Different for everybody, and no value a fight leaves behind.
        private static int MarkerHp(int slot) => 111 + slot * 22;

        // Where one stands alone no duel is called, so there is no countdown (boss-duel-alone-3p 2026-12-30, the trial of DUELSEND3).
        public string[] RequiredTags => _alone ? new[] { "W2I.duel.room" } : new[] { "W2I.duel.room", "W2I.duel.countdown" };

        public string[] ResidueTags => new string[0];

        public BossDuelProof(IScenarioHost host, int arg)
        {
            _host = host;
            _clients = arg % 10;
            _alone = arg - _clients == OneStands;
            _leave = _alone ? 0 : arg - _clients;
            _boot = new F4HostBootstrapper(host, "host-bootstrap");
            _heals = Spectate.Returns = Spectate.ReturnPortals = 0;
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudio"), postfix: new HarmonyMethod(typeof(BossDuelProof), nameof(Heard)));
            if (_alone)
            {
                _portals = 0;
                _noTeleport = _goes = false;
                _refused = 0;
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(Player), "SpawnAllyPortal"), postfix: new HarmonyMethod(typeof(BossDuelProof), nameof(PortalShown)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(AccessTools.Inner(typeof(Ghost), "MoveOnState"), "OnEnter"),
                    prefix: new HarmonyMethod(typeof(BossDuelProof), nameof(GhostGoes)), postfix: new HarmonyMethod(typeof(BossDuelProof), nameof(GhostWent)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Entity), "GetAvailableNearbyLocations"), prefix: new HarmonyMethod(typeof(BossDuelProof), nameof(NoneIsFree)));
            }
            _hubReady = new HubRendezvous(_clients);
            DebugMarkers.Ensure(_host.ScenarioName, _host.IsHostRole ? "host" : "client");
            InputCapture.SetScriptedProvider(BotPolicy);
        }

        private InputState BotPolicy()
        {
            var state = new InputState();
            if (!_host.IsHostRole && _phase == Phase.AwaitScene && SceneManager.GetActiveScene().name == ScenarioGates.HubScene)
                _hubReady.Beat(state);
            if (_phase == Phase.Duel && Time.unscaledTime - _phaseStart > DuelHoldSec && InputCapture.LocalSlot == ExpectedWinner
                && BossDuel.Current == BossDuel.Phase.Fight) return _fighter.Poll();
            if (_alone && _phase == Phase.Leaving && InputCapture.LocalSlot == Alone && _wayOut != null) return ToThePortal(_wayOut.transform.position);
            // With all its souls a ghost gets up as the button is let go (Ghost.IdleState), so each press ends in the next picture.
            if (_phase == Phase.Souls && InputCapture.LocalSlot == Raised && (_confirms || Time.unscaledTime >= _nextPress))
            {
                if (_confirms)
                {
                    state.ReleasedButtons.Add("Confirm");
                    _letGo++;
                }
                else
                {
                    _nextPress = Time.unscaledTime + PressEverySec;
                    state.PressedButtons.Add("Confirm");
                    state.HeldButtons.Add("Confirm");
                }
                _confirms = !_confirms;
                return state;
            }
            // Everybody walks in; the first one there starts the fight.
            if (_phase != Phase.Enter || _trigger == null || !_trigger.enabled) return state;
            var wizard = GameController.playerScripts[InputCapture.LocalSlot];
            if (wizard == null) return state;
            Vector2 to = (Vector2)_trigger.bounds.center - (Vector2)wizard.transform.position;
            if (to.magnitude > 0.1f) state.MoveVector = _walk.Toward(wizard.transform.position, _trigger.bounds.center);
            return state;
        }

        private InputState ToThePortal(Vector2 portal)
        {
            var state = new InputState();
            var wizard = GameController.playerScripts[Alone];
            if (wizard == null) return state;
            if (Vector2.Distance(wizard.transform.position, portal) > 0.5f) state.MoveVector = _walk.Toward(wizard.transform.position, portal);
            if (Time.unscaledTime < _nextPress) return state;
            _nextPress = Time.unscaledTime + PressEverySec;
            state.PressedButtons.Add("Interact");
            state.HeldButtons.Add("Interact");
            return state;
        }

        public void Tick(float now)
        {
            _calledDuel |= BossDuel.Current == BossDuel.Phase.Fight || BossDuel.Current == BossDuel.Phase.Over;
            if (Fallen > 0 && (_phase == Phase.Enter || _phase == Phase.KillBoss) && GameController.playerScripts[Fallen] is Player down
                && down != null && down.IsDead) _fallenSeen = true;
            switch (_phase)
            {
                case Phase.Boot: TickBoot(now); break;
                case Phase.AwaitConnect: TickAwaitConnect(now); break;
                case Phase.Setup: TickSetup(now); break;
                case Phase.GoBoss: TickGoBoss(now); break;
                case Phase.AwaitScene: TickAwaitScene(now); break;
                case Phase.Enter: TickEnter(now); break;
                case Phase.KillBoss: TickKillBoss(now); break;
                case Phase.Countdown: TickCountdown(now); break;
                case Phase.Duel: TickDuel(now); break;
                case Phase.Exit: TickExit(now); break;
                case Phase.Souls: TickSouls(now); break;
                case Phase.Leaving: TickLeaving(now); break;
                case Phase.Arrived: TickArrived(now); break;
            }
        }

        private void TickArrived(float now)
        {
            if (_alone && !_upJudged && now - _phaseStart > UpSettleSec)
            {
                _upJudged = true;
                string lie = string.Join(", ", Enumerable.Range(0, _clients + 1).Where(slot => GameController.playerScripts[slot] == null || GameController.playerScripts[slot].IsDead)
                    .Select(slot => slot.ToString()).ToArray());
                if (lie == "") _host.Pass("up-again", "everybody stands on the next floor");
                else _host.Fail("up-again", "still down: " + lie);
            }
            if (now - _phaseStart > ArrivedHoldSec) _host.Finish();
        }

        private void EnterPhase(Phase p, float now) { _phase = p; _phaseStart = now; }

        private bool TimedOut(float now, float limit, string check, string why)
        {
            if (now - _phaseStart <= limit) return false;
            _host.Fail(check, why);
            _host.Finish();
            return true;
        }

        private bool WizardsPresent()
        {
            if (LoadingScreen.loading) return false;
            var wizards = GameController.playerScripts;
            for (int slot = 0; slot <= _clients; slot++)
                if (wizards == null || slot >= wizards.Length || wizards[slot] == null) return false;
            return true;
        }

        private void TickBoot(float now)
        {
            if (NetManager.State == ConnectionState.Idle)
            {
                if (_host.IsHostRole) NetManager.StartHost();
                else NetManager.StartClient(Plugin.HostIP.Value);
            }
            EnterPhase(Phase.AwaitConnect, now);
        }

        private void TickAwaitConnect(float now)
        {
            if (!_host.IsHostRole && NetManager.State == ConnectionState.Idle && now >= _nextRetry)
            {
                _nextRetry = now + ConnectRetrySec;
                NetManager.StartClient(Plugin.HostIP.Value);
            }
            bool joined = _host.IsHostRole
                ? NetManager.PeerSlotCount >= _clients
                : NetManager.OwnSlot >= 1 && NetManager.IsConnected;
            if (joined)
            {
                _host.Pass("joined", _host.IsHostRole ? $"{_clients} guests slotted" : $"slot {NetManager.OwnSlot}");
                EnterPhase(Phase.Setup, now);
                return;
            }
            TimedOut(now, ConnectTimeoutSec, "joined", "no session in time");
        }

        private void TickSetup(float now)
        {
            if (_boot.Pump(now) == F4HostBootstrapper.Status.Failed) { _host.Finish(); return; }
            if (WizardsPresent() && SceneManager.GetActiveScene().name == ScenarioGates.HubScene)
            {
                if (ScenarioGates.PollHub(_host, now) != Gate.Open) return;
                DebugMenu.godModeOn = true; // only read by the boss room: no dialog
                EnterPhase(_host.IsHostRole ? Phase.GoBoss : Phase.AwaitScene, now);
                return;
            }
            TimedOut(now, SetupTimeoutSec, "hub", "wizards missing");
        }

        private void TickGoBoss(float now)
        {
            if (LoadingScreen.loading || _hubReady.Poll(_host, now - _phaseStart) != Gate.Open) return;
            GameController.LoadLevel(BossScene);
            EnterPhase(Phase.AwaitScene, now);
        }

        private void TickAwaitScene(float now)
        {
            if (SceneManager.GetActiveScene().name == BossScene && WizardsPresent())
            {
                _room = SceneThings.One<BossRoomEventHandler>();
                if (_room == null) { _host.Fail("boss-scene", "no boss room"); _host.Finish(); return; }
                _trigger = _room.GetComponent<Collider2D>();
                CoverageProbe.Hit("W2I.duel.room");
                int places = _room.playerPvpStartLoc == null ? 0 : _room.playerPvpStartLoc.Length;
                _host.Pass("boss-scene", $"{BossScene}, the game has {places} duel places");
                EnterPhase(Phase.Enter, now);
                return;
            }
            TimedOut(now, SceneTimeoutSec, "boss-scene", $"never reached {BossScene}");
        }

        private void TickEnter(float now)
        {
            if (RoomBoss() != null && RoomFlag("bossSpawned"))
            {
                if (_host.IsHostRole)
                    for (int slot = 0; slot <= _clients; slot++)
                        if (Lies(slot)) Kill(slot);
                EnterPhase(Phase.KillBoss, now);
                return;
            }
            TimedOut(now, EnterTimeoutSec, "boss-there", "no boss appeared");
        }

        private void TickKillBoss(float now)
        {
            if (BossDuel.Current >= BossDuel.Phase.Fight)
            {
                EnterPhase(_alone ? Phase.Exit : Phase.Countdown, now);
                return;
            }
            if (_host.IsHostRole)
            {
                for (int slot = 0; slot <= _clients; slot++)
                {
                    var wizard = GameController.playerScripts[slot];
                    if (!Lies(slot) && wizard != null && !wizard.IsDead) wizard.health.CurrentHealthValue = MarkerHp(slot);
                }
                var boss = RoomBoss();
                if (!_bossKilled && boss != null && now - _phaseStart > FallenSettleSec)
                {
                    _bossKilled = true;
                    boss.fsm.ChangeState(DeadState, false);
                }
            }
            TimedOut(now, StepTimeoutSec, "duel-started", "the boss died and nothing followed");
        }

        private void TickCountdown(float now)
        {
            if (BossDuel.Current != BossDuel.Phase.Fight)
            {
                if (_leave == LeaveInCountdown && _host.IsHostRole) { EnterPhase(Phase.Duel, now); return; }
                _host.Fail("duel-started", $"no fight, but {BossDuel.Current}");
                _host.Finish();
                return;
            }
            CoverageProbe.Hit("W2I.duel.countdown");
            NapInTheTitle();
            if (_leave == LeaveInCountdown && IsLeaver && now - _phaseStart > LeaveAfterSec)
            {
                if (BossDuel.CountingDown) _host.Pass("left-early", "leaving during the countdown");
                else _host.Fail("left-early", "the countdown was already over");
                LeaveSession();
                return;
            }
            if (!BossDuel.CountingDown && GameController.pvp)
            {
                float spacing = ClosestPair();
                if (spacing >= MinSpacing) _host.Pass("duel-started", $"friendly fire on, closest two {spacing:F1} apart");
                else _host.Fail("duel-started", $"two wizards {spacing:F1} apart");
                JudgeBell();
                if (Fallen > 0)
                {
                    var back = GameController.playerScripts[Fallen];
                    bool up = back != null && !back.IsDead && back.health.CurrentHealthValue > 0;
                    if (_fallenSeen && up) _host.Pass("fallen-is-back", $"wizard {Fallen} was down and has {back!.health.CurrentHealthValue} health");
                    else _host.Fail("fallen-is-back", $"wizard {Fallen}: seen down before the duel={_fallenSeen}, up now={up}");
                }
                EnterPhase(Phase.Duel, now);
                return;
            }
            TimedOut(now, StepTimeoutSec, "duel-started", $"counting={BossDuel.CountingDown}, friendly fire={GameController.pvp}");
        }

        // boss-duel: the guest's game. boss-duel-3p: the host's.
        private bool Naps => _leave == 0 && !_alone && (_clients == 1 && !_host.IsHostRole || _clients == 2 && _host.IsHostRole);

        private void NapInTheTitle()
        {
            if (!Naps || _napped || !BossDuel.TitleWaits) return;
            if (_titleAt == 0f) _titleAt = Time.unscaledTime;
            if (_host.IsHostRole && Time.unscaledTime - _titleAt < HostNapAfterSec) return;
            _napped = true;
            LaneLink.Nap(_host.IsHostRole ? HostNapMs : GuestNapMs);
            _awakeAt = Time.realtimeSinceStartup;
        }

        private void JudgeBell()
        {
            if (_leave == 0 && !_alone && _clients == 2 && !_host.IsHostRole)
            {
                float after = Time.unscaledTime - BossDuel.BellKnownAt;
                if (BossDuel.BellKnownAt == 0f) _host.Fail("duel-bell-hosts", "its countdown ended, and the host's bell had not rung yet");
                else if (after <= BellSec) _host.Pass("duel-bell-hosts", $"free {after:F2} s after it knew of the host's bell, at most {BellSec}");
                else _host.Fail("duel-bell-hosts", $"free {after:F2} s after it knew of the host's bell, at most {BellSec}");
            }
            if (!Naps) return;
            // A guest knows of the bell as soon as it is awake, or when the word comes.
            float since = _host.IsHostRole ? _awakeAt : Mathf.Max(_awakeAt, BossDuel.BellKnownAt), late = Time.realtimeSinceStartup - since;
            string said = $"free {late:F2} s after its game was back{(_host.IsHostRole ? "" : " and knew of the host's bell")}, at most {BellSec}";
            if (!_napped || !_host.IsHostRole && BossDuel.BellKnownAt == 0f) _host.Fail("duel-bell", "nothing was tested: the game did not stand still in the title, or the host's bell was not heard of");
            else if (late <= BellSec) _host.Pass("duel-bell", said);
            else _host.Fail("duel-bell", said);
        }

        private static void Heard(string __0)
        {
            if (__0 == "Heal" && BossDuel.CountingDown) _heals++;
        }

        // A moment into the duel: news of the countdown that came late is in by then.
        private void JudgeCountdown()
        {
            _countdownJudged = true;
            if (_leave != 0) return;
            int stood = _clients + 1 - (Fallen > 0 ? 1 : 0);
            if (_heals >= stood) _host.Pass("duel-heals-heard", $"{_heals} for {stood} wizards that stood");
            else _host.Fail("duel-heals-heard", $"{_heals} for {stood} wizards that stood");
            if (Fallen <= 0) return;
            _host.None("duel-no-return-portal", Spectate.ReturnPortals, Spectate.Returns, "wizards that came back showed a portal beside the duel's own",
                _host.IsHostRole ? "on the host the game raises a wizard itself" : null);
        }

        private void TickDuel(float now)
        {
            float t = now - _phaseStart;
            if (!_countdownJudged && t > LeaveAfterSec) JudgeCountdown();
            if (_leave == LeaveInDuel && IsLeaver && t > LeaveAfterSec)
            {
                _host.Pass("left-duel", "leaving in the duel");
                LeaveSession();
                return;
            }
            if (_host.IsHostRole && !_losersWeak && t > DuelHoldSec && BossDuel.Current == BossDuel.Phase.Fight)
            {
                if (_leave != 0 && NetManager.IsSlotConnected(Leaver))
                {
                    TimedOut(now, StepTimeoutSec, "duel-winner", "the guest never left");
                    return;
                }
                _losersWeak = true;
                for (int slot = 0; slot <= _clients; slot++)
                    if (slot != ExpectedWinner && slot != Leaver) GameController.playerScripts[slot].health.CurrentHealthValue = 1;
            }
            if (!_winnerSeen && BossDuel.Current >= BossDuel.Phase.Over)
            {
                _winnerSeen = true;
                // On every screen, as after a blow. It lasts longer than it takes until the exit opens, and nobody may be poisoned then (duel-restored).
                // Without RemoveAll in BossDuel.Follow it fails on the guests.
                if (ExpectedWinner >= 0) // nobody wins a duel that was called off in its countdown
                {
                    var winner = GameController.playerScripts[ExpectedWinner];
                    winner.dotManager.AddDot(new PoisonDotEffect(winner.skillCategory, 1, winner, winner));
                }
                if (BossDuel.Winner == ExpectedWinner) _host.Pass("duel-winner", $"slot {BossDuel.Winner}");
                else _host.Fail("duel-winner", $"slot {BossDuel.Winner}, expected {ExpectedWinner}");
            }
            if (BossDuel.Current == BossDuel.Phase.Exit) { EnterPhase(Phase.Exit, now); return; }
            TimedOut(now, DuelTimeoutSec, "duel-winner", $"still {BossDuel.Current}, {_fighter.Attacks} attacks by this copy");
        }

        private void TickExit(float now)
        {
            var portal = SceneThings.One<ExitPortal>();
            if (portal != null && _exitAt < 0f) _exitAt = now;
            if (_exitAt >= 0f && now - _exitAt > RestoreSettleSec)
            {
                if (portal != null) _host.Pass("exit-open", "the portal is there");
                else _host.Fail("exit-open", $"the portal was there and is gone after {RestoreSettleSec:F0} s");
                string? wrong = NotRestored();
                string check = _alone ? "no-duel" : "duel-restored";
                if (_alone && _calledDuel) wrong = "a duel was called" + (wrong == null ? "" : ", " + wrong);
                if (wrong == null) _host.Pass(check, _alone ? "none was called, both lie there" : "everybody up, health as before, friendly fire off");
                else _host.Fail(check, wrong);
                _wayOut = portal;
                if (_host.IsHostRole && portal != null && !_alone)
                    ((NextLevelLoader)AccessTools.Field(typeof(ExitPortal), "nextLevelLoader").GetValue(portal)).LoadNextLevel();
                _portalsBefore = _portals;
                _nextSoul = now + 2f * SoulsEverySec; // until every screen has come this far
                EnterPhase(_alone && wrong == null ? Phase.Souls : Phase.Leaving, now);
                return;
            }
            TimedOut(now, StepTimeoutSec, "exit-open", "no exit portal");
        }

        private static void PortalShown() => _portals++;

        // Refused where every way of the game and of the mod asks for a free place. The test refused Player.TeleportToArea alone, and since SetDownBeside.cs the second way of a ghost,
        // TeleportToPartner, does not come through there: the wizard was teleported after all, with its portal (2027-01-02_01-54-26).
        private static void GhostGoes(Ghost ___parent) => _goes = _noTeleport && ___parent.parentPlayer != null && ___parent.parentPlayer.playerID == Raised;

        private static void GhostWent() => _goes = false;

        private static bool NoneIsFree(ref List<Vector2> __result)
        {
            if (!_goes) return true;
            _refused++;
            __result = new List<Vector2>();
            return false;
        }

        // Two times: with the teleport, and with the host's refused. The screens go through it by what they see of that wizard.
        private void TickSouls(float now)
        {
            string check = _laps == 0 ? "up-by-souls-portal" : "up-by-souls-no-portal";
            var wizard = GameController.playerScripts[Raised];
            if (wizard == null || TimedOut(now, StepTimeoutSec, check, $"nothing was tested: the wizard never came back, its ghost has {Spectate.GhostOf(Raised)?.soulCount ?? -1} souls, and its player here let the button go {_letGo} times")) return;
            if (wizard.IsDead)
            {
                _upSince = -1f;
                _laps = _judged;
                if (!_host.IsHostRole || now < _nextSoul) return;
                _nextSoul = now + SoulsEverySec;
                Ghost? ghost = Spectate.GhostOf(Raised);
                if (ghost != null && ghost.soulCount < ghost.soulRequired) LootManager.DropSoul(ghost.transform.position, ghost.soulRequired - ghost.soulCount);
                return;
            }
            if (_upSince < 0f) _upSince = now;
            if (_laps == _judged)
            {
                if (now - _upSince < StoodSec) return;
                _judged++;
                int shown = _portals - _portalsBefore;
                if (_laps > 0 && _host.IsHostRole && _refused == 0) _host.Fail(check, "nothing was tested: the game was never refused a place as the ghost went");
                else if (_laps > 0) _host.None(check, shown, _laps, "portals, though the host's teleport was refused"); // it has come back as often as it was judged before
                else if (shown == 1) _host.Pass(check, "one portal");
                else _host.Fail(check, $"{shown} portals, not one");
                _portalsBefore = _portals;
                if (_laps == 1 && !_host.IsHostRole)
                {
                    EnterPhase(Phase.Leaving, now);
                    return;
                }
                _phaseStart = now;
            }
            // Every screen has judged by then. The next fall begins the second time; after that it lies there again as the friend leaves (summary).
            if (!_host.IsHostRole || now - _upSince < 3f * StoodSec) return;
            _noTeleport = _laps == 0;
            Kill(Raised);
            if (_laps == 1) EnterPhase(Phase.Leaving, now);
        }

        private void TickLeaving(float now)
        {
            var summary = GameController.levelSummary;
            bool open = SceneManager.GetActiveScene().name == BossScene && now - _phaseStart > 1f && summary != null
                && (bool)AccessTools.Field(typeof(LevelSummary), "activated").GetValue(summary);
            if (open && _leave == 0 && !_alone && LooksOn(now))
            {
                _phaseStart = now - 1.1f; // the time for leaving counts from the end of this
                return;
            }
            if (_summaryOpen && !open && _looks.Count > 0)
            {
                _host.Fail("summary-seen", $"the summary closed here with {_looks.Count} looks left");
                PutBack();
            }
            if (_host.IsHostRole && open)
            {
                _host.Pass("summary", "the level summary opened");
                AccessTools.Method(typeof(LevelSummary), "Deactivate").Invoke(summary, null);
                return;
            }
            int own = _host.IsHostRole ? 0 : NetManager.OwnSlot;
            if (SceneManager.GetActiveScene().name != BossScene && !LoadingScreen.loading && own >= 0 &&
                GameController.playerScripts[own] != null && Time.timeScale > 0f)
            {
                _host.Pass("left-room", $"now in {SceneManager.GetActiveScene().name}");
                EnterPhase(Phase.Arrived, now);
                return;
            }
            TimedOut(now, StepTimeoutSec, "left-room", $"in {SceneManager.GetActiveScene().name}, time scale {Time.timeScale}");
        }

        // Everybody: the rows of the summary in windows of several shapes. True: not through yet.
        private bool LooksOn(float now)
        {
            if (!_summaryOpen)
            {
                _summaryOpen = true;
                _width = Screen.width;
                _height = Screen.height;
                _language = TextManager.currentLanguage;
                foreach (int[] shape in Shapes)
                {
                    int[] fits = MenuDriver.ShapeThatFits(shape[0], shape[1]);
                    _looks.Enqueue(() => Screen.SetResolution(fits[0], fits[1], false));
                    _looks.Enqueue(() =>
                    {
                        CheckRows($"{shape[0]}x{shape[1]}", $"{Screen.width}x{Screen.height}", Screen.width == fits[0] && Screen.height == fits[1]);
                    });
                }
                _looks.Enqueue(() =>
                {
                    if (_host.IsHostRole) Picture.Take("summary-rows");
                    _nextLook = Time.unscaledTime + Picture.HoldSec;
                });
                _looks.Enqueue(() =>
                {
                    string? wrong = EveryoneSummary.NumbersWrong(ExpectedWinner);
                    if (wrong == "") _host.Pass("summary-numbers", $"the bonus is slot {ExpectedWinner}'s, every column adds up");
                    else _host.Fail("summary-numbers", wrong ?? "the summary is not open");
                });
                if (_clients == 3)
                    foreach (ChaosLang language in Enum.GetValues(typeof(ChaosLang)))
                    {
                        if (language.ToString().StartsWith("Dev", StringComparison.OrdinalIgnoreCase) || !Globals.langSubStrDict.ContainsKey(language)) continue;
                        _looks.Enqueue(() => EveryoneSummary.SetLanguage(language));
                        _looks.Enqueue(() => CheckRows(language.ToString(), $"{Screen.width}x{Screen.height}", true));
                    }
                _looks.Enqueue(PutBack);
                if (_host.IsHostRole) _looks.Enqueue(() => _nextLook = Time.unscaledTime + GuestsLaterSec);
            }
            if (now < _nextLook) return true;
            if (_looks.Count == 0) return false;
            _nextLook = now + ShapeSec;
            _looks.Dequeue()();
            return true;
        }

        private void CheckRows(string name, string window, bool rightWindow)
        {
            string? wrong = EveryoneSummary.RowsWrong(out bool hasBonus);
            if (wrong == "" && hasBonus && rightWindow) _host.Pass("summary-rows-" + name, $"{_clients + 1} columns and the bonus row in a window of {window}");
            else _host.Fail("summary-rows-" + name, $"{wrong ?? "the summary is not open"}, bonus row {hasBonus}, window {window}");
        }

        private void PutBack()
        {
            _looks.Clear();
            EveryoneSummary.SetLanguage(_language);
            Screen.SetResolution(_width, _height, false);
        }

        private void LeaveSession()
        {
            NetManager.Disconnect();
            _host.Finish();
        }

        private static void Kill(int slot)
        {
            var wizard = GameController.playerScripts[slot];
            wizard.health.CurrentHealthValue = 0;
            wizard.fsm.ChangeState(DeadState, false);
        }

        private float ClosestPair()
        {
            var wizards = GameController.playerScripts;
            float closest = float.MaxValue;
            for (int a = 0; a <= _clients; a++)
                for (int b = a + 1; b <= _clients; b++)
                    if (wizards[a] != null && wizards[b] != null)
                        closest = Mathf.Min(closest, Vector2.Distance(wizards[a].transform.position, wizards[b].transform.position));
            return closest;
        }

        private string? NotRestored()
        {
            var wrong = new List<string>();
            if (GameController.pvp) wrong.Add("friendly fire is still on");
            for (int slot = 0; slot <= _clients; slot++)
            {
                if (slot == Leaver) continue;
                var wizard = GameController.playerScripts[slot];
                if (wizard == null) { wrong.Add($"no wizard {slot}"); continue; }
                int hp = wizard.health.CurrentHealthValue;
                if (wizard.dotManager.HasDot(PoisonDotEffect.poisonStatusStr)) wrong.Add($"wizard {slot} is still poisoned");
                if (_alone && Lies(slot))
                {
                    if (!wizard.IsDead) wrong.Add($"wizard {slot} is up");
                }
                else if (wizard.IsDead || hp <= 0) wrong.Add($"wizard {slot} is down");
                else if (slot != Fallen && hp != MarkerHp(slot)) wrong.Add($"wizard {slot} has {hp} health, not {MarkerHp(slot)}");
            }
            return wrong.Count == 0 ? null : string.Join(", ", wrong.ToArray());
        }

        private Boss? RoomBoss() =>
            AccessTools.Field(typeof(BossRoomEventHandler), "boss").GetValue(_room) as Boss;

        private bool RoomFlag(string field) =>
            (bool)AccessTools.Field(typeof(BossRoomEventHandler), field).GetValue(_room);
    }
}
#endif

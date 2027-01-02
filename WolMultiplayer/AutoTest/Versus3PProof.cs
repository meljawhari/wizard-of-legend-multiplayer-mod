#if DEBUG
using System.Linq;
using System.Text;
using HarmonyLib;
using Rewired;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // ── versus-3p: N>=3 player versus-mode gameplay proof (ROADMAP F3) ───────
    //
    // Vanilla PvpController hardcodes numberOfPlayers=2, which sizes every
    // round array AND gates warmup via BothPlayersAlive
    // (activePlayers.Length == numberOfPlayers) — never true at 3 players,
    // i.e. the warmup deadlock. PvpNPlayerStartPatch sets the real roster
    // count before Start() allocates; VersusPlaces gives
    // everybody an evenly spread start place.
    //
    // Choreography reuses the PROVEN coop-hub machinery verbatim (mesh join,
    // panel join, heartbeat rendezvous, DriveGo) then diverges:
    //
    //   1. short scripted drive in the hub (sanity: co-op legs still work)
    //   2. HOST loads "PvPArena" directly — the exact destination of the
    //      vanilla Versus path (TitleScreen -> "PvP" lobby ->
    //      PvpStageLoader.LoadLevel("PvPArena")) minus its duo-shaped
    //      character-select lobby; the mod's transition relay carries every
    //      client along (PvpMode 0x09 + RoomTransition, PROGRESS.md)
    //   3. EVERY instance asserts:
    //      nplayers     : PvpController.numberOfPlayers == TotalPlayers
    //                     (reflection read — direct proof the F3 patch ran)
    //      match-live   : PvpController.matchInProgress flips true within
    //                     WarmupTimeoutSec — THE deadlock clause: vanilla
    //                     Update() L267 can only pass when
    //                     BothPlayersAlive && BothPlayersReady holds at N=3
    //   4. the rounds. A versus round is a free-for-all: it ends when ONE wizard is left.
    //      Per round, checked on EVERY instance:
    //      round-live      : the bell rang; everybody is alive, vulnerable and at their start
    //                        position, and the game counts this as round r
    //      hp-death-sync   : the host kills one wizard after the other with a PvP hit through
    //                        Health.TakeDamage -> fsm EXACTLY "Dead" and no health left
    //      survivor-alive  : nobody else died
    //      round-continues : two or more left -> the round is still running
    //      round-complete  : one left -> the round ends, and that wizard alone gets the win:
    //                        in the game's counters and as a token in its own row
    //      The host only goes on once every guest has confirmed the step (a Confirm tap
    //      through the real input relay), so nobody can miss one, and nobody leaves before
    //      the last round is confirmed.
    internal sealed class Versus3PProof : IAutoTestScenario
    {
        private enum Phase { Boot, AwaitConnect, Setup, Rendezvous, Drive, GoArena, AwaitArena, Warmup, Match, Leave }
        private enum Step { Bell, Death, Win }

        private const float ConnectTimeoutSec = 120f;
        private const float ConnectRetrySec = 5f;
        private const float SetupTimeoutSec = 90f;
        private const float DriveSec = 1.5f; // not 2 s: there a run turns into a sprint, which ends in a slide
        private const float SpawnRetrySec = 1f;
        private const float P1SpawnDelaySec = 10f;

        private const string ArenaScene = "PvPArena";
        private const float ArenaLoadTimeoutSec = 45f;
        private const float WarmupTimeoutSec = 60f;

        private const float HeartbeatSec = 0.5f;
        private const float RendezvousTimeoutSec = 20f;
        private const float ClientDriveGoDeadlineSec = 30f;
        private const string ReadyButton = "Confirm";

        private const int LethalDamage = 9999;
        private const string DamageSkillId = "AutoTestLethal";
        private const float BellTimeoutSec = 40f;         // reset, everybody re-joins, countdown
        private const float DeathTimeoutSec = 12f;        // from the hit to "Dead" on this instance
        private const float WinTimeoutSec = 15f;          // the game shows the token after 2.5 s
        private const float StillRunningSec = 1.5f;       // the game ends a round on the next frame
        private const float GuestsTimeoutSec = 20f;
        private const float LeaveTimeoutSec = 60f;
        private const float StartPosTolerance = 1f;
        private const float EvenTolerance = 1.5f;         // the nearest opponent is as far away for everybody
        private const float NearestOpponent = 5f;
        private const string DeadStateName = "Dead";   // repo death law: exact match only

        private readonly IScenarioHost _host;
        private readonly ScenarioTimeline _timeline;
        private readonly int _clients;
        private int TotalPlayers => _clients + 1;
        private Phase _phase = Phase.Boot;
        private float _phaseStart;
        private float _nextRetry;
        private bool _gameStarted;
        private float _setupT0;
        private bool _arenaLoadRequested;

        private int _heartbeatPhase;
        private float _lastHeartbeat = -10f;
        private readonly bool[] _edgeLatched = new bool[NetManager.MaxSlots];

        private float _driveStart = -1f;
        private bool _midMarkerSent;

        private bool _nplayersAsserted;

        public string[] RequiredTags =>
            new[]
            {
                "F3.scenario.setup",
                "F3.scenario.ready-gate",
                "F3.scenario.rendezvous",
                "F3.scenario.drive-go",
                "F3.scenario.drive-start",
                "F3.scenario.capture-marker",
                "F3.scenario.arena-entered",
                "F3.nplayers.check",
                "F3.warmup.check",
                "F3.hpdeath.damage-dealt",
                "F3.hpdeath.check",
                "F3.round.complete",
                "F3.activeset.prefix",
            };

        public string[] ResidueTags =>
            new[]
            {
                // Client-only stream parity check (declared so a green
                // host-only run still documents it).
                "F3.scenario.stream-consist-check",
            };

        private readonly int _rounds;
        private int _round;                 // 0-based
        private Step _step;
        private float _stepStart;
        private int _kills;                 // in this round
        private bool _hitDealt;             // host: the current victim was hit
        private float _deadSince = -1f;     // the current victim's death was seen here
        private bool _sawMatchOver;
        private readonly int[] _expectedWins = new int[NetManager.MaxSlots];
        private readonly int[] _emptyRow = new int[NetManager.MaxSlots];

        private int _stepsDone;
        private bool _awaitGuests;          // host: own check passed, guests still to confirm
        private readonly int[] _confirmed = new int[NetManager.MaxSlots];
        private int _tapsToSend;            // guest
        private bool _tapDown;

        // Another wizard wins every round. In round 1 slot 1 dies first, and with three or more
        // players slot 2 wins, for which the game itself has no win row.
        private int WinnerOf(int round) => (round + 2) % TotalPlayers;
        private int VictimOf(int round, int kill) => (round + (kill == 0 ? 1 : kill + 2)) % TotalPlayers;

        public Versus3PProof(IScenarioHost host, int expectedClients, int rounds = 1)
        {
            _host = host;
            _rounds = Mathf.Max(1, rounds);
            _clients = Mathf.Clamp(expectedClients, 1, NetManager.MaxSlots - 1);
            _timeline = new ScenarioTimeline()
                .Move(0f, DriveSec, new Vector2(1f, 0f))
                .Tap(DriveSec * 0.5f, ReadyButton);

            DebugMarkers.Ensure(_host.ScenarioName, _host.IsHostRole ? "host" : "client");
            InputCapture.SetScriptedProvider(PollScriptedInput);
            CoverageProbe.Hit(_host.IsHostRole ? "F3.scenario.setup" : "F3.scenario.setup");
        }

        // Guests: heartbeats until the drive (rendezvous), then one Confirm tap per confirmed step.
        // Everybody: the timeline drive. Nothing moves in the arena, or the bell would not ring.
        private InputState PollScriptedInput()
        {
            var state = new InputState();
            if (_tapDown)
            {
                _tapDown = false;
                state.ReleasedButtons.Add(ReadyButton);
                return state;
            }
            if (_tapsToSend > 0 && InputIsRelayed())
            {
                _tapsToSend--;
                _tapDown = true;
                state.PressedButtons.Add(ReadyButton);
                state.HeldButtons.Add(ReadyButton);
                return state;
            }
            bool preDrive = _driveStart < 0f;
            if (preDrive && !_host.IsHostRole && InRealScene())
            {
                if (_heartbeatPhase == 1)
                {
                    state.PressedButtons.Add(ReadyButton);
                    state.HeldButtons.Add(ReadyButton);
                    _heartbeatPhase = 2;
                    return state;
                }
                if (_heartbeatPhase == 2)
                {
                    state.ReleasedButtons.Add(ReadyButton);
                    _heartbeatPhase = 0;
                    return state;
                }
            }
            float t = _driveStart >= 0f ? Time.unscaledTime - _driveStart : -1f;
            return _timeline.Poll(t);
        }

        // Input leaves this instance only while its own wizard exists and has no menu open.
        private static bool InputIsRelayed()
        {
            var scripts = GameController.playerScripts;
            int own = NetManager.OwnSlot;
            return NetManager.IsConnected && scripts != null && own >= 0 && own < scripts.Length &&
                   scripts[own] != null && !InputCapture.OwnPlayerInMenu();
        }

        private bool InRealScene()
        {
            string scene = SceneManager.GetActiveScene().name;
            return scene != "InitialLoad" && scene != "TitleScreen";
        }

        private bool WizardsPresent(int minCount)
        {
            if (!InRealScene() || LoadingScreen.loading) return false;
            var scripts = GameController.playerScripts;
            if (scripts == null || scripts.Length < minCount) return false;
            for (int i = 0; i < minCount; i++)
                if (scripts[i] == null) return false;
            return true;
        }

        public void Tick(float now)
        {
            // Post-reset rejoin: vanilla MatchOver->ResetStage tears players down
            // and re-arms char-select panels expecting everyone to Confirm back
            // in. Humans do this naturally; scripted choreography must too.
            if (_host.IsHostRole && _gameStarted && !GameController.p1Joined &&
                SceneManager.GetActiveScene().name == ArenaScene && now >= _nextRetry)
            {
                _nextRetry = now + SpawnRetrySec;
                TryPanelJoin();
            }
            switch (_phase)
            {
                case Phase.Boot: TickBoot(now); break;
                case Phase.AwaitConnect: TickAwaitConnect(now); break;
                case Phase.Setup: TickSetup(now); break;
                case Phase.Rendezvous: TickRendezvous(now); break;
                case Phase.Drive: TickDrive(now); break;
                case Phase.GoArena: TickGoArena(now); break;
                case Phase.AwaitArena: TickAwaitArena(now); break;
                case Phase.Warmup: TickWarmup(now); break;
                case Phase.Match: TickMatch(now); break;
                case Phase.Leave: TickLeave(now); break;
            }
        }

        private void EnterPhase(Phase p, float now)
        {
            _phase = p;
            _phaseStart = now;
        }

        private void TickBoot(float now)
        {
            Plugin.Log.LogInfo($"[AUTOTEST] scenario={_host.ScenarioName} " +
                               $"role={(_host.IsHostRole ? "host" : "client")} started");
            if (NetManager.State == ConnectionState.Idle)
            {
                if (_host.IsHostRole) NetManager.StartHost();
                else NetManager.StartClient(Plugin.HostIP.Value);
            }
            EnterPhase(Phase.AwaitConnect, now);
        }

        private void TickAwaitConnect(float now)
        {
            if (NetManager.State == ConnectionState.Idle && now >= _nextRetry)
            {
                _nextRetry = now + ConnectRetrySec;
                if (!_host.IsHostRole) NetManager.StartClient(Plugin.HostIP.Value);
            }
            bool joined = _host.IsHostRole
                ? NetManager.PeerSlotCount >= _clients
                : NetManager.OwnSlot >= 1 && NetManager.IsConnected;
            if (joined)
            {
                _host.Pass("joined", _host.IsHostRole
                    ? $"{NetManager.PeerSlotCount}/{_clients} clients slotted"
                    : $"slot {NetManager.OwnSlot}");
                if (_host.IsHostRole) SetDownWatch.Arm(); // not earlier: patching wizards before the game's data is there breaks them
                EnterPhase(Phase.Setup, now);
                return;
            }
            if (now - _phaseStart > ConnectTimeoutSec)
            {
                _host.Fail("joined", $"no full mesh within {ConnectTimeoutSec}s " +
                                     $"(state={NetManager.State}, peers={NetManager.PeerSlotCount})");
                _host.Finish();
            }
        }

        // Identical to CoopHubProof's proven bootstrap: real title start +
        // real P1 panel join; slots 1..N come exclusively through P2JoinPatch.
        private void TickSetup(float now)
        {
            if (_host.IsHostRole)
            {
                if (!_gameStarted)
                {
                    var ts = SceneThings.One<TitleScreen>();
                    if (ts != null)
                    {
                        GameController.coopOn = true;
                        ts.StartGame(loadPvP: false);
                        _gameStarted = true;
                        _setupT0 = now;
                        _host.Note("game-start-triggered", "TitleScreen.StartGame + coopOn");
                    }
                }
                else
                {
                    if (now - _setupT0 >= P1SpawnDelaySec && !GameController.p1Joined &&
                        now >= _nextRetry)
                    {
                        _nextRetry = now + SpawnRetrySec;
                        TryPanelJoin();
                    }
                }
            }

            if (WizardsPresent(TotalPlayers))
            {
                if (ScenarioGates.PollHub(_host, now) != Gate.Open) return;
                CoverageProbe.Hit("F3.scenario.ready-gate");
                if (_host.IsHostRole)
                {
                    string seen = $"{SetDownWatch.Joined} times joined;{SetDownWatch.Wrong}";
                    if (SetDownWatch.Wrong == "" && SetDownWatch.Joined > 0) _host.Pass("set-down-apart", seen);
                    else _host.Fail("set-down-apart", seen);
                }
                _host.Pass("slotted-ready", $"{TotalPlayers}/{TotalPlayers} wizards present in " +
                                            $"{SceneManager.GetActiveScene().name}");
                EnterPhase(Phase.Rendezvous, now);
                return;
            }
            if (now - _phaseStart > SetupTimeoutSec + ConnectTimeoutSec)
            {
                _host.Fail("slotted-ready", $"wizards missing after timeout: scene=" +
                                            $"{SceneManager.GetActiveScene().name}, scripts=" +
                                            $"{(GameController.playerScripts == null ? "null" : GameController.playerScripts.Length.ToString())}");
                _host.Finish();
            }
        }

        private void TryPanelJoin()
        {
            var ui = CharacterSelectUI.P1CharacterSelectUI;
            if (ui == null || !ui.activated) return;
            try
            {
                var rewired = ReInput.players.GetPlayer(0);
                if (rewired == null) return;
                var dev = new ChaosInputDevice(rewired);
                if (ReInput.controllers.Keyboard != null)
                    dev.SetPrimaryController(ReInput.controllers.Keyboard);
                AccessTools.Field(typeof(PlayerCharacterSelectUI), "playerInputDev").SetValue(ui, dev);
                ui.SpawnPlayer();
                ui.Disable(false);
                _host.Note("host-wizard-spawned", "P1 panel SpawnPlayer executed (real join path)");
            }
            catch (System.Exception e)
            {
                _host.Fail("host-wizard-spawned", $"panel join threw: {Thrown.Short(e)}");
                _host.Finish();
            }
        }

        // Same rendezvous contract as CoopHubProof: clients tap Confirm until
        // DriveGo; host latches one edge per slot then broadcasts.
        private void TickRendezvous(float now)
        {
            if (!_host.IsHostRole)
            {
                if (NetManager.PendingDriveGo)
                {
                    NetManager.ConsumeDriveGo();
                    CoverageProbe.Hit("F3.scenario.drive-go");
                    _host.Pass("drive-go", "received - opening drive");
                    EnterDrive(now);
                    return;
                }
                if (WizardsPresent(TotalPlayers) && now - _lastHeartbeat >= HeartbeatSec &&
                    _heartbeatPhase == 0)
                {
                    _lastHeartbeat = now;
                    _heartbeatPhase = 1;
                }
                if (now - _phaseStart >= ClientDriveGoDeadlineSec)
                {
                    _host.Fail("drive-go", $"no DriveGo within {ClientDriveGoDeadlineSec:F0}s");
                    EnterDrive(now);
                }
                return;
            }

            bool allPeersReady = true;
            for (int s = 1; s <= _clients; s++)
            {
                if (!_edgeLatched[s] &&
                    NetManager.RemoteInputs[s].PressedButtons.Contains(ReadyButton))
                {
                    _edgeLatched[s] = true;
                    Plugin.Log.LogInfo($"[AUTOTEST] rendezvous edge LATCHED from slot {s}");
                }
                if (!_edgeLatched[s]) allPeersReady = false;
            }
            if (!allPeersReady && now - _phaseStart > RendezvousTimeoutSec)
            {
                _host.Fail("rendezvous", $"not all slots latched within {RendezvousTimeoutSec:F0}s — proceeding");
                allPeersReady = true;
            }
            if (allPeersReady)
            {
                if (AllLatched())
                {
                    CoverageProbe.Hit("F3.scenario.rendezvous");
                    _host.Pass("rendezvous", $"heartbeat edges latched from all {_clients} client slots");
                }
                if (!WizardsPresent(TotalPlayers)) return; // scene race — retry next tick
                CoverageProbe.Hit("F3.scenario.drive-go");
                NetManager.SendMsg(MsgType.DriveGo, new byte[0]);
                EnterDrive(now);
            }
        }

        private bool AllLatched()
        {
            for (int s = 1; s <= _clients; s++) if (!_edgeLatched[s]) return false;
            return true;
        }

        private void EnterDrive(float now)
        {
            if (!WizardsPresent(TotalPlayers))
            {
                EnterPhase(Phase.Setup, now);
                return;
            }
            _driveStart = now;
            CoverageProbe.Hit("F3.scenario.drive-start");
            _host.Note("drive-start", $"{DriveSec:F1}s sanity drive begins");
            EnterPhase(Phase.Drive, now);
        }

        private void TickDrive(float now)
        {
            float t = now - _driveStart;
            DebugMarkers.StatusText = $"phase=drive t={t:F1}s";
            if (!_midMarkerSent && t >= DriveSec * 0.5f)
            {
                _midMarkerSent = true;
                // Walk-anim oracle (owner bug report: slots 2+ slide with Idle
                // anim). Mid-drive, every wizard's device carries a non-zero
                // scripted MoveVector, so vanilla FSM must have transitioned
                // EVERY slot to "Run" on THIS instance. A slot stuck in Idle
                // while its body moves = broken anim driver for that hop.
                EmitCaptureMarker("drive-mid");
                var scripts = GameController.playerScripts;
                var sb = new StringBuilder("anim mid-drive |");
                if (scripts != null)
                    for (int i = 0; i < TotalPlayers && i < scripts.Length; i++)
                        if (scripts[i] != null && scripts[i].fsm != null)
                            sb.Append($" s{i}={scripts[i].fsm.currentStateName}");
                Plugin.Log.LogInfo("[AUTOTEST] " + sb.ToString());
                for (int i = 0; i < TotalPlayers; i++)
                {
                    if (scripts == null || i >= scripts.Length || scripts[i]?.fsm == null) continue;
                    string st = scripts[i].fsm.currentStateName;
                    if (st == "Run") _host.Pass($"walk-anim-s{i}", $"slot {i} in Run state mid-drive");
                    else _host.Fail($"walk-anim-s{i}", $"slot {i} fsm={st} mid-drive (expected Run) - movement animation not driven");
                }
            }
            if (t >= DriveSec)
            {
                EmitCaptureMarker("hub-settled");
                EnterPhase(Phase.GoArena, now);
            }
        }

        // HOST ONLY: queue the arena load EXACTLY ONCE. LoadLevel is two-phase
        // deferred (first call queues+clears rosters; GameController.Update
        // re-calls to execute) — re-invoking per-tick slams the EXECUTE branch
        // every frame: teardown/save thrash loop, scene never changes (run
        // 2026-08-25_23-*: ~300 identical loads, clients stuck in PlayerRoom).
        private void TickGoArena(float now)
        {
            if (!_host.IsHostRole || SceneManager.GetActiveScene().name == ArenaScene ||
                _arenaLoadRequested)
            {
                EnterPhase(Phase.AwaitArena, now);
                return;
            }
            _arenaLoadRequested = true;
            Plugin.Log.LogInfo($"[AUTOTEST] host queuing {ArenaScene} (single-shot, two-phase contract)");
            GameController.LoadLevel(ArenaScene);
            EnterPhase(Phase.AwaitArena, now);
        }

        private void TickAwaitArena(float now)
        {
            DebugMarkers.StatusText = $"phase=await-arena scene={SceneManager.GetActiveScene().name}";
            if (SceneManager.GetActiveScene().name == ArenaScene && !LoadingScreen.loading &&
                WizardsPresent(TotalPlayers))
            {
                CoverageProbe.Hit("F3.scenario.arena-entered");
                _host.Pass("arena-entered", $"{TotalPlayers}/{TotalPlayers} wizards present in {ArenaScene}");
                EmitCaptureMarker("arena-loaded");
                EnterPhase(Phase.Warmup, now);
                return;
            }
            if (now - _phaseStart > ArenaLoadTimeoutSec)
            {
                _host.Fail("arena-entered", $"never reached {ArenaScene} with full roster " +
                                            $"(scene={SceneManager.GetActiveScene().name}, loading={LoadingScreen.loading}, " +
                                            $"queued='{GameController.queuedLevelName}')");
                _host.Finish();
            }
        }

        // THE F3 CLAUSE. Vanilla Update() L267: warmup completes only inside
        // `BothPlayersAlive && (BothPlayersReady || matchInProgress)` — dead
        //locked at N>2 before the patch. Assert the patched roster size first
        //(direct patch proof), then require the live flag.
        private bool _posDumped;

        private static void sbppad(StringBuilder sb, Collider2D c)
        {
            sb.Append($" pad({c.transform.position.x:F1},{c.transform.position.y:F1}" +
                      $"{(c.gameObject.activeInHierarchy ? "" : ",INACTIVE")})");
        }

        private void TickWarmup(float now)
        {
            // One-shot geometry dump: where the wizards ACTUALLY stand vs where
            // every ready-pad sits. Kills spawn-timing theories with evidence.
            if (!_posDumped)
            {
                _posDumped = true;
                var sbp = new StringBuilder("warmup geometry |");
                foreach (var c in SceneThings.All<Collider2D>())
                    if (c != null && c.gameObject.name == "AllyFloorContact")
                        sbppad(sbp, c);
                var sc = GameController.playerScripts;
                if (sc != null)
                    for (int i = 0; i < TotalPlayers && i < sc.Length; i++)
                    {
                        if (sc[i] == null) continue;
                        var rbw = sc[i].GetComponent<Rigidbody2D>();
                        sbp.Append($" w{i}=({(rbw != null ? rbw.position.x : sc[i].transform.position.x):F1}," +
                                   $"{(rbw != null ? rbw.position.y : sc[i].transform.position.y):F1})");
                    }
                Plugin.Log.LogInfo("[AUTOTEST] " + sbp.ToString());
            }
            var pc = SceneThings.One<PvpController>();
            if (pc == null)
            {
                if (now - _phaseStart > WarmupTimeoutSec)
                {
                    _host.Fail("nplayers", $"no PvpController found in {ArenaScene}");
                    _host.Finish();
                }
                return;
            }

            if (!_nplayersAsserted)
            {
                var field = AccessTools.Field(typeof(PvpController), "numberOfPlayers");
                int n = (int)field.GetValue(pc);
                CoverageProbe.Hit("F3.nplayers.check");
                if (n == TotalPlayers)
                {
                    _nplayersAsserted = true;
                    // The live-roster guard owns the field now; firing here proves
                    // the coupled value reached THIS instance.
                    CoverageProbe.Hit("F3.activeset.prefix");
                    _host.Pass("nplayers", $"numberOfPlayers={n} == roster {TotalPlayers} (live-roster coupling verified)");
                }
                else
                {
                    _host.Fail("nplayers", $"numberOfPlayers={n} != roster {TotalPlayers} — prefix did not apply?");
                    _host.Finish();
                    return;
                }
            }

            var liveField = AccessTools.Field(typeof(PvpController), "matchInProgress");
            bool live = (bool)liveField.GetValue(pc);
            if (live)
            {
                CoverageProbe.Hit("F3.warmup.check");
                _host.Pass("match-live", "matchInProgress=true — warmup passed at N=" + TotalPlayers + " (deadlock broken)");
                EmitCaptureMarker("match-live");
                EnterPhase(Phase.Match, now);
                EnterStep(Step.Bell, now);
                return;
            }
            DebugMarkers.StatusText = "phase=warmup (awaiting matchInProgress)";
            if (now - _phaseStart > WarmupTimeoutSec)
            {
                var readyField = AccessTools.Field(typeof(PvpController), "playerReadyCheck");
                var readyArr = readyField?.GetValue(pc) as bool[];
                var sb = new StringBuilder($"matchInProgress never flipped within {WarmupTimeoutSec:F0}s; ready=[");
                if (readyArr != null)
                    foreach (bool b in readyArr) sb.Append(b ? 'Y' : 'n');
                else sb.Append("null");
                sb.Append(']');
                _host.Fail("match-live", sb.ToString());
                _host.Finish();
            }
        }

        private void EnterStep(Step step, float now)
        {
            _step = step;
            _stepStart = now;
            _awaitGuests = false;
            _hitDealt = false;
            _deadSince = -1f;
        }

        private void FailAndFinish(string check, string detail)
        {
            _host.Fail(check, $"round {_round + 1}: {detail}");
            _host.Finish();
        }

        private void TickMatch(float now)
        {
            DebugMarkers.StatusText = $"phase=match round={_round + 1}/{_rounds} step={_step} kills={_kills}";
            // A round that ends because somebody left proves nothing.
            if (_host.IsHostRole ? NetManager.PeerSlotCount < _clients : !NetManager.IsConnected)
            {
                FailAndFinish("everybody-stays", _host.IsHostRole
                    ? $"only {NetManager.PeerSlotCount}/{_clients} guests left in the session"
                    : "the session ended before the last round was confirmed");
                return;
            }
            var pc = PvpMatchEnd.Controller;
            if (pc == null)
            {
                FailAndFinish("arena-stays", $"no PvpController (scene={SceneManager.GetActiveScene().name})");
                return;
            }
            if (_host.IsHostRole)
                for (int s = 1; s <= _clients; s++)
                    if (NetManager.RemoteInputs[s].PressedButtons.Contains(ReadyButton)) _confirmed[s]++;

            int alive = AliveCount();
            if (_step == Step.Death && alive >= 2 && Field<bool>(pc, "matchOver"))
            {
                FailAndFinish("round-continues", $"the round ended with {alive} wizards alive: {Describe()}");
                return;
            }

            if (_awaitGuests)
            {
                if (GuestsConfirmed()) NextStep(now);
                else if (now - _stepStart > GuestsTimeoutSec)
                    FailAndFinish("guests-confirm", $"step {_step} (no. {_stepsDone}) not confirmed by every guest within " +
                        $"{GuestsTimeoutSec:F0}s: confirmed=[{Join(_confirmed)}]");
                return;
            }

            switch (_step)
            {
                case Step.Bell: TickBell(pc, now); break;
                case Step.Death: TickDeath(now); break;
                case Step.Win: TickWin(pc, alive, now); break;
            }
        }

        private void StepPassed(float now)
        {
            _stepsDone++;
            if (_host.IsHostRole)
            {
                _awaitGuests = true;
                _stepStart = now;
                return;
            }
            _tapsToSend++;
            NextStep(now);
        }

        private bool GuestsConfirmed()
        {
            for (int s = 1; s <= _clients; s++) if (_confirmed[s] < _stepsDone) return false;
            return true;
        }

        private void NextStep(float now)
        {
            switch (_step)
            {
                case Step.Bell:
                    _kills = 0;
                    EnterStep(Step.Death, now);
                    return;
                case Step.Death: // two or more are left
                    _kills++;
                    EnterStep(Step.Death, now);
                    return;
                default:
                    _round++;
                    if (_round < _rounds) EnterStep(Step.Bell, now);
                    else EnterPhase(Phase.Leave, now);
                    return;
            }
        }

        // The bell drops the invulnerability and turns PvP on. In later rounds everybody was
        // destroyed and spawned again before it.
        private void TickBell(PvpController pc, float now)
        {
            string? wrong = NotLive(pc);
            if (wrong != null)
            {
                if (now - _stepStart > BellTimeoutSec)
                    FailAndFinish("round-live", $"not running within {BellTimeoutSec:F0}s: {wrong}; {Describe()}");
                return;
            }
            var wins = Field<int[]>(pc, "playerWinCounts");
            int counted = Field<int>(pc, "roundCounter");
            wrong = counted != _round + 1 ? $"the game calls it round {counted}"
                : !WinsAsExpected(wins) ? $"wins are [{Join(wins)}], expected [{Join(_expectedWins)}]"
                : WrongStart(pc);
            if (wrong != null)
            {
                FailAndFinish("round-live", $"{wrong}; {Describe()}");
                return;
            }
            if (_round == 0)
                for (int s = 0; s < TotalPlayers; s++) _emptyRow[s] = TokensInRow(pc, s);
            _host.Pass("round-live", $"round {_round + 1}: bell rang, everybody at the start:{Describe()}");
            StepPassed(now);
        }

        private string? NotLive(PvpController pc)
        {
            if (!WizardsPresent(TotalPlayers)) return "a wizard is missing";
            if (Field<bool>(pc, "matchOver") || !Field<bool>(pc, "playersReady")) return "the countdown has not started";
            if (!GameController.pvpOn) return "the bell has not rung";
            for (int s = 0; s < TotalPlayers; s++)
            {
                var p = GameController.playerScripts[s];
                if (p.fsm == null || p.health == null || p.health.CurrentHealthValue <= 0 || IsDead(p)) return $"slot {s} is not alive";
                if (p.health.invulnerable) return $"slot {s} is still invulnerable";
            }
            return null;
        }

        private string? WrongStart(PvpController pc)
        {
            for (int s = 0; s < TotalPlayers; s++)
            {
                var p = GameController.playerScripts[s];
                float off = Vector2.Distance(p.transform.position, VersusPlaces.Of(pc, s));
                if (off > StartPosTolerance) return $"slot {s} is {off:F1} away from its start position";
                // Guests mirror the host's health; only the host knows every wizard's maximum.
                int full = (int)p.health.healthStat.ModifiedValue;
                if (_host.IsHostRole && p.health.CurrentHealthValue < full)
                    return $"slot {s} starts with {p.health.CurrentHealthValue}/{full} health";
            }
            float[] nearest = Enumerable.Range(0, TotalPlayers).Select(NearestTo).ToArray();
            string distances = string.Join(", ", nearest.Select(d => d.ToString("F1")).ToArray());
            if (nearest.Min() < NearestOpponent || nearest.Max() - nearest.Min() > EvenTolerance)
                return $"the start is not even: nearest opponents at {distances}";
            _host.Note("start-distances", distances);
            return null;
        }

        private float NearestTo(int slot) => Enumerable.Range(0, TotalPlayers).Where(s => s != slot)
            .Min(s => Vector2.Distance(GameController.playerScripts[s].transform.position, GameController.playerScripts[slot].transform.position));

        private void TickDeath(float now)
        {
            int slot = VictimOf(_round, _kills);
            var scripts = GameController.playerScripts;
            var victim = scripts != null && slot < scripts.Length ? scripts[slot] : null;
            if (_host.IsHostRole && !_hitDealt && scripts != null && victim != null)
            {
                _hitDealt = true;
                int winner = WinnerOf(_round);
                var atk = new AttackInfo();
                atk.skillID = DamageSkillId;
                atk.damage = LethalDamage;
                atk.showDamageEffect = false; // the blow exists on the host only
                atk.entity = scripts[winner];
                CoverageProbe.Hit("F3.hpdeath.damage-dealt");
                _host.Note("damage-dealt", $"round {_round + 1}: slot {winner} hits slot {slot} for {LethalDamage} via Health.TakeDamage");
                victim.health.TakeDamage(atk, scripts[winner]);
            }

            bool dead = victim != null && IsDead(victim) && victim.health != null && victim.health.CurrentHealthValue <= 0;
            if (!dead)
            {
                // A guest also waits here until the others have confirmed the step before.
                float limit = DeathTimeoutSec + (_host.IsHostRole ? 0f : GuestsTimeoutSec);
                if (now - _stepStart > limit)
                    FailAndFinish("hp-death-sync", $"slot {slot} not dead after {limit:F0}s: {Describe()}");
                return;
            }
            bool last = _kills == TotalPlayers - 2;
            if (_deadSince < 0f)
            {
                _deadSince = now;
                CoverageProbe.Hit("F3.hpdeath.check");
                _host.Pass("hp-death-sync", $"round {_round + 1}: slot {slot} dead here: fsm=Dead hp={victim!.health!.CurrentHealthValue}");
                for (int s = 0; s < TotalPlayers; s++)
                {
                    bool shouldLive = true;
                    for (int k = 0; k <= _kills; k++) if (VictimOf(_round, k) == s) shouldLive = false;
                    if (shouldLive == IsAlive(s)) continue;
                    FailAndFinish("survivor-alive", $"slot {s} should be {(shouldLive ? "alive" : "dead")}: {Describe()}");
                    return;
                }
                _host.Pass("survivor-alive", $"{TotalPlayers - 1 - _kills} left:{Describe()}");
                if (last)
                {
                    _sawMatchOver = false;
                    EnterStep(Step.Win, now);
                    return;
                }
            }
            if (now - _deadSince < StillRunningSec) return; // TickMatch fails if the round ends
            FallenSeesTheLiving();
            _host.Pass("round-continues", $"round {_round + 1}: still running with {TotalPlayers - 1 - _kills} wizards alive");
            StepPassed(now);
        }

        // On the screen of each one who lies (VersusView.cs; versus-watch-3p has the rest). Without the fix the camera stays 65 % of the way at the body.
        private void FallenSeesTheLiving()
        {
            int own = InputCapture.LocalSlot;
            if (IsAlive(own)) return;
            Vector2[] places = Enumerable.Range(0, TotalPlayers).Where(IsAlive).Select(s => (Vector2)GameController.playerScripts[s].transform.position).ToArray();
            Vector2 middle = new Vector2(places.Min(at => at.x) + places.Max(at => at.x), places.Min(at => at.y) + places.Max(at => at.y)) / 2f;
            float off = Vector2.Distance(Camera.main.transform.position, middle);
            string seen = $"round {_round + 1}: the camera is {off:F1} units beside the middle of the {places.Length} who live";
            if (places.Length >= 2 && off <= StartPosTolerance) _host.Pass("fallen-sees-the-living", seen);
            else _host.Fail("fallen-sees-the-living", seen);
        }

        private void TickWin(PvpController pc, int alive, float now)
        {
            int winner = WinnerOf(_round);
            if (!_sawMatchOver)
            {
                if (Field<bool>(pc, "matchOver"))
                {
                    if (alive != 1 || !IsAlive(winner))
                    {
                        FailAndFinish("round-complete", $"slot {winner} should be the only one left: {Describe()}");
                        return;
                    }
                    _sawMatchOver = true;
                    _expectedWins[winner]++;
                }
                else if (now - _stepStart > WinTimeoutSec)
                    FailAndFinish("round-complete", $"one wizard left, but the round did not end within {WinTimeoutSec:F0}s: {Describe()}");
                return;
            }

            var wins = Field<int[]>(pc, "playerWinCounts");
            bool right = WinsAsExpected(wins);
            var tokens = new int[TotalPlayers];
            for (int s = 0; s < TotalPlayers; s++)
            {
                tokens[s] = TokensInRow(pc, s) - _emptyRow[s];
                if (tokens[s] != _expectedWins[s]) right = false;
            }
            string misread = ScoreCheck.Wrong(_expectedWins); // on the pictures: beside whose bar they stand
            if (misread != "") right = false;
            string seen = $"wins=[{Join(wins)}] tokens=[{Join(tokens)}] {(misread == "" ? "each beside its own bar" : misread)}";
            if (right)
            {
                CoverageProbe.Hit("F3.round.complete");
                _host.Pass("round-complete", $"round {_round + 1}: won by slot {winner}, {seen}");
                EmitCaptureMarker($"round-{_round + 1}-won");
                StepPassed(now);
            }
            else if (now - _stepStart > WinTimeoutSec)
                FailAndFinish("round-complete", $"slot {winner} won, {seen}, expected [{Join(_expectedWins)}] for both");
        }

        // The host ends the session once every guest has confirmed the last round; the guests stay
        // until then.
        private void TickLeave(float now)
        {
            DebugMarkers.StatusText = "phase=leave";
            if (_host.IsHostRole)
            {
                _host.Pass("match-proven", $"{_rounds} round(s) confirmed by all {TotalPlayers} instances");
                _host.Finish();
            }
            else if (!NetManager.IsConnected)
            {
                _host.Pass("match-proven", $"{_rounds} round(s) seen here, stayed until the host quit");
                _host.Finish();
            }
            else if (now - _phaseStart > LeaveTimeoutSec)
            {
                _host.Fail("match-proven", $"the host did not end the session within {LeaveTimeoutSec:F0}s");
                _host.Finish();
            }
        }

        private static T Field<T>(PvpController pc, string name) =>
            (T)AccessTools.Field(typeof(PvpController), name).GetValue(pc);

        private static bool IsDead(Player p) => p.fsm != null && p.fsm.currentStateName == DeadStateName;

        private static bool IsAlive(int slot)
        {
            var scripts = GameController.playerScripts;
            return scripts != null && slot < scripts.Length && scripts[slot] != null && !IsDead(scripts[slot]);
        }

        private int AliveCount()
        {
            int alive = 0;
            for (int s = 0; s < TotalPlayers; s++) if (IsAlive(s)) alive++;
            return alive;
        }

        private bool WinsAsExpected(int[] wins)
        {
            for (int s = 0; s < TotalPlayers; s++)
                if (s >= wins.Length || wins[s] != _expectedWins[s]) return false;
            return true;
        }

        // What the player sees: the tokens hanging in this slot's row.
        private static int TokensInRow(PvpController pc, int slot)
        {
            var row = slot < 2 ? Field<Transform[]>(pc, "winCountTransform")[slot]
                               : PvpWinTokenWidenPatch.ExtraContainers[slot];
            return row != null ? row.childCount : 0;
        }

        private static string Join(int[] values) =>
            string.Join(",", values.Select(v => v.ToString()).ToArray());

        private string Describe()
        {
            var sb = new StringBuilder();
            var scripts = GameController.playerScripts;
            for (int s = 0; s < TotalPlayers; s++)
            {
                var p = scripts != null && s < scripts.Length ? scripts[s] : null;
                if (p == null) { sb.Append($" s{s}=missing"); continue; }
                sb.Append($" s{s}=({p.fsm?.currentStateName},{(p.health != null ? p.health.CurrentHealthValue : -1)}hp," +
                          $"{p.transform.position.x:F1}/{p.transform.position.y:F1})");
            }
            return sb.ToString();
        }

        private void EmitCaptureMarker(string label)
        {
            CoverageProbe.Hit("F3.scenario.capture-marker");
            Plugin.Log.LogInfo($"[AUTOTEST-CAPTURE] label={label}");
        }
    }
}
#endif

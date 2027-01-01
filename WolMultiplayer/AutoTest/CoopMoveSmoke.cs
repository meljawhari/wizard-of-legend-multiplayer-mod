#if DEBUG
using System.Collections.Generic;
using HarmonyLib;
using Rewired;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    internal interface IAutoTestScenario
    {
        void Tick(float now);
        string[] RequiredTags { get; }

        // Declared changed-line tags that may justifiably not fire (ROADMAP §8
        // residue) — enumerated + justified per scenario.
        string[] ResidueTags { get; }
    }

    // ── coop-move-smoke: gameplay-tier scripted-input oracle (DEBUG ONLY) ────
    //
    // The FIRST scenario that proves GAMEPLAY rather than mesh state. Both
    // instances are driven by scripted device input through the identical
    // pipeline human input travels; the assertions measure real simulation
    // displacement on BOTH sides of the wire:
    //
    //   host  : own slot-0 wizard displaced > MinDisplacementUnits  (local-sim leg)
    //           AND its copy of the client wizard displaced          (relay leg)
    //   client: own-slot wizard displaced                            (local-sim leg)
    //           AND its puppet of the host wizard displaced          (authoritative stream)
    //
    // SETUP SCAFFOLDING NOTE (deliberate, documented in PROGRESS.md): getting
    // both wizards INTO a scene uses the established house spawn pattern (P1
    // panel -> real SpawnPlayer(); slot-1 via the real P2JoinPatch path;
    // client puppets from the real PlayerState stream). The SYSTEM UNDER TEST
    // is the input->sim->sync displacement chain, which is fully input-driven;
    // replacing the bootstrap with the real char-select ride is F2's proof.
    internal sealed class CoopMoveSmoke : IAutoTestScenario
    {
        private enum Phase { Boot, AwaitConnect, Setup, DrivePending, Drive, Settle, Asserting, Finished }

        private const float ConnectTimeoutSec = 120f;
        private const float ConnectRetrySec = 5f;
        private const float SetupTimeoutSec = 90f;
        private const float DriveSec = 3f;
        private const float SettleSec = 4f; // covers the dashes and the Skill0 cast that follow the drive
        private const float DashAt = DriveSec + 0.3f;
        private const float CastAt = DriveSec + 1.3f;
        private const float OtherOptionsAt = DriveSec + 2.2f; // the cast is over
        private const float DashAgainAt = DriveSec + 3.2f;
        private const float DashWaitSec = 10f;
        private const float SpawnRetrySec = 1f;

        // Ordering guard constants — see SetupHostSide comment.
        private const float P1SpawnDelaySec = 10f;

        // Rendezvous (deterministic drive start, no new wire messages): once its
        // wizards exist, the CLIENT taps Confirm every HeartbeatSec; those edges
        // ride the REAL input relay (edge queue -> RemoteInputs[1]) and the HOST
        // opens its drive on the first one seen. Proves client readiness BEFORE
        // the host can finish and tear the session down (the race that flaked
        // autotest-runs/2026-08-25_06-27-31).
        private const float HeartbeatSec = 0.5f;
        private const float RendezvousTimeoutSec = 45f;
        private const string HeartbeatButton = "Confirm";

        // Meaningful-but-conservative: far above snap jitter (<1u) and relay
        // noise, far below PlayerRoom's walkable span, so a wall cannot eat it.
        public const float MinDisplacementUnits = 2f;

        // Both wizards run from here past the training dummies at (4.5, 0.5) and (4.5, -1.5). One that
        // gets caught on a dummy runs at half speed on that screen, or is pushed off its line.
        private static readonly Vector2[] StartLine = { new Vector2(0f, 0f), new Vector2(0f, 0.7f) };
        private const float StartLineTolerance = 0.1f;
        private const float TimedFromX = 3f, TimedToX = 12f; // over before the game's running boost
        private const float MinSpeed = 7f; // recorded: free 8.2 to 8.3 u/s, caught on a dummy 4.6 on the host and 6.0 on the guest
        private const float MaxOffLine = 0.08f;    // brushing a dummy moved a wizard by 0.11

        private sealed class Run
        {
            public bool AtStart;
            public float From = -1f, To = -1f; // when it passed the two marks
            public float FromX, ToX, ToY;
        }
        private readonly Run[] _runs = { new Run(), new Run() };

        private readonly IScenarioHost _host;
        private readonly ScenarioTimeline _timeline;
        private Phase _phase = Phase.Boot;
        private float _phaseStart;
        private float _nextRetry;
        private float _driveStart = -1f;
        private bool _midMarkerSent;
        private bool _endMarkerSent;
        private bool _gameStarted;
        private float _setupT0;

        // slot -> baseline body position, captured when Drive opens.
        private readonly Vector2[] _baseline = new Vector2[NetManager.MaxSlots];
        private bool _baselineCaptured;

        // Each wizard's two dashes as this screen ran them. The options differ on the two sides, and both aim up
        // while they face or walk right. First only the guest has Mouse Dash: its dash goes up, the host's right.
        // Then only the host has a controller, and both have Lock Aim, which counts with a controller only: the
        // host's goes up, the guest's right.
        private static readonly Vector2[][] DashWays =
        {
            new[] { Vector2.right, Vector2.up }, new[] { Vector2.up, Vector2.right },
        };
        private readonly List<Vector2>[] _dashes = { new List<Vector2>(), new List<Vector2>() };
        private readonly bool[] _dashing = new bool[2];

        // Rendezvous state (see HeartbeatSec note).
        private int _heartbeatPhase; // 0 idle, 1 pressing this poll, 2 releasing
        private float _lastHeartbeat = -10f;
        private bool _heartbeatTagged;
        private int _heartbeatsSent;
        private bool _heartbeatSeen;

        // ROADMAP §8: the item's declared changed-line tag set. Everything here
        // MUST fire across the GREEN x2 pair except the enumerated residue tags,
        // whose justifications live in PROGRESS.md's F1 section.
        public string[] RequiredTags =>
            new[]
            {
                "F1.capture.provider-poll",
                "F1.capture.any-down-scripted",
                "F1.capture.any-up-scripted",
                "F1.capture.any-held-scripted",
                "F1.capture.any-move-scripted",
                "F1.relay.slot-stamped",
                "F1.inject.sourceof-scripted",
                "F1.inject.scripted-btn-down",
                "F1.inject.scripted-btn-held",
                "F1.inject.scripted-btn-up",
                "F1.inject.scripted-move",
                "F1.inject.scripted-aim",
                "F1.timeline.move-active",
                "F1.timeline.idle",
                "F1.timeline.tap-edge",
                "F1.probe.summary-dump",
                "F1.markers.spawned",
                "F1.markers.rendered",
                "F1.scenario.setup-host",
                "F1.scenario.setup-client",
                "F1.scenario.ready-heartbeat",
                "F1.scenario.rendezvous-met",
                "F1.scenario.drive-start",
                "F1.scenario.displaced-check",
                "F1.scenario.capture-marker",
            };

        // Declared changed-line sites that CANNOT all fire in this scenario, with
        // reasons (ROADMAP §8 residue: <=5% of the declared set, enumerated).
        public string[] ResidueTags => ResidueTags_;

        internal static readonly string[] ResidueTags_ =
        {
            // Exception path of the provider poll — negative-only by design.
            "F1.capture.provider-fault",
        };

        public CoopMoveSmoke(IScenarioHost host)
        {
            _host = host;
            // Movement right for 3s on BOTH roles, with a Confirm tap mid-drive (edge
            // machinery only; PlayerRoom has no reader for it). After the drive two dashes with
            // different options on the two sides (see _dashes); between them one Skill0 tap casts the
            // basic attack: only a running skill is certain to query
            // GetButton and GetButtonUp, which movement alone never does.
            _timeline = new ScenarioTimeline()
                .Move(0f, DriveSec, new Vector2(1f, 0f))
                .Tap(1.5f, "Confirm")
                .Tap(DashAt, "Skill1")
                .Tap(CastAt, "Skill0")
                .Move(DashAgainAt - 0.2f, DashAgainAt + 0.1f, new Vector2(1f, 0f))
                .Tap(DashAgainAt, "Skill1");

            DebugMarkers.Ensure(_host.ScenarioName, _host.IsHostRole ? "host" : "client");
            // Scripted bytes flow through InputCapture from construction; the
            // timeline yields neutral states until the Drive window opens.
            InputCapture.SetScriptedProvider(PollScriptedInput);
            CoverageProbe.Hit(_host.IsHostRole ? "F1.scenario.setup-host" : "F1.scenario.setup-client");
        }

        // Provider callback: elapsed Drive time -> scripted input state.
        private InputState PollScriptedInput()
        {
            var state = new InputState();
            // Client heartbeat edges (pre-drive only): press this poll, release
            // the next — >= 1 sim frame apart, per the edge-spacing rule.
            if (_driveStart < 0f && !_host.IsHostRole)
            {
                if (_heartbeatPhase == 1)
                {
                    state.PressedButtons.Add(HeartbeatButton);
                    state.HeldButtons.Add(HeartbeatButton);
                    _heartbeatPhase = 2;
                    return state;
                }
                if (_heartbeatPhase == 2)
                {
                    state.ReleasedButtons.Add(HeartbeatButton);
                    _heartbeatPhase = 0;
                    return state;
                }
            }
            float t = _driveStart >= 0f ? Time.unscaledTime - _driveStart : -1f;
            state = _timeline.Poll(t);
            if (t >= DriveSec && t < CastAt || t >= OtherOptionsAt) state.AimVector = Vector2.up;
            return state;
        }

        public void Tick(float now)
        {
            LatchDashes();
            // In every frame: the game looks for the controller that was used last.
            if (_driveStart >= 0f) SetOwnOptions(now - _driveStart >= OtherOptionsAt);
            TimeRuns(now);
            switch (_phase)
            {
                case Phase.Boot: TickBoot(now); break;
                case Phase.AwaitConnect: TickAwaitConnect(now); break;
                case Phase.Setup: TickSetup(now); break;
                case Phase.DrivePending: TickDrivePending(now); break;
                case Phase.Drive: TickDrive(now); break;
                case Phase.Settle: TickSettle(now); break;
                case Phase.Asserting: RunAssertions(); break;
            }
        }

        private void EnterPhase(Phase p, float now)
        {
            _phase = p;
            _phaseStart = now;
        }

        private void TickBoot(float now)
        {
            Plugin.Log.LogInfo($"[AUTOTEST] scenario={_host.ScenarioName} role={(_host.IsHostRole ? "host" : "client")} started");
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
                ? NetManager.PeerSlotCount >= 1
                : NetManager.OwnSlot >= 1 && NetManager.IsConnected;
            if (joined)
            {
                _host.Pass("joined", _host.IsHostRole
                    ? $"{NetManager.PeerSlotCount}/1 clients slotted"
                    : $"slot {NetManager.OwnSlot}");
                EnterPhase(Phase.Setup, now);
                return;
            }
            if (now - _phaseStart > ConnectTimeoutSec)
            {
                _host.Fail("joined", $"no session within {ConnectTimeoutSec}s (state={NetManager.State})");
                _host.Finish();
            }
        }

        private void TickSetup(float now)
        {
            var scripts = GameController.playerScripts;

            if (_host.IsHostRole) SetupHostSide(now);
            LatchHeartbeat();

            bool ready = BothWizardsReady(scripts) && !LoadingScreen.loading;
            if (ready)
            {
                if (ScenarioGates.PollHub(_host, now) != Gate.Open) return;
                _host.Pass("puppets-ready", $"slots present in {SceneManager.GetActiveScene().name}");
                // The guest does not run before it sees its wizard there, so this cannot come too late.
                if (_host.IsHostRole)
                    for (int i = 0; i < StartLine.Length; i++) PutAtStart(scripts![i], i);
                EnterPhase(Phase.DrivePending, now);
                return;
            }
            if (now - _phaseStart > SetupTimeoutSec + ConnectTimeoutSec)
            {
                int own = _host.IsHostRole ? 0 : InputCapture.LocalSlot;
                int other = _host.IsHostRole ? 1 : 0;
                string detail = DescribeSetupState(scripts, own, other);
                _host.Fail("puppets-ready", detail);
                _host.Finish();
            }
        }

        private void TickDrivePending(float now)
        {
            if (!_host.IsHostRole)
            {
                // Client: heartbeat while waiting so the host's rendezvous sees
                // a relayed edge; open the own drive after a few beats so the
                // host has ample edges to catch regardless of load skew.
                var scripts = GameController.playerScripts;
                bool readyNow = BothWizardsReady(scripts);
                if (readyNow && now - _lastHeartbeat >= HeartbeatSec)
                {
                    _lastHeartbeat = now;
                    _heartbeatPhase = 1;
                    _heartbeatsSent++;
                    if (!_heartbeatTagged)
                    {
                        _heartbeatTagged = true;
                        CoverageProbe.Hit("F1.scenario.ready-heartbeat");
                    }
                }
                if (_heartbeatsSent < 3 || !readyNow) return;
                int own = NetManager.OwnSlot;
                bool atStart = Vector2.Distance(PlayerStateSync.LastStreamPos[own], StartLine[own]) < StartLineTolerance;
                if (!atStart && now - _phaseStart <= RendezvousTimeoutSec) return;
                if (atStart) PutAtStart(scripts![own], own);
                else _host.Fail("start-line", $"the host did not put slot {own} there within {RendezvousTimeoutSec}s - starting anyway");
                EnterDrive(now);
                return;
            }

            // Host: open the drive on the client's first relayed heartbeat edge
            // (visible until this frame's FlushRemoteInput clears it — Tick runs
            // before that). Bounded wait: proceed anyway so BOTH instances still
            // report full results; the displacement assertions stay honest.
            LatchHeartbeat();
            if (_heartbeatSeen)
            {
                CoverageProbe.Hit("F1.scenario.rendezvous-met");
                EnterDrive(now);
                return;
            }
            if (now - _phaseStart > RendezvousTimeoutSec)
            {
                _host.Fail("rendezvous", $"no relayed heartbeat within {RendezvousTimeoutSec}s — starting anyway");
                EnterDrive(now);
            }
        }

        // Host: the guest sends only three beats, and may do so while this side is still in Setup.
        private void LatchHeartbeat()
        {
            if (_host.IsHostRole && NetManager.RemoteInputs[1].PressedButtons.Contains(HeartbeatButton))
                _heartbeatSeen = true;
        }

        private bool BothWizardsReady(Player[]? scripts)
        {
            if (scripts == null) return false;
            // The client's stream-puppets can transiently materialize while the
            // scene relay is still in flight (InitialLoad) — those die at the
            // scene switch. Never start a drive on them.
            string scene = SceneManager.GetActiveScene().name;
            if (scene == "InitialLoad" || scene == "TitleScreen") return false;
            int own = _host.IsHostRole ? 0 : InputCapture.LocalSlot;
            int other = _host.IsHostRole ? 1 : 0;
            if (own < 0 || own >= scripts.Length || other < 0 || other >= scripts.Length) return false;
            return scripts[own] != null && scripts[other] != null;
        }

        private static string DescribeSetupState(Player[]? scripts, int own, int other)
        {
            return "wizards missing after timeout: "
                + $"scene={SceneManager.GetActiveScene().name}"
                + $", scripts={(scripts == null ? "null" : scripts.Length.ToString())}"
                + $", own[{own}]={(scripts != null && own < scripts.Length && scripts[own] != null)}"
                + $", other[{other}]={(scripts != null && other < scripts.Length && scripts[other] != null)}";
        }

        // HOST bootstrap: real title-menu start action, then the REAL P1 panel
        // join (SpawnPlayer — same method a human Confirm reaches), then wait
        // for the real P2JoinPatch path to materialize slot 1.
        //
        // ORDERING GUARD (flake fix, autotest-runs/2026-08-25_06-27-31 +
        // 2026-08-25_06-47-00): if the host spawns wizards before the client has
        // finished the relayed scene load, the client's stream-puppets
        // materialize in the OLD scene and GameController.LoadLevel phase 2 can
        // NRE mid-flight (intermittent, two distinct IL offsets observed) — the
        // scene never switches and the run cascades. The host therefore waits
        // P1SpawnDelaySec after StartGame before its FIRST wizard spawn, so the
        // client's first relay-load runs on an empty activePlayers list.
        private void SetupHostSide(float now)
        {
            if (!_gameStarted)
            {
                var ts = SceneThings.One<TitleScreen>();
                if (ts == null) return;
                GameController.coopOn = true;              // exactly what "Two Players" does...
                ts.StartGame(loadPvP: false);              // ...minus the local-controller gate
                _gameStarted = true;
                _setupT0 = now;
                _host.Note("game-start-triggered", "TitleScreen.StartGame + coopOn (real title-menu action)");
                return;
            }

            if (now - _setupT0 < P1SpawnDelaySec) return;  // client clean-load window
            if (GameController.p1Joined) return;
            if (now < _nextRetry) return;
            _nextRetry = now + SpawnRetrySec;
            var ui = CharacterSelectUI.P1CharacterSelectUI;
            if (ui == null || !ui.activated) return;

            try
            {
                var rewired = ReInput.players.GetPlayer(0); // backing only — queries intercepted
                if (rewired == null) return;
                var dev = new ChaosInputDevice(rewired);
                if (ReInput.controllers.Keyboard != null)
                    dev.SetPrimaryController(ReInput.controllers.Keyboard);
                AccessTools.Field(typeof(PlayerCharacterSelectUI), "playerInputDev").SetValue(ui, dev);
                ui.SpawnPlayer();                           // real vanilla join: AssignPlayerID ->
                                                            // UpdateActivePlayers -> TeleportToPartner
                ui.Disable(false);
                _host.Note("host-wizard-spawned", "P1 panel SpawnPlayer executed (real join path)");
            }
            catch (System.Exception e)
            {
                _host.Fail("host-wizard-spawned", $"panel join threw: {Thrown.Short(e)}");
                _host.Finish();
            }
            // Slot 1 spawns via the REAL P2JoinPatch path once the P2 panel is
            // active and P1 has joined — no mod-side direct spawn here.
        }

        // CLIENT bootstrap is fully passive: the host's LoadLevel relays over,
        // and both wizards materialize from the authoritative PlayerState
        // stream (TrySpawnPuppet). Nothing to drive here — just observe.

        private void EnterDrive(float now)
        {
            var scripts = GameController.playerScripts;
            if (scripts == null || !BothWizardsReady(scripts))
            {
                // Scene switched under us (client InitialLoad -> PlayerRoom) —
                // re-run setup observation instead of asserting on ghosts.
                EnterPhase(Phase.Setup, now);
                return;
            }
            for (int i = 0; i < NetManager.MaxSlots && i < scripts.Length; i++)
            {
                if (scripts[i] == null) continue;
                var rb = scripts[i].GetComponent<Rigidbody2D>();
                _baseline[i] = rb != null ? rb.position : (Vector2)scripts[i].transform.position;
            }
            _baselineCaptured = true;
            _driveStart = now;
            CoverageProbe.Hit("F1.scenario.drive-start");
            _host.Note("drive-start", $"{DriveSec}s scripted MoveVector=(+1,0) on both roles");
            EnterPhase(Phase.Drive, now);
        }

        private void TickDrive(float now)
        {
            float t = now - _driveStart;
            DebugMarkers.StatusText =
                $"phase=drive t={t:F1}s/{DriveSec:F0}s";
            if (!_midMarkerSent && t >= DriveSec * 0.5f)
            {
                _midMarkerSent = true;
                EmitCaptureMarker("drive-mid");
                string? wrong = OwnPrompts.Wrong();
                // Nothing on this stretch has a prompt, so one is asked for above each wizard.
                int own = InputCapture.LocalSlot;
                bool mine = OwnPrompts.ComesUpOver(GameController.playerScripts[own]), others = OwnPrompts.ComesUpOver(GameController.playerScripts[1 - own]);
                if (wrong == null && mine && !others) _host.Pass("own-prompts", "one above the own wizard is seen here, one above the other player's is not");
                else _host.Fail("own-prompts", $"{wrong ?? "none left over"}; seen above the own wizard={mine}, above the other={others}");
            }
            if (t >= DriveSec) EnterPhase(Phase.Settle, now);
        }

        private void TickSettle(float now)
        {
            DebugMarkers.StatusText = "phase=settle";
            // The two drives do not start together, so the other wizard's dash may come later.
            bool dashed = _dashes[0].Count >= DashWays[0].Length && _dashes[1].Count >= DashWays[1].Length;
            if (now - _phaseStart >= (dashed ? SettleSec : SettleSec + DashWaitSec))
                EnterPhase(Phase.Asserting, now);
        }

        private static void PutAtStart(Player wizard, int slot) => HostPlaces.Put(wizard, StartLine[slot]);

        // The other side's wizard may start before this side's own drive does.
        private void TimeRuns(float now)
        {
            var scripts = GameController.playerScripts;
            for (int i = 0; scripts != null && i < _runs.Length && i < scripts.Length; i++)
            {
                if (scripts[i] == null) continue;
                var run = _runs[i];
                Vector2 at = scripts[i].transform.position;
                if (Vector2.Distance(at, StartLine[i]) < StartLineTolerance) run.AtStart = true;
                if (!run.AtStart) continue;
                if (run.From < 0f && at.x >= TimedFromX)
                {
                    run.From = now;
                    run.FromX = at.x;
                }
                if (run.From >= 0f && run.To < 0f && at.x >= TimedToX)
                {
                    run.To = now;
                    run.ToX = at.x;
                    run.ToY = at.y;
                }
            }
        }

        // Both screens are held to the speed of a free wizard, so they also agree with each other.
        private void CheckRun(int slot, string kind)
        {
            var run = _runs[slot];
            if (run.To <= run.From)
            {
                _host.Fail($"run-speed-{kind}", $"slot {slot} never ran from x={TimedFromX} to x={TimedToX} (seen at the start: {run.AtStart})");
                return;
            }
            float speed = (run.ToX - run.FromX) / (run.To - run.From);
            float offLine = Mathf.Abs(run.ToY - StartLine[slot].y);
            string detail = $"slot {slot} ran past the dummies at {speed:F2} u/s (need {MinSpeed}), {offLine:F2}u off its line (max {MaxOffLine})";
            if (speed >= MinSpeed && offLine <= MaxOffLine) _host.Pass($"run-speed-{kind}", detail);
            else _host.Fail($"run-speed-{kind}", detail);
        }

        private void LatchDashes()
        {
            var scripts = GameController.playerScripts;
            for (int i = 0; scripts != null && i < scripts.Length && i < _dashes.Length; i++)
            {
                bool dashing = scripts[i] != null && scripts[i].fsm != null && scripts[i].fsm.currentState is Player.BaseDashState;
                if (dashing && !_dashing[i]) _dashes[i].Add(scripts[i].movement.dashVector);
                _dashing[i] = dashing;
            }
        }

        // For this run only, never saved.
        private void SetOwnOptions(bool second)
        {
            ChaosInputDevice.allowMouseDash = !second && !_host.IsHostRole;
            ChaosInputDevice.lockControllerAim = second;
            var scripts = GameController.playerScripts;
            var own = scripts != null ? scripts[InputCapture.LocalSlot] : null;
            if (own != null && own.inputDevice != null)
                own.inputDevice.inputScheme = second && _host.IsHostRole ? ChaosInputDevice.InputScheme.Gamepad : ChaosInputDevice.InputScheme.Keyboard;
        }

        // Window-capture hook: the harness watches for these lines and snaps
        // this instance into the run dir (capture_<label>_<role>.png).
        private void EmitCaptureMarker(string label)
        {
            CoverageProbe.Hit("F1.scenario.capture-marker");
            Plugin.Log.LogInfo($"[AUTOTEST-CAPTURE] label={label}");
        }

        private void RunAssertions()
        {
            DebugMarkers.StatusText = "phase=assert";
            // Positions are frozen from here on — emit the end-of-drive capture
            // marker NOW so the harness snapshots settled wizards.
            if (!_endMarkerSent)
            {
                _endMarkerSent = true;
                EmitCaptureMarker("drive-end");
            }
            var scripts = GameController.playerScripts;
            if (!_baselineCaptured || scripts == null)
            {
                _host.Fail("displaced", "no baseline or players vanished before assertion");
                _host.Finish();
                return;
            }

            int own = _host.IsHostRole ? 0 : InputCapture.LocalSlot;
            int other = _host.IsHostRole ? 1 : 0;
            CheckDisplacement(scripts, own, "own");
            CheckDisplacement(scripts, other, "remote");
            CheckRun(own, "own");
            CheckRun(other, "remote");
            CheckDash(own, "own");
            CheckDash(other, "remote");
            _host.Finish();
        }

        private void CheckDash(int slot, string kind)
        {
            for (int i = 0; i < 2; i++)
            {
                Vector2 went = i < _dashes[slot].Count ? _dashes[slot][i] : Vector2.zero, want = DashWays[slot][i];
                string check = (i == 0 ? "dash-direction-" : "dash-direction-other-options-") + kind;
                string detail = $"slot {slot} dashed ({went.x:F2},{went.y:F2}), must be ({want.x:F0},{want.y:F0})";
                bool right = Vector2.Dot(went.normalized, want) > 0.9f;
                if (right) _host.Pass(check, detail);
                else _host.Fail(check, detail);
                // Of the two, only the host's wizard has a controller, so only its dash shows the lock. For the coverage checklist.
                if (i == 1 && slot == 0 && right) _host.Pass("option.lockControllerAim", detail);
            }
        }

        private void CheckDisplacement(Player[] scripts, int slot, string kind)
        {
            if (slot < 0 || slot >= scripts.Length || scripts[slot] == null)
            {
                _host.Fail($"displaced-{kind}", $"slot {slot} has no player at assertion time");
                return;
            }
            var rb = scripts[slot].GetComponent<Rigidbody2D>();
            Vector2 nowPos = rb != null ? rb.position : (Vector2)scripts[slot].transform.position;
            float disp = Vector2.Distance(nowPos, _baseline[slot]);
            CoverageProbe.Hit("F1.scenario.displaced-check");
            string detail = $"slot {slot} moved {disp:F2}u (need > {MinDisplacementUnits}u) " +
                            $"base=({_baseline[slot].x:F1},{_baseline[slot].y:F1}) " +
                            $"now=({nowPos.x:F1},{nowPos.y:F1})";
            if (disp > MinDisplacementUnits) _host.Pass($"displaced-{kind}", detail);
            else _host.Fail($"displaced-{kind}", detail);
        }
    }
}
#endif

#if DEBUG
using System.Collections.Generic;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // ── Agentic test driver (DEBUG BUILDS ONLY) ──────────────────────────────
    //
    // Lets the coding agent run two-instance tests WITHOUT a human at the keys.
    // A Release build contains none of this code (#if DEBUG); in Debug builds it
    // is INERT unless [AutoTest]Scenario is set in dev.wol.multiplayer.cfg — so
    // normal play is unaffected.
    //
    // Model: BOTH instances launch with the same scenario name and complementary
    // Role values (host/client, set per-instance by run-autotest.ps1). The runner
    // drives our own seams directly (NetManager.StartHost/StartClient — no menu
    // navigation, no synthetic input), asserts observable state each frame, emits
    // grep-able verdict lines, quits the game, and lets the PowerShell harness
    // collect the results from both BepInEx logs.
    //
    // Runs use a sandbox save (SaveSandbox.cs): the real save and Steam achievements stay
    // untouched, and no scenario ticks before SaveSandbox.Ready.
    //
    // A new scenario is a class tagged [Scenario("name")] (ScenarioAttribute.cs). The switch
    // below only serves the older ones.
    //
    // Log contract (the harness parses exactly these):
    //   [AUTOTEST] PASS <check> <detail>
    //   [AUTOTEST] FAIL <check> <detail>
    //   [AUTOTEST] FAIL exception <type: message, where>   (thrown by the scenario; ends the run)
    //   [AUTOTEST] FAIL other-game <role: why>   (another game ended with an error; ends the run here too)
    //   [AUTOTEST] note <name> <detail>          (information, never a check)
    //   [AUTOTEST-RESULT] scenario=<s> role=<r> passed=<n> failed=<m>
    internal sealed class AutoTestRunner : IScenarioHost
    {
        private enum Phase { Boot, AwaitConnect, Soak, Done, Quitting }

        private readonly string _scenario;
        private readonly bool _isHostRole;
        // Pluggable gameplay-tier scenarios (coop-move-smoke and successors).
        // Legacy mesh scenarios stay on the phase machine below.
        private readonly IAutoTestScenario? _scenarioImpl;
        private Phase _phase = Phase.Boot;

        private float _phaseStart;
        private float _nextConnectAttempt;
        private float _quitAt = -1f;
        private bool _rttPassed;
        private bool _started;
        private System.Exception? _startFault;
        private bool _faulted;
        private readonly System.DateTime _began = System.DateTime.UtcNow;
        private readonly RunOver _runOver;
        private readonly StepFilter _steps = new StepFilter(Plugin.AutoTestScenario.ConfigFile.Bind("AutoTest", "Cells", "",
            "DEBUG BUILDS ONLY. Only these steps of the scenario, parted by commas, * for anything. run-autotest.ps1 -Cells sets it.").Value,
            Plugin.AutoTestScenario.ConfigFile.Bind("AutoTest", "Times", 1, "DEBUG BUILDS ONLY. How often each of the steps in Cells is played. run-autotest.ps1 -Times sets it.").Value);
        private bool _dead; // the run ended with an exception while it was ending

        private readonly List<string> _passes = new List<string>();
        private readonly List<string> _fails = new List<string>();

        // Timeouts are generous: two game boots + Steam startup + scene loads all
        // sit inside the connect window on slow machines.
        private const string RunOverFile = "run-over";
        private const float ConnectTimeoutSec = 90f;
        private const float ConnectRetrySec = 5f;
        private const float SoakSec = 30f;
        private const float MeshSoakSec = 15f;
        private const float SandboxTimeoutSec = 120f;
        private const float RttMaxMs = 250f; // loopback/LAN test — anything higher is a finding

        public AutoTestRunner(string scenario, string role)
        {
            _scenario = scenario;
            _isHostRole = role == "host";
            CoverageProbe.Role = _isHostRole ? "host" : "client";
            Ground.Runner = this;
            Plugin.BeforeForgetting = null;
            GuestClaims.BelieveAll = false; // the scenario that needs it sets it for itself
            LayoutWatch.Watching = true;
            EdgeWatch.Begin();
            TestBlows.Install();
            StartTogether.Begin(scenario, SaveSandbox.Game);
            ReadBehind.Told = what => Plugin.Log.LogWarning("[AUTOTEST] " + what);
            _runOver = new RunOver(new ReadBehind(StageFile.PathOf(RunOverFile)).Last, _began);
            try
            {
                _scenarioImpl = ScenarioAttribute.Create(scenario, this);
                if (_scenarioImpl == null) switch (scenario)
                {
                    case "coop-move-smoke":
                        _scenarioImpl = new CoopMoveSmoke(this);
                        break;
                    case "coop-hub-3":
                        // Expected CLIENT count is parsed from the scenario name so
                        // the acceptance can never drift from the harness's
                        // -Instances count.
                        _scenarioImpl = new CoopHubProof(this, 2);
                        break;
                    case "coop-hub-4":
                        _scenarioImpl = new CoopHubProof(this, 3);
                        break;
                    case "coop-loot-pickup":
                        _scenarioImpl = new CoopLootPickup(this);
                        break;
                    case "versus-3p":
                    case "versus-4p":
                        // F3: N>=3 versus proof (warmup-deadlock fix under fire).
                        // One N-parameterized choreography; the name's trailing
                        // digit sets expected CLIENT count (3p=2, 4p=3).
                        _scenarioImpl = new Versus3PProof(this,
                            scenario == "versus-4p" ? 3 : 2);
                        break;
                    case "versus-rounds-3p":
                        // F3 multi-round: two full rounds (kill -> MatchOver ->
                        // ResetStage -> revival -> next bell) with win-count
                        // advancement asserted on the host.
                        _scenarioImpl = new Versus3PProof(this, 2, 2);
                        break;
                    case "versus-2p":
                        // Duo smoke: proves every F3 patch is duo-neutral.
                        _scenarioImpl = new Versus3PProof(this, 1, 1);
                        break;
                    case "coop-store-3p":
                        _scenarioImpl = new CoopStoreRelayProof(this);
                        break;
                    case "coop-floors-3p":
                        _scenarioImpl = new CoopFloorsProof(this);
                        break;
                    case "coop-clear-3p":
                        _scenarioImpl = new CoopClearProof(this);
                        break;
                    case "versus-duel":
                        // HOLY GRAIL: organic PvP - closed-loop bots, zero mod
                        // damage calls, full telemetry ([DUEL]/[DUEL-HIT]/[DUEL-SUM]).
                        _scenarioImpl = new RealDuelProof(this, 1);
                        break;
                    case "versus-duel-3p":
                    case "versus-duel-4p":
                        _scenarioImpl = new RealDuelProof(this,
                            scenario == "versus-duel-4p" ? 3 : 2);
                        break;

                    case "corrupt-fuzz":
                        _scenarioImpl = new CoopCorruptFuzz(this);
                        break;

                    case "handshake-mismatch":
                        _scenarioImpl = new HandshakeMismatchProof(this);
                        break;
                    case "peer-drop-recovery":
                        _scenarioImpl = new PeerDropRecoveryProof(this);
                        break;
                    case "tcp-regression":
                        // Needs Network/UseUDP=false on BOTH instances — run the
                        // harness with -UseTcp (the scenario also self-gates).
                        _scenarioImpl = new TcpRegressionProof(this);
                        break;
                    case "reconnect-suite":
                        _scenarioImpl = new ReconnectSuiteProof(this);
                        break;
                    case "input-latency":
                        _scenarioImpl = new InputLatencyProof(this);
                        break;
                    case "mirror-probe":
                    case "mirror-probe-early-join":
                        _scenarioImpl = new MirrorProbe(this, scenario == "mirror-probe-early-join");
                        break;
                    case "late-join-replay":
                        _scenarioImpl = new LateJoinReplayProof(this);
                        break;
                }
            }
            catch (System.Exception e) { _startFault = e; } // reported by the first Tick
            StageFile.Boots = false;
            // A provider throw must FAIL the run and quit cleanly — never leave
            // a game process wedged (ROADMAP F1 unhappy path).
            InputCapture.ScriptedFaultListener = detail =>
            {
                FailForAll("scripted-input", detail);
                Finish();
            };
            EnterPhase(Phase.Boot);
        }

        public bool IsHostRole => _isHostRole;
        public string ScenarioName => _scenario;
        public bool Wants(string step) => _steps.Wants(step);
        public bool OnlySome => _steps.IsSet;
        public int Times => _steps.Times;

        /// <summary>Before the first step. False: the run has failed, a name that was asked for is none of a step.</summary>
        public bool StepsAreThere(IEnumerable<string> names)
        {
            string fault = _steps.Refuses(names);
            if (_isHostRole) Plugin.Log.LogInfo("[AUTOTEST] note step-names " + _steps.There);
            if (fault == "") return true;
            Fail("steps-named", fault);
            return false;
        }

        // At once, not when the whole test has been played: "" or why these steps cannot be chosen.
        private string CannotChoose()
        {
            if (!_steps.IsSet || _scenarioImpl == null) return "";
            if (!(_scenarioImpl is IStepTable table) || table.StepNames == null) return "the steps of this test cannot be played alone (docs/BUILDING.md, Some steps alone)";
            return _steps.Times > 1 && table.WhyNotOften != "" ? "-Times does not go with this test: " + table.WhyNotOften : "";
        }
        public Moments Moments { get; } = new Moments();

        private void EnterPhase(Phase p)
        {
            _phase = p;
            _phaseStart = Time.unscaledTime;
        }

        // IScenarioHost surface — scenarios share the runner's log contract.
        public void Pass(string check, string detail)
        {
            if (Moments.Judge(check, true, detail) is string nothing)
            {
                Fail(check, nothing);
                return;
            }
            _passes.Add(check);
            _steps.Judged(check, true);
            Heard("PASS " + check);
            Plugin.Log.LogInfo($"[AUTOTEST] PASS {check} {detail}");
        }

        public void Fail(string check, string detail)
        {
            Moments.Judge(check, false, detail);
            _fails.Add(check);
            _steps.Judged(check, false);
            Heard("FAIL " + check);
            Plugin.Log.LogError($"[AUTOTEST] FAIL {check} {LeftOver.Beside(detail)}");
        }

        public void Note(string name, string detail)
        {
            Heard("note " + name);
            Plugin.Log.LogInfo($"[AUTOTEST] note {name} {detail}");
        }

        // tap-edge stood still twice without a word until its time was up (2026-12-28_15-51-46 and 15-56-44). A test that says nothing for so long
        // says where it stands, and Get-RunVerdict of lane-common.ps1 puts the last such line into the verdict of a game without a result.
        private const float SilentSec = 30f;
        private float _heardAt;
        private string _heard = "nothing yet";

        private void Heard(string word)
        {
            _heard = word;
            _heardAt = Time.unscaledTime;
        }

        private void SayWhereItStands(float now)
        {
            if (now - _heardAt < SilentSec) return;
            _heardAt = now;
            Plugin.Log.LogInfo($"[AUTOTEST] note waits {now - _phaseStart:F0} s into the test, last word {_heard}; {DebugMarkers.StatusText.Replace('\r', ' ').Replace('\n', ' ')}");
        }

        // An exception ends the run as failed. The pump would only log it and call again, and a
        // check that never ran would go unnoticed.
        public void Tick()
        {
            if (_dead) return;
            try { TickRun(); }
            catch (System.Exception e) { FailOnException(e); }
        }

        // The others would wait for this game at every step.
        public void FailForAll(string check, string why)
        {
            Fail(check, why);
            try { StageFile.WriteTo(StageFile.PathOf(RunOverFile), RunOver.Word(System.DateTime.UtcNow, _isHostRole ? "host" : "client", check + " " + why)); }
            catch (System.Exception e) { Plugin.Log.LogError("[AUTOTEST] the others could not be told: " + e); }
        }

        private void FailOnException(System.Exception thrown)
        {
            FailForAll("exception", Thrown.Short(thrown));
            Thrown.Log("the exception", thrown);
            if (!_faulted && _phase != Phase.Quitting)
            {
                _faulted = true;
                try { Finish(); return; }
                catch (System.Exception again) { Plugin.Log.LogError("[AUTOTEST] the run could not be ended normally: " + again); }
            }
            _dead = true;
            Application.Quit();
        }

        private void TickRun()
        {
            SaveSandbox.Tick();
            RunSecrets.Tick(Time.unscaledTime);

            // Once a run finishes, Finish() flips us to Quitting and the quit
            // timer below owns everything.
            if (_phase == Phase.Quitting) { TickQuitting(); return; }

            if (!SaveSandbox.Ready)
            {
                if (SaveSandbox.SeedError != null)
                {
                    FailForAll("sandbox-seed", SaveSandbox.SeedError);
                    Finish();
                }
                else if (Time.unscaledTime - _phaseStart > SandboxTimeoutSec)
                {
                    FailForAll("sandbox-ready", $"the game did not load its save within {SandboxTimeoutSec}s");
                    Finish();
                }
                return;
            }
            if (!_started)
            {
                _started = true;
                _phaseStart = Time.unscaledTime;   // boot time does not count against a scenario
                if (_startFault != null) { FailOnException(_startFault); return; }
                string cannot = CannotChoose();
                if (cannot != "")
                {
                    FailForAll("steps-named", cannot);
                    Finish();
                    return;
                }
            }
            string over = _runOver.Look(Time.unscaledTime);
            if (over != "")
            {
                Fail("other-game", over);
                Finish();
                return;
            }
            ModeWatch.Tick(Time.unscaledTime);
            SayWhereItStands(Time.unscaledTime);

            // Pluggable gameplay-tier scenarios own their phase machines
            // end-to-end; they terminate through this.Finish().
            if (_scenarioImpl != null)
            {
                _scenarioImpl.Tick(Time.unscaledTime);
                return;
            }

            float now = Time.unscaledTime;

            switch (_scenario)
            {
                case "udp-validate": TickUdpValidate(now); break;
                case "connect-3": TickConnectN(now, Plugin.AutoTestExpectedClients?.Value ?? 2); break;
                default:
                    Fail("scenario-known", $"unknown scenario '{_scenario}'");
                    Finish();
                    break;
            }
        }

        // ── connect-3: N-client join handshake over the multi-peer transport ──
        // Host PASSes when every expected client has a slot; each client PASSes on
        // its own distinct slot assignment. Short soak proves the mesh is stable.
        private void TickConnectN(float now, int requiredPeers)
        {
            switch (_phase)
            {
                case Phase.Boot:
                    Plugin.Log.LogInfo($"[AUTOTEST] scenario={_scenario} role={(_isHostRole ? "host" : "client")} started");
                    if (NetManager.State == ConnectionState.Idle)
                    {
                        if (_isHostRole) NetManager.StartHost();
                        else NetManager.StartClient(Plugin.HostIP.Value);
                    }
                    EnterPhase(Phase.AwaitConnect);
                    break;

                case Phase.AwaitConnect:
                    if (NetManager.State == ConnectionState.Idle && now >= _nextConnectAttempt)
                    {
                        _nextConnectAttempt = now + ConnectRetrySec;
                        NetManager.StartClient(Plugin.HostIP.Value);
                    }
                    bool joined = _isHostRole
                        ? NetManager.PeerSlotCount >= requiredPeers
                        : NetManager.OwnSlot >= 1;
                    if (joined)
                    {
                        Pass("joined", _isHostRole
                            ? $"{NetManager.PeerSlotCount}/{requiredPeers} clients slotted"
                            : $"slot {NetManager.OwnSlot}");
                        if (!_isHostRole) PatchStopCheck.Guest(this);
                        EnterPhase(Phase.Soak);
                        break;
                    }
                    if (now - _phaseStart > 120f)
                    {
                        Fail("joined", _isHostRole
                            ? $"only {NetManager.PeerSlotCount}/{requiredPeers} after 120s"
                            : $"no slot assigned within 120s (state={NetManager.State})");
                        Finish();
                    }
                    break;

                case Phase.Soak:
                    // Only the host knows when everyone is in, so it alone decides when the soak ends.
                    // A guest stays until the host quits: leaving on its own clock, which starts
                    // earlier, would break the host's soak.
                    float held = now - _phaseStart;
                    if (_isHostRole)
                    {
                        if (NetManager.PeerSlotCount < requiredPeers)
                            Fail("mesh-stable", $"a client was lost {held:F1}s into the soak");
                        else if (held >= MeshSoakSec)
                            Pass("mesh-stable", $"{MeshSoakSec}s with {requiredPeers} clients");
                        else break;
                    }
                    else if (NetManager.OwnSlot >= 1 && !NetManager.DroppedUnexpectedly)
                    {
                        if (held < 150f) break;
                        Fail("mesh-stable", "the host never ended the session");
                    }
                    else if (held >= MeshSoakSec) Pass("mesh-stable", $"connected for {held:F0}s, until the host quit");
                    else Fail("mesh-stable", $"connection lost after {held:F1}s");
                    Finish();
                    break;
            }
        }

        // ── udp-validate: transport bring-up over the configured transport ────
        // Exercises everything the pending manual validation covered: dependency
        // load, transport start, peer connect, handshake, link stability, RTT.
        private void TickUdpValidate(float now)
        {
            switch (_phase)
            {
                case Phase.Boot:
                    Plugin.Log.LogInfo($"[AUTOTEST] scenario={_scenario} role={(_isHostRole ? "host" : "client")} started " +
                                       $"(transport={(Plugin.UseUdp != null && Plugin.UseUdp.Value ? "UDP" : "TCP")})");
                    if (NetManager.State == ConnectionState.Idle)
                    {
                        if (_isHostRole) NetManager.StartHost();
                        else NetManager.StartClient(Plugin.HostIP.Value);
                    }
                    EnterPhase(Phase.AwaitConnect);
                    break;

                case Phase.AwaitConnect:
                    if (NetManager.IsConnected)
                    {
                        Pass("connected", $"after {now - _phaseStart:F1}s (incl. boot)");
                        EnterPhase(Phase.Soak);
                        break;
                    }
                    // Client-side failed dials return to Idle (peer not up yet —
                    // instances race each other to boot). Retry until timeout.
                    if (NetManager.State == ConnectionState.Idle && now >= _nextConnectAttempt)
                    {
                        _nextConnectAttempt = now + ConnectRetrySec;
                        NetManager.StartClient(Plugin.HostIP.Value);
                    }
                    if (now - _phaseStart > ConnectTimeoutSec)
                    {
                        Fail("connected", $"timeout after {ConnectTimeoutSec}s, state={NetManager.State}");
                        Finish();
                    }
                    break;

                case Phase.Soak:
                    if (!NetManager.IsConnected || NetManager.DroppedUnexpectedly)
                    {
                        Fail("link-stable", $"connection dropped {now - _phaseStart:F1}s into soak");
                        Finish();
                        break;
                    }
                    if (!_rttPassed && NetManager.LastRttMs >= 0)
                    {
                        int rtt = NetManager.LastRttMs;
                        if (rtt <= RttMaxMs)
                        {
                            _rttPassed = true;
                            Pass("rtt", $"{rtt}ms (<= {RttMaxMs})");
                        }
                        else
                        {
                            Fail("rtt", $"{rtt}ms exceeds {RttMaxMs}ms");
                        }
                    }
                    if (now - _phaseStart >= SoakSec)
                    {
                        if (!_rttPassed && !_fails.Contains("rtt"))
                            Fail("rtt", "no pong resolved within soak window");
                        Pass("link-stable", $"{SoakSec}s soak without drops");
                        Finish();
                    }
                    break;
            }
        }

        public void Finish()
        {
            // Stop feeding scripted bytes before the quit lands.
            InputCapture.SetScriptedProvider(null);
            InputCapture.ScriptedFaultListener = null; // ours, in a field of the mod: through the scenario it names wizards of earlier floors
            WolMultiplayer.Diagnostics.SyncRecorder.EndFile();
            Moments.Tell(this);
            string? old = WolMultiplayer.Diagnostics.HeldMemory.TellWhose();
            if (old == "") Pass("old-wizards-forgotten", "no list of the mod names a wizard of an earlier floor");
            else if (old != null) Fail("old-wizards-forgotten", "wizards of earlier floors are kept by " + old);
            Plugin.BeforeForgetting = null;
            GuestClaims.BelieveAll = false;

            EdgeWatch.Tell(this);
            LayoutWatch.Watching = false;
            if (LayoutWatch.Findings.Count == 0) Plugin.Log.LogInfo($"[AUTOTEST] note layout {LayoutWatch.Summary}");
            else Fail("layout", $"{LayoutWatch.Summary}, the first: {LayoutWatch.Findings[0]}");

            Plugin.Log.LogInfo($"[AUTOTEST] note achievements {AchievementWatch.Summary}");
            string friends = string.Join("; ", new List<string>(AchievementWatch.Wrong).ToArray());
            if (friends != "") Fail("achievements-own", "would have come for what the own wizard did not do: " + friends);

            if (SceneThings.SearchedOften != "") Note("searched-often", SceneThings.SearchedOften);

            // The host plays the steps; a guest only obeys.
            if (_steps.IsSet && _isHostRole)
            {
                if (_steps.Fault == "") Note("steps-named", _steps.Tried);
                else if (!_fails.Contains("steps-named")) Fail("steps-named", _steps.Fault);
                foreach (string sum in _steps.Sums()) Plugin.Log.LogInfo("[AUTOTEST-STEP] " + sum); // steps.txt of the run
            }

            // ROADMAP §8: declare the item's tag set on the wire so the harness
            // can enforce the >=95% changed-line floor across the GREEN x2 pair.
            if (!_steps.IsSet && _scenarioImpl != null && _scenarioImpl.RequiredTags.Length > 0) // some steps cannot reach them all
            {
                Plugin.Log.LogInfo($"[AUTOTEST] required-tags {string.Join(",", _scenarioImpl.RequiredTags)}");
                if (_scenarioImpl.ResidueTags.Length > 0)
                    Plugin.Log.LogInfo($"[AUTOTEST] residue-tags {string.Join(",", _scenarioImpl.ResidueTags)}");
            }

            // An enemy that is shown late at every attack, because its guest's copy never has the shots that the host counts.
            if (EnemyStateSync.HoldsGivenUp.Count > 0)
                Fail("held-for-shots", $"given up {ShotHolds.GivenUpInARow} times in a row: {string.Join(", ", EnemyStateSync.HoldsGivenUp.ToArray())}");

            string? steam = SteamAway.LookWorks ? SteamAway.Fault() : "the libraries of this game could not be looked at";
            if (steam == null) Plugin.Log.LogInfo("[AUTOTEST] note steam-away no SteamManager, SteamAPI.Init never succeeded, no overlay of Steam");
            else Fail("steam-away", steam);

            string? change = SaveSandbox.RealSaveChange();
            // Not counted as passed: a run that checked nothing else must not look like it did.
            if (change == null) Plugin.Log.LogInfo($"[AUTOTEST] PASS save-untouched {SaveSandbox.RealFileCount} real save files identical");
            else SaveChanged(change);

            CoverageProbe.Hit("F1.probe.summary-dump");
            CoverageProbe.Dump();
            Diagnostics.PatchMarks.Save();

            Plugin.Log.LogInfo($"[AUTOTEST-RESULT] scenario={_scenario} role={(_isHostRole ? "host" : "client")} " +
                               $"passed={_passes.Count} failed={_fails.Count}");
            foreach (var f in _fails)
                Plugin.Log.LogError($"[AUTOTEST] summary-failure: {f}");
            // 4s grace (was 1.5s): the harness polls logs on a 3s cadence, so a
            // shorter window races the scenario's final [AUTOTEST-CAPTURE]
            // PNGs — the games die before the harness can snapshot them.
            _quitAt = Time.unscaledTime + 4f;
            EnterPhase(Phase.Quitting);
        }

        // Not judged here: only the harness can tell whether the owner of this computer plays their own game meanwhile. Without such a game
        // it fails the run for this line (Get-RunVerdict in lane-common.ps1).
        private void SaveChanged(string change)
        {
            _saveChanged = true;
            Plugin.Log.LogWarning($"[AUTOTEST] note save-changed {change}");
        }

        private bool _saveChanged;

        private void TickQuitting()
        {
            if (_quitAt > 0f && Time.unscaledTime >= _quitAt)
            {
                // Finish() ran seconds ago and the game kept running since.
                string? change = SaveSandbox.RealSaveChange();
                if (change != null && !_saveChanged) SaveChanged(change);
                if (!WriteBehind.Flush(5000)) Note("files", "the last words to the other games were not written within 5 s");
                Plugin.Log.LogInfo("[AUTOTEST] quitting game.");
                Application.Quit();
                _quitAt = -1f;
            }
        }
    }
}
#endif

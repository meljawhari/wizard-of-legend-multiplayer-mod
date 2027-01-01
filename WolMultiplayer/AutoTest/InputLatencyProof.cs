#if DEBUG
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // input-latency: measures how old the guest's input is when the host acts on it, and
    // whether every button press AND release survives the relay.
    //
    // The guest stamps the wall clock into the scripted aim vector (both instances run on
    // one machine, so they share a clock) and taps Confirm on a fixed schedule, including
    // one-frame taps far shorter than the 60 Hz send interval. The host reads
    // RemoteInputs[1] exactly where the game does and reports the age of what it sees.
    // No wire change: the stamp travels as an ordinary InputState.
    internal sealed class InputLatencyProof : IAutoTestScenario
    {
        private enum Phase { Boot, AwaitConnect, Setup, Drive, Finished }

        private const string TapButton = "Confirm";
        private const float DriveSec = 30f;
        private const float WarmupSec = 2f;
        private const float TapPeriodSec = 0.15f;
        private const float LongHoldSec = 0.06f;
        private const float ConnectTimeoutSec = 120f;
        private const float SetupTimeoutSec = 90f;
        private const float HostWaitForTotalsSec = 60f;
        private const float ClientLingerSec = 20f;
        private const string LimitKey = "input-latency.ageMs.p95";
        // With added latency (-LatencyMs) the limit of the direct connection does not apply. There,
        // the one-way trip plus this much is still "immediate" for a 60 Hz relay.
        private const float DelayBudgetMs = 100f;
        private const float MaxSendRate = 90f;

        // The guest scripts its aim, so AimVector can carry a number: y says which, x is the number
        // times Unit. Everything stays shorter than 1 (InputState shortens longer vectors) and exact.
        private const float StampTag = 0.25f;
        private const float TotalsTag = 0.5f;
        private const float Unit = 1f / 8388608f; // 2^-23
        private const long ClockRange = 4194304;  // 2^22 ms

        private readonly IScenarioHost _host;
        private readonly F4HostBootstrapper _boot;
        private Phase _phase = Phase.Boot;
        private float _phaseStart;
        private float _nextRetry;
        private int _frames;
        private float _fpsAt;

        // Guest script state.
        private int _pressesSent;
        private int _releasesSent;
        private float _nextTap;
        private float _releaseAt = -1f;
        private bool _tapping;
        private float _maxSendRate;
        private int _maxQueue, _queueLooks;
        private bool _markersChecked;

        // Host measurements.
        private readonly List<float> _ages = new List<float>();
        private readonly List<float> _windowAges = new List<float>();
        private float _windowAt;
        private int _pressesSeen;
        private int _releasesSeen;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public InputLatencyProof(IScenarioHost host)
        {
            _host = host;
            _boot = new F4HostBootstrapper(host, "host-bootstrap", menuIndex: 1);
            InputCapture.SetScriptedProvider(Poll);
        }

        private static float NowMs() =>
            (float)((System.DateTime.UtcNow.Ticks / System.TimeSpan.TicksPerMillisecond) % ClockRange);

        private static float AgeMs(float stamp)
        {
            float age = NowMs() - stamp;
            return age < -ClockRange / 2 ? age + ClockRange : age;
        }

        private InputState Poll()
        {
            var s = new InputState();
            if (_host.IsHostRole || _phase != Phase.Drive) return s;

            float now = Time.unscaledTime;
            float t = now - _phaseStart;
            if (t < WarmupSec + DriveSec || _tapping)
            {
                s.AimVector = new Vector2(NowMs() * Unit, StampTag);
                if (_tapping)
                {
                    if (now >= _releaseAt)
                    {
                        s.ReleasedButtons.Add(TapButton);
                        _releasesSent++;
                        _tapping = false;
                    }
                    else s.HeldButtons.Add(TapButton);
                }
                else if (t >= WarmupSec && now >= _nextTap)
                {
                    _nextTap = now + TapPeriodSec;
                    s.PressedButtons.Add(TapButton);
                    s.HeldButtons.Add(TapButton);
                    _pressesSent++;
                    _tapping = true;
                    // Every other tap is released on the very next frame.
                    _releaseAt = _pressesSent % 2 == 0 ? now : now + LongHoldSec;
                }
            }
            else s.AimVector = new Vector2(_pressesSent * Unit, TotalsTag);
            return s;
        }

        public void Tick(float now)
        {
            switch (_phase)
            {
                case Phase.Boot:
                    Plugin.Log.LogInfo($"[AUTOTEST] scenario={_host.ScenarioName} role={(_host.IsHostRole ? "host" : "client")} started " +
                        $"(vSync={QualitySettings.vSyncCount} targetFps={Application.targetFrameRate})");
                    if (NetManager.State == ConnectionState.Idle) F4Mesh.StartOurRole(_host.IsHostRole);
                    Enter(Phase.AwaitConnect, now);
                    break;

                case Phase.AwaitConnect:
                    if (F4Mesh.Joined(_host.IsHostRole, 1))
                    {
                        _host.Pass("joined", $"slot {NetManager.OwnSlot}");
                        Enter(Phase.Setup, now);
                        break;
                    }
                    if (!_host.IsHostRole && NetManager.State == ConnectionState.Idle && now >= _nextRetry)
                    {
                        _nextRetry = now + 5f;
                        F4Mesh.StartOurRole(false);
                    }
                    if (now - _phaseStart > ConnectTimeoutSec) Abort("joined", "connect timeout");
                    break;

                case Phase.Setup:
                    _boot.Pump(now);
                    if (WizardsReady())
                    {
                        // The bug needs an uncapped frame rate; settings may cap it. A TargetFps
                        // of the harness is put back every frame and wins.
                        int cap = Plugin.AutoTestScenario.ConfigFile.Bind("AutoTest", "TargetFps", 0, "").Value;
                        if (cap > 0) _host.Note("frame-rate", $"capped at {cap}: a backlog that needs 300+ fps cannot show in this run");
                        QualitySettings.vSyncCount = 0;
                        Application.targetFrameRate = -1;
                        _host.Pass("wizards-ready", SceneManager.GetActiveScene().name);
                        _windowAt = now;
                        _fpsAt = now;
                        Enter(Phase.Drive, now);
                    }
                    else if (now - _phaseStart > SetupTimeoutSec) Abort("wizards-ready", "timeout");
                    break;

                case Phase.Drive:
                    _frames++;
                    if (!_markersChecked && now - _phaseStart >= WarmupSec)
                    {
                        _markersChecked = true;
                        CoopMarkerCheck.Run(_host);
                    }
                    if (_host.IsHostRole) TickHost(now);
                    else TickClient(now);
                    break;
            }
        }

        private void TickClient(float now)
        {
            if (InputRelayStats.LastSendRate > _maxSendRate) _maxSendRate = InputRelayStats.LastSendRate;
            if (InputRelayStats.LastQueueDepth > _maxQueue) _maxQueue = InputRelayStats.LastQueueDepth;
            if (NetManager.IsConnected) _queueLooks++;
            if (now - _phaseStart < WarmupSec + DriveSec + ClientLingerSec) return;

            float fps = _frames / (now - _fpsAt);
            Check("send-rate", _maxSendRate > 0f && _maxSendRate <= MaxSendRate,
                $"max {_maxSendRate:F0} input msgs/s at {fps:F0} fps (limit {MaxSendRate})");
            Check("send-queue", _maxQueue <= 64 && _queueLooks > 0 && _pressesSent > 0,
                $"max reliable queue {_maxQueue} packets (limit 64) in {_queueLooks} looks, {_pressesSent} presses sent");
            Plugin.Log.LogInfo($"[AUTOTEST] client sent presses={_pressesSent} releases={_releasesSent}");
            Finish();
        }

        private void TickHost(float now)
        {
            var ri = NetManager.RemoteInputs[1];
            if (ri.PressedButtons.Contains(TapButton)) _pressesSeen++;
            if (ri.ReleasedButtons.Contains(TapButton)) _releasesSeen++;

            Vector2 aim = ri.AimVector;
            float number = aim.x / Unit;
            if (aim.y == StampTag)
            {
                float age = AgeMs(number);
                _ages.Add(age);
                _windowAges.Add(age);
            }
            if (now - _windowAt >= 5f && _windowAges.Count > 0)
            {
                Plugin.Log.LogInfo($"[AUTOTEST] input age over last {now - _windowAt:F0}s: " +
                    $"median={Percentile(_windowAges, 0.5f):F0}ms p95={Percentile(_windowAges, 0.95f):F0}ms " +
                    $"max={Percentile(_windowAges, 1f):F0}ms rtt={NetManager.LastRttMs}ms");
                _windowAges.Clear();
                _windowAt = now;
            }

            bool totals = aim.y == TotalsTag;
            bool timedOut = now - _phaseStart > WarmupSec + DriveSec + HostWaitForTotalsSec;
            if (!totals && !timedOut && NetManager.IsConnected) return;
            // Edges replay one per frame; let the queue behind the totals drain.
            if (totals && (int)number > _pressesSeen && !timedOut && NetManager.IsConnected) return;
            if (totals && _releasesSeen < _pressesSeen && !timedOut && NetManager.IsConnected) return;

            bool direct = Plugin.AutoTestScenario.ConfigFile.Bind("AutoTest", "FaultControlPort", 0, "").Value == 0;
            float? limit = FeelLimits.Get(LimitKey);
            if (limit == null) _host.Fail("limits", $"no {LimitKey} in scripts/suites/feel-limits.json");
            float budget = direct && limit != null ? limit.Value : NetManager.LastRttMs / 2f + DelayBudgetMs;
            float p95 = Percentile(_ages, 0.95f);
            Check("input-delay", _ages.Count > 0 && p95 <= budget,
                $"median={Percentile(_ages, 0.5f):F0}ms p95={p95:F0}ms max={Percentile(_ages, 1f):F0}ms " +
                $"(budget {budget:F0}ms, rtt {NetManager.LastRttMs}ms, {_frames / (now - _fpsAt):F0} fps)");
            Check("edges-complete", totals && _pressesSeen == (int)number && _releasesSeen == (int)number,
                totals ? $"presses {_pressesSeen}/{(int)number}, releases {_releasesSeen}/{(int)number}"
                       : $"guest totals never arrived (seen presses={_pressesSeen} releases={_releasesSeen})");
            Finish();
        }

        private bool WizardsReady()
        {
            string scene = SceneManager.GetActiveScene().name;
            var p = GameController.playerScripts;
            return scene != "InitialLoad" && scene != "TitleScreen" && !LoadingScreen.loading
                && p != null && p.Length > 1 && p[0] != null && p[1] != null;
        }

        private static float Percentile(List<float> values, float q) => FeelMetrics.Percentile(values, q);

        private void Check(string name, bool ok, string detail)
        {
            if (ok) _host.Pass(name, detail);
            else _host.Fail(name, detail);
        }

        private void Enter(Phase p, float now) { _phase = p; _phaseStart = now; }

        private void Abort(string check, string detail)
        {
            _host.Fail(check, detail);
            Finish();
        }

        private void Finish() { _phase = Phase.Finished; _host.Finish(); }
    }
}
#endif

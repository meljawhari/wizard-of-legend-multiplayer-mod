#if DEBUG
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // scripts/suites/feel-limits.json, which the build puts into the Debug DLL. One flat object;
    // keys starting with "_" are text for people.
    internal static class FeelLimits
    {
        private const string Resource = "feel-limits.json";
        private static Dictionary<string, float>? _limits;

        // Null when the file has no number for this key.
        internal static float? Get(string key)
        {
            if (_limits == null) _limits = Parse(ReadFile());
            return _limits.TryGetValue(key, out float limit) ? limit : (float?)null;
        }

        private static string ReadFile()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(Resource))
            {
                if (stream == null) throw new FileNotFoundException(Resource + " is not in this build");
                using (var reader = new StreamReader(stream)) return reader.ReadToEnd();
            }
        }

        internal static Dictionary<string, float> Parse(string json)
        {
            var limits = new Dictionary<string, float>();
            foreach (Match m in Regex.Matches(json, "^\\s*\"([A-Za-z0-9.-]+)\"\\s*:\\s*([0-9]+(?:\\.[0-9]+)?)\\s*,?\\s*$", RegexOptions.Multiline))
                limits.Add(m.Groups[1].Value, float.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
            return limits;
        }
    }

    // feel-0 / feel-100 / feel-200: both players run, dash and cast in the hub for a minute while
    // FeelMetrics measures; the results must stay within feel-limits.json. The number is the round
    // trip the fault proxy adds: feel-0 runs without -Chaos, the others with wan-100 and wan-200.
    // One frame is the resolution of every value, so the limits are those of 120 fps (-TargetFps 120). A game
    // with another cap has limits of its own, e.g. "feel-100-fps60.guest...": feel-100 also runs with 144 on
    // the host and 60 on the guest.
    [Scenario("feel-0", 0)]
    [Scenario("feel-100", 100)]
    [Scenario("feel-200", 200)]
    internal sealed class FeelProof : IAutoTestScenario
    {
        private enum Phase { Boot, AwaitConnect, Setup, Ready, Drive, Linger, Finished }

        private const int Fps = 120;
        private const float ConnectTimeoutSec = 120f;
        private const float SetupTimeoutSec = 90f;
        private const float GuestTimeoutSec = 45f;
        private const float SettleSec = 5f;
        private const int Rounds = 15;
        private const float RoundSec = 4f;
        private const float DriveSec = Rounds * RoundSec;
        // The guest stays until the host, which may start later, has measured its full minute.
        private const float GuestLingerSec = 15f;
        private const float HostLingerSec = 30f;
        // Position checks come ten times a second.
        private const int MinOffSamples = (int)DriveSec * 10 / 2;
        // FeelMetrics forgets a press that is not answered in time, and with it the worst delays. So
        // nearly every press that the wizard could follow at once must have been measured.
        private const float MeasuredShare = 0.9f;
        // Four presses a round; some may fall on a cooldown.
        private const int MinPresses = 2 * Rounds;
        // On one computer the measured round trip is up to about 35 ms (two frames at each end).
        private const int RttSlackMs = 70;

        private readonly IScenarioHost _host;
        private readonly int _addedMs;
        private readonly string _role;
        private readonly F4HostBootstrapper _boot;
        private readonly HubRendezvous _ready = new HubRendezvous(1);
        private readonly ScenarioTimeline _script = new ScenarioTimeline();

        private Phase _phase = Phase.Boot;
        private float _phaseStart;
        private float _nextRetry;
        private bool _guestReady;
        private bool _recorded = true;
        private bool _connected = true;

        private readonly Dictionary<string, List<float>> _values = new Dictionary<string, List<float>>();
        private readonly List<float> _frames = new List<float>();
        private readonly List<float> _rtts = new List<float>();
        private int _due; // presses the own wizard was free and ready for
        private readonly StringBuilder _measured = new StringBuilder();
        private readonly List<string> _missing = new List<string>();

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public FeelProof(IScenarioHost host, int addedMs)
        {
            _host = host;
            _addedMs = addedMs;
            _role = host.IsHostRole ? "host" : "guest";
            _boot = new F4HostBootstrapper(host, "host-bootstrap", menuIndex: 1);
            for (int i = 0; i < Rounds; i++)
            {
                float t = i * RoundSec;
                _script.Move(t, t + 1f, Vector2.right).Tap(t + 0.5f, "Skill1")      // dash while running
                       .Move(t + 1f, t + 2f, Vector2.left).Tap(t + 1.5f, "Skill1")
                       .Tap(t + 2.6f, "Skill0")                                      // cast while standing
                       .Tap(t + 3.3f, "Skill2");
            }
            FeelMetrics.Measured += OnMeasured;
            InputCapture.SetScriptedProvider(Poll);
        }

        private InputState Poll()
        {
            if (_phase == Phase.Drive)
            {
                var state = _script.Poll(Time.unscaledTime - _phaseStart);
                state.AimVector = state.MoveVector != Vector2.zero ? state.MoveVector : Vector2.right;
                foreach (string button in state.PressedButtons) if (CanFollow(button)) _due++;
                return state;
            }
            var idle = new InputState();
            if (_phase == Phase.Ready && !_host.IsHostRole) _ready.Beat(idle);
            return idle;
        }

        private static bool CanFollow(string button)
        {
            var wizard = GameController.playerScripts[InputCapture.LocalSlot];
            int slot = System.Array.IndexOf(InputCapture.GameplayActions, button);
            if (wizard == null || slot < 0 || slot >= wizard.assignedSkills.Length || wizard.assignedSkills[slot] == null) return false;
            string doing = wizard.fsm.currentStateName;
            return (doing == "Idle" || doing == "Run") && wizard.assignedSkills[slot].IsReady();
        }

        private void OnMeasured(string metric, float value)
        {
            if (_phase != Phase.Drive) return;
            Values(metric).Add(value);
        }

        private List<float> Values(string metric)
        {
            if (!_values.TryGetValue(metric, out var list)) _values[metric] = list = new List<float>();
            return list;
        }

        public void Tick(float now)
        {
            // Read in every phase: the guest may be ready before this side is.
            if (_host.IsHostRole && NetManager.RemoteInputs[1].PressedButtons.Contains("Confirm")) _guestReady = true;

            switch (_phase)
            {
                case Phase.Boot:
                    Plugin.Log.LogInfo($"[AUTOTEST] scenario={_host.ScenarioName} role={(_host.IsHostRole ? "host" : "client")} started");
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
                        if (ScenarioGates.PollHub(_host, now, Finish) == Gate.Open) Enter(Phase.Ready, now);
                    }
                    else if (now - _phaseStart > SetupTimeoutSec) Abort("wizards-ready", "timeout");
                    break;

                case Phase.Ready:
                    if (now - _phaseStart >= SettleSec && (!_host.IsHostRole || _guestReady)) Enter(Phase.Drive, now);
                    else if (now - _phaseStart > GuestTimeoutSec) Abort("guest-ready", "the guest never became ready");
                    break;

                case Phase.Drive:
                    _frames.Add(Time.unscaledDeltaTime * 1000f);
                    _rtts.Add(NetManager.LastRttMs);
                    _recorded &= SyncRecorder.On;
                    _connected &= F4Mesh.Joined(_host.IsHostRole, 1);
                    if (now - _phaseStart < DriveSec) break;
                    Enter(Phase.Linger, now);
                    Judge();
                    break;

                case Phase.Linger:
                    bool done = _host.IsHostRole
                        ? NetManager.PeerSlotCount == 0 || now - _phaseStart > HostLingerSec
                        : now - _phaseStart > GuestLingerSec;
                    if (done) Finish();
                    break;
            }
        }

        private void Judge()
        {
            // Without these three the numbers below mean something else.
            Check("recording", _recorded, $"FeelMetrics measured the whole drive={_recorded} (needs Diagnostics/SyncRecord=true)");
            Check("stayed-connected", _connected, $"for the whole drive={_connected}");
            float fps = _frames.Count / DriveSec;
            Check("frame-rate", Application.targetFrameRate > 0 && fps >= Application.targetFrameRate * 0.9f,
                $"{fps:F0} fps, cap {Application.targetFrameRate} (needs -TargetFps, usually {Fps})");
            float rtt = FeelMetrics.Percentile(_rtts, 0.5f);
            Check("network", rtt >= _addedMs && rtt <= _addedMs + RttSlackMs,
                $"median round trip {rtt:F0} ms, expected {_addedMs}..{_addedMs + RttSlackMs} " +
                (_addedMs == 0 ? "(run without -Chaos)" : $"(needs -Chaos wan-{_addedMs})"));

            float minutes = DriveSec / 60f;
            Enough(FeelMetrics.InputDelay);
            Limit(FeelMetrics.InputDelay + ".p95", P95(FeelMetrics.InputDelay));
            if (!_host.IsHostRole)
            {
                Enough(FeelMetrics.HostDelay);
                Limit(FeelMetrics.HostDelay + ".p95", P95(FeelMetrics.HostDelay));
                Limit("snaps.perMin", Values(FeelMetrics.Snap).Count / minutes);
                Limit(FeelMetrics.Snap + ".p95", Mathf.Max(0f, P95(FeelMetrics.Snap)));
                int off = Values(FeelMetrics.Off).Count;
                Check(FeelMetrics.Off + ".samples", off >= MinOffSamples, $"{off} position checks in {DriveSec:F0} s (need {MinOffSamples})");
                Limit(FeelMetrics.Off + ".p95", P95(FeelMetrics.Off));
            }
            int hitches = 0;
            foreach (float ms in _frames) if (ms > FeelMetrics.HitchMs) hitches++;
            Limit("frameMs.p95", FeelMetrics.Percentile(_frames, 0.95f));
            Limit("frameMs.p99", FeelMetrics.Percentile(_frames, 0.99f));
            Limit("hitches.perMin", hitches / minutes);

            _host.Note("feel-measured", _measured.ToString());
            if (_missing.Count > 0)
                _host.Fail("limits", "no limit yet in scripts/suites/feel-limits.json for " + string.Join(", ", _missing.ToArray()));
        }

        private float P95(string metric) => FeelMetrics.Percentile(Values(metric), 0.95f);

        private void Enough(string metric)
        {
            int need = Mathf.Max(MinPresses, Mathf.CeilToInt(_due * MeasuredShare));
            Check(metric + ".samples", Values(metric).Count >= need,
                $"{Values(metric).Count} presses measured (need {need}), {_due} of {4 * Rounds} were possible, " +
                $"median {FeelMetrics.Percentile(Values(metric), 0.5f):F0} ms");
        }

        private void Limit(string name, float value)
        {
            string rate = Application.targetFrameRate == Fps ? "" : "-fps" + Application.targetFrameRate;
            string key = $"{_host.ScenarioName}{rate}.{_role}.{name}";
            string text = value.ToString("0.##", CultureInfo.InvariantCulture);
            _measured.Append($"\"{key}\": {text}, ");
            float? limit = FeelLimits.Get(key);
            if (limit == null) _missing.Add(name);
            else Check(name, value <= limit.Value, $"{text} (limit {limit.Value.ToString(CultureInfo.InvariantCulture)})");
        }

        private static bool WizardsReady()
        {
            string scene = SceneManager.GetActiveScene().name;
            var p = GameController.playerScripts;
            return scene != "InitialLoad" && scene != "TitleScreen" && !LoadingScreen.loading
                && p != null && p.Length > 1 && p[0] != null && p[1] != null;
        }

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

        private void Finish()
        {
            _phase = Phase.Finished;
            FeelMetrics.Measured -= OnMeasured;
            _host.Finish();
        }
    }
}
#endif

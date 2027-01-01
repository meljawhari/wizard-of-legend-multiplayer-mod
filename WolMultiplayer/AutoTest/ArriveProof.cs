#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Everybody gets control in a new level at the same moment (2 to 4 instances).
    //   arrive-together  hub, two floors, a boss room and the hub again. Also with 200 ms round trip.
    //                    The game takes the wizards away on the way back to the hub, so there the
    //                    level counts, and then the host joins again at its panel as a player does.
    //   arrive-slow      the first guest's game is very slow while it builds a floor: the others
    //                    go in after the limit, and it still arrives.
    //   arrive-wait      the first guest's game stands still for 2 s while it builds a floor: the
    //                    others wait for it, and all get control at the same moment. A relic of the host's
    //                    wizard rests meanwhile (StunShield): afterwards its clock has missed as much on every screen
    //                    (clocks-agree). Without LostTimeSync.AfterLoad guest 1 is more than a second behind. Not an
    //                    arcana: with each level the game makes them all ready (Player.ResetPlayer), on every screen.
    // The instances run on one computer, so its clock says who was first.
    [Scenario("arrive-together", (int)Case.Together)]
    [Scenario("arrive-slow", (int)Case.Slow)]
    [Scenario("arrive-wait", (int)Case.Wait)]
    internal sealed class ArriveProof : IAutoTestScenario
    {
        private enum Case { Together, Slow, Wait }
        private enum Step { Join, Hub, Ready, Travel, Done }

        private const float DialSec = 5f, JoinSec = 210f, LevelSec = 90f, SettleSec = 4f;
        private const int AllowedMs = 300;       // plus the round trip
        private const int SlowFrameMs = 400;
        private const int SlowMs = 20000;        // more than a floor takes to build, plus the limit
        private const int LeftBehindMs = 1000;
        private const int StandStillMs = 2000;   // less than the limit, and than a silence that ends the session
        private const float WaitedSec = 1f;      // of these 2 s, at least
        private const string FloorA = "Ice", FloorB = "Earth", Boss = "IceBossLevel";

        private readonly IScenarioHost _host;
        private readonly Case _case;
        private readonly string[] _route;
        private readonly F4HostBootstrapper _boot;
        private HubRendezvous? _hubReady;
        private readonly List<StageFile> _files = new List<StageFile>(); // by slot

        private Step _step = Step.Join;
        private float _start, _nextDial, _arrivedAt;
        private int _guests;
        private int _level;             // index into the route
        private int _compared;          // host: levels judged
        private bool _requested, _wasLoading, _backInHub;
        private bool _placing, _stoodStill; // guest 1 in arrive-wait
        private long _loadStart, _arrival;
        private string _arrivals = "";
        private readonly List<StageFile> _missed = new List<StageFile>(); // by slot, arrive-wait: s that the clock did not count
        private const float RestSec = 120f, MissedAgreeSec = 0.35f, MissedLookSec = 1f; // arrivals differ by a round trip and a frame
        private static readonly AccessTools.FieldRef<StunShield, ChaosQuickStopwatch> RestOf = AccessTools.FieldRefAccess<StunShield, ChaosQuickStopwatch>("cdStopwatch");
        private static readonly AccessTools.FieldRef<ChaosQuickStopwatch, float> LengthOf = AccessTools.FieldRefAccess<ChaosQuickStopwatch, float>("cswDelay");
        private int _restClock = -1;
        private double _restSince;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public ArriveProof(IScenarioHost host, int arg)
        {
            _host = host;
            _case = (Case)arg;
            _route = _case == Case.Together ? new[] { FloorA, FloorB, Boss, ScenarioGates.HubScene } : new[] { FloorA };
            _boot = new F4HostBootstrapper(host, "hub");
            DebugMarkers.Ensure(host.ScenarioName, IsHost ? "host" : "client");
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
            {
                _files.Add(new StageFile("arrive-" + slot));
                _missed.Add(new StageFile("arrive-missed-" + slot));
                if (!IsHost) continue;
                _files[slot].Clear();
                _missed[slot].Clear();
            }
            InputCapture.SetScriptedProvider(Script);
        }

        private bool IsHost => _host.IsHostRole;
        private static string Scene => UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        private static long ClockMs => DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;

        private InputState Script()
        {
            var state = new InputState();
            // A guest cannot know when the host has seen its tap, so it taps until the host leaves.
            if (!IsHost && _hubReady != null && Scene == ScenarioGates.HubScene && !LoadingScreen.loading) _hubReady.Beat(state);
            return state;
        }

        private bool AllWizards()
        {
            var all = GameController.playerScripts;
            for (int slot = 0; slot <= _guests; slot++)
                if (all == null || all[slot] == null) return false;
            return true;
        }

        public void Tick(float now)
        {
            DebugMarkers.StatusText = $"arrive step={_step} level={_level}";
            switch (_step)
            {
                case Step.Join:
                    if (NetManager.State == ConnectionState.Idle && now >= _nextDial)
                    {
                        _nextDial = now + DialSec;
                        F4Mesh.StartOurRole(IsHost);
                    }
                    if (_start == 0f) _start = now;
                    _guests = Plugin.AutoTestExpectedClients.Value;
                    if (!F4Mesh.Joined(IsHost, _guests)) { Limit("joined", now, JoinSec); return; }
                    _host.Pass("joined", $"guests={_guests}");
                    Enter(Step.Hub, now);
                    break;
                case Step.Hub:
                    if (IsHost && _boot.Pump(now) == F4HostBootstrapper.Status.Failed) { Finish(); return; }
                    if (Scene != ScenarioGates.HubScene || LoadingScreen.loading || !AllWizards()) { Limit("hub", now, JoinSec); return; }
                    if (ScenarioGates.PollHub(_host, now, Finish) != Gate.Open) return;
                    _hubReady = new HubRendezvous(_guests);
                    Enter(Step.Ready, now);
                    break;
                case Step.Ready:
                    if (IsHost)
                    {
                        Gate gate = _hubReady!.Poll(_host, now - _start);
                        if (gate == Gate.Failed) _step = Step.Done;
                        if (gate != Gate.Open) return;
                    }
                    Enter(Step.Travel, now);
                    if (_case == Case.Wait) BeginRest();
                    break;
                case Step.Travel: TickTravel(now); break;
            }
        }

        private void TickTravel(float now)
        {
            string goal = _route[_level];
            if (IsHost && !_requested)
            {
                if (now - _start < SettleSec) return;
                _requested = true;
                GameController.LoadLevel(goal);
            }
            if (LoadingScreen.loading)
            {
                if (!_wasLoading) { _wasLoading = true; _loadStart = ClockMs; }
                if (!IsHost && NetManager.OwnSlot == 1) HoldUp();
            }
            if (_arrival == 0)
            {
                if (!_wasLoading || LoadingScreen.loading || Scene != goal || (goal != ScenarioGates.HubScene && !AllWizards())) { Limit("arrived-" + (_level + 1), now, LevelSec); return; }
                _arrival = ClockMs;
                _arrivedAt = now;
                _arrivals += _arrival.ToString(CultureInfo.InvariantCulture) + ";";
                _host.Pass("arrived-" + (_level + 1), $"{goal} after {_arrival - _loadStart} ms of loading");
            }
            _files[IsHost ? 0 : NetManager.OwnSlot].Write(_arrivals); // again after a clash with a reader
            if (_case == Case.Wait && ClockMs - _arrival >= MissedLookSec * 1000f) _missed[IsHost ? 0 : NetManager.OwnSlot].Write(Missed());

            if (IsHost && !Compare(goal, now)) return;
            if (goal == ScenarioGates.HubScene && !_backInHub)
            {
                if (IsHost && !_boot.PumpRejoin(now)) { Finish(); return; }
                if (!AllWizards()) { Limit("wizards-back-in-hub", now, LevelSec); return; }
                _backInHub = true;
                _arrivedAt = now;
                _host.Pass("wizards-back-in-hub", $"{_guests + 1} wizards");
            }
            if (now - _arrivedAt < SettleSec) return;
            if (++_level == _route.Length) { Finish(); return; }
            _requested = _wasLoading = false;
            _arrival = 0;
            Enter(Step.Travel, now);
        }

        private void HoldUp()
        {
            if (_case == Case.Slow && ClockMs - _loadStart < SlowMs) Thread.Sleep(SlowFrameMs);
            if (_case != Case.Wait || _stoodStill) return;
            // Not before the rooms are placed: until then this guest waits for the host's rooms anyway.
            if (LayoutGenerator.isGenerating) _placing = true;
            else if (_placing)
            {
                _stoodStill = true;
                Diagnostics.SyncRecorder.StandsStill(StandStillMs);
                Thread.Sleep(StandStillMs);
                _host.Note("stood-still", $"{StandStillMs} ms, rooms placed");
            }
        }

        // Host: true once every guest's arrival in this level is known and was judged.
        private bool Compare(string goal, float now)
        {
            if (_compared > _level) return true;
            var late = new long[_guests + 1];
            for (int slot = 1; slot <= _guests; slot++)
            {
                string[] times = _files[slot].Read().Split(';');
                if (times.Length <= _level + 1) { Limit("guests-arrived-" + (_level + 1), now, LevelSec); return false; }
                late[slot] = long.Parse(times[_level], CultureInfo.InvariantCulture) - _arrival;
            }
            if (_case == Case.Wait && !CompareClocks(now)) return false;
            _compared = _level + 1;
            _arrivedAt = now + SettleSec; // the guests are through with this level first
            for (int slot = 1; slot <= _guests; slot++)
            {
                string detail = $"{goal}: guest {slot} got control {late[slot]} ms after the host";
                if (_case == Case.Slow && slot == 1)
                    Check("slow-guest-does-not-hold", late[slot] > LeftBehindMs, detail + ", which did not wait for it");
                else
                {
                    int allowed = AllowedMs + Math.Max(0, NetManager.RttOfSlot(slot));
                    Check($"together-{_level + 1}-{slot}", Math.Abs(late[slot]) <= allowed, $"{detail}, allowed {allowed}");
                }
            }
            if (_case == Case.Wait)
            {
                float waited = ArriveTogether.LastWaitSec;
                Check("waited-for-guest", waited > WaitedSec && waited < ArrivalGate.LimitSec,
                      $"{goal}: the host was ready and waited {waited:F2} s, the limit is {ArrivalGate.LimitSec:F0} s");
            }
            return true;
        }

        private static ChaosQuickStopwatch? Rest => SignatureBonusSync.RelicOf<StunShield>(GameController.playerScripts[0]) is StunShield relic ? RestOf(relic) : null;

        // On every screen, as after a blow. Longer than the game's 16 s, for a slow load.
        private void BeginRest()
        {
            var relics = GameController.playerScripts[0].inventory;
            if (!relics.ContainsItem(StunShield.staticID)) relics.AddItem(StunShield.staticID, false, true);
            var rest = Rest;
            if (rest == null) return; // Missed says so
            LengthOf(rest) = RestSec;
            rest.IsRunning = true;
            _restClock = rest.ID;
            _restSince = DateTime.UtcNow.Ticks / (double)TimeSpan.TicksPerSecond;
        }

        // How much of the time since then the clock has not counted.
        private string Missed()
        {
            var rest = Rest;
            if (rest == null) return "no relic";
            if (!rest.IsRunning) return "ended"; // nothing was tested
            if (rest.ID != _restClock) return "begun anew";
            double passed = DateTime.UtcNow.Ticks / (double)TimeSpan.TicksPerSecond - _restSince;
            return (passed - (RestSec - ChaosStopwatch.GetRemainingTime(_restClock))).ToString("F2", CultureInfo.InvariantCulture);
        }

        // Host: true once it was judged.
        private bool CompareClocks(float now)
        {
            string host = _missed[0].Read();
            var all = new List<string> { "host " + host };
            bool agree = float.TryParse(host, NumberStyles.Float, CultureInfo.InvariantCulture, out float wanted);
            for (int slot = 1; slot <= _guests; slot++)
            {
                string guest = _missed[slot].Read();
                if (guest == "" || host == "") { Limit("clocks-agree", now, LevelSec); return false; }
                all.Add($"guest {slot} {guest}");
                agree &= float.TryParse(guest, NumberStyles.Float, CultureInfo.InvariantCulture, out float missed) && Math.Abs(missed - wanted) <= MissedAgreeSec;
            }
            Check("clocks-agree", agree, $"s that the resting relic's clock did not count: {string.Join(", ", all.ToArray())}; allowed {MissedAgreeSec} apart");
            return true;
        }

        private void Enter(Step step, float now) { _step = step; _start = now; }

        private void Check(string name, bool ok, string detail)
        {
            if (ok) _host.Pass(name, detail);
            else _host.Fail(name, detail);
        }

        private void Limit(string check, float now, float limit)
        {
            if (now - _start <= limit) return;
            _host.Fail(check, $"not within {limit:F0} s: scene={Scene} loading={LoadingScreen.loading} all wizards={AllWizards()} state={NetManager.State}");
            Finish();
        }

        private void Finish()
        {
            F4Patches.UnpatchAll();
            _step = Step.Done;
            _host.Finish();
        }
    }
}
#endif

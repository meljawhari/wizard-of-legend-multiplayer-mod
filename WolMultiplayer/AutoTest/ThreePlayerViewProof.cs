#if DEBUG
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // What the scenarios with a hub full of wizards share: join, the host's real game start, the hub
    // ready gate, "every guest ready", then the scenario's own part, then "every guest done".
    // DriveGo (DEBUG only) is the host's signal for both.
    internal abstract class HubScenario : IAutoTestScenario
    {
        private enum Phase { Boot, Join, Hub, Hubbed, Arena, Ready, Act, Report, Grace, Done }

        private const float JoinTimeoutSec = 120f;
        private const float HubTimeoutSec = 210f;
        private const float SignalTimeoutSec = 90f;
        private const string Arena = "PvPArena";

        protected readonly IScenarioHost Host;
        protected readonly int Guests;
        private readonly F4HostBootstrapper _bootstrap;
        private Phase _phase = Phase.Boot;
        protected float PhaseStart { get; private set; }
        private float _nextRetry;
        private HubRendezvous _rendezvous;
        private readonly bool _versus;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        // versus: the scenario's part runs in a versus round, after its bell. The title menu's Versus leads to a lobby
        // made for two, so the run starts in the hub as co-op does and the host goes on to the arena.
        protected HubScenario(IScenarioHost host, int guests, bool versus = false)
        {
            Host = host;
            Guests = guests;
            _versus = versus;
            _bootstrap = new F4HostBootstrapper(host, "hub-ready");
            _rendezvous = new HubRendezvous(guests);
            DebugMarkers.Ensure(host.ScenarioName, host.IsHostRole ? "host" : "client");
            InputCapture.SetScriptedProvider(Script);
        }

        protected bool IsHost => Host.IsHostRole;

        // Everybody is in and the lobby stands: asked every tick until the hub is there. The host starts the game once it is true.
        protected virtual bool LobbyDone(float now) => true;
        // The scenario's part starts: on the host when every guest is ready, on a guest at the signal.
        protected virtual void Begin(float now) { }
        // Every tick of the scenario's part; true once this instance has made its checks.
        protected abstract bool Act(float now);
        // Scripted input during the scenario's part.
        protected virtual void Drive(InputState state) { }

        private InputState Script()
        {
            var state = new InputState();
            // A guest says "ready" and later "done" with Confirm, which does nothing in the hub.
            if (!IsHost && (_phase == Phase.Hubbed || _phase == Phase.Ready || _phase == Phase.Report)) _rendezvous.Beat(state);
            else if (_phase == Phase.Act) Drive(state);
            return state;
        }

        public void Tick(float now)
        {
            DebugMarkers.StatusText = "phase=" + _phase;
            // The scenario's part can end a round. The game then takes all wizards away until the host has joined again, and
            // without a wizard a guest sends no input, so its "done" never came (layout-versus-4, 2026-12-27_16-57-15).
            if ((_phase == Phase.Act || _phase == Phase.Report) && SceneManager.GetActiveScene().name == Arena && !_bootstrap.PumpRejoin(now)) { Finish(); return; }
            switch (_phase)
            {
                case Phase.Boot:
                    if (IsHost) NetManager.StartHost();
                    Enter(Phase.Join, now);
                    break;
                case Phase.Join: TickJoin(now); break;
                case Phase.Hub: TickHub(now); break;
                case Phase.Hubbed: TickSignal(now, "hub", Phase.Arena); break;
                case Phase.Arena: TickArena(now); break;
                case Phase.Ready: TickSignal(now, "ready", Phase.Act); break;
                case Phase.Act:
                    if (!Act(now)) break;
                    _rendezvous = new HubRendezvous(Guests);
                    Enter(Phase.Report, now);
                    break;
                case Phase.Report: TickSignal(now, "done", Phase.Grace); break;
                case Phase.Grace:
                    if (!IsHost || now - PhaseStart > 4f) Finish();
                    break;
            }
        }

        private void Enter(Phase phase, float now)
        {
            _phase = phase;
            PhaseStart = now;
        }

        protected void Check(string name, bool ok, string detail)
        {
            if (ok) Host.Pass(name, detail);
            else Host.Fail(name, detail);
        }

        protected void Abort(string name, string detail)
        {
            Host.Fail(name, detail);
            Finish();
        }

        private void Finish()
        {
            _phase = Phase.Done;
            F4Patches.UnpatchAll();
            Host.Finish();
        }

        private void TickJoin(float now)
        {
            // One game too many joins, waits for a signal that was given before it came, and gives up (layout with two games, 2026-12-28_17-25-10).
            int others = Plugin.AutoTestExpectedClients.Value;
            if (others != Guests)
            {
                Abort("right-number-of-games", $"this scenario is for {Guests + 1}, started with {others + 1}: see its line in scripts/suites");
                return;
            }
            if (!IsHost && NetManager.State == ConnectionState.Idle && now >= _nextRetry)
            {
                _nextRetry = now + 5f;
                NetManager.StartClient(RawPeer.Loopback);
            }
            if (F4Mesh.Joined(IsHost, Guests))
            {
                Host.Pass("joined", IsHost ? $"{Guests} guests" : $"slot {NetManager.OwnSlot}");
                Enter(Phase.Hub, now);
            }
            else if (now - PhaseStart > JoinTimeoutSec) Abort("joined", $"state={NetManager.State}");
        }

        private void TickHub(float now)
        {
            if (!LobbyDone(now) && IsHost) return;
            if (_bootstrap.Pump(now) == F4HostBootstrapper.Status.Failed) { Finish(); return; }
            var scripts = GameController.playerScripts;
            bool ready = SceneManager.GetActiveScene().name == ScenarioGates.HubScene && !LoadingScreen.loading && scripts != null;
            for (int slot = 0; ready && slot <= Guests; slot++) ready = scripts![slot] != null && scripts[slot].fsm != null;
            if (!ready)
            {
                if (now - PhaseStart > HubTimeoutSec) Abort("hub-ready", $"scene={SceneManager.GetActiveScene().name}");
                return;
            }
            Gate gate = ScenarioGates.PollHub(Host, now, Finish);
            if (gate != Gate.Open) return;
            Host.Pass("hub-ready", $"{Guests + 1} wizards");
            Enter(_versus ? Phase.Hubbed : Phase.Ready, now);
        }

        // Nobody moves here: the bell rings when everybody stands at the start place.
        private void TickArena(float now)
        {
            var scripts = GameController.playerScripts;
            bool live = SceneManager.GetActiveScene().name == Arena && !LoadingScreen.loading && GameController.pvpOn && scripts != null;
            for (int slot = 0; live && slot <= Guests; slot++)
                live = scripts![slot] != null && scripts[slot].fsm != null && !scripts[slot].health.invulnerable;
            if (live)
            {
                Host.Pass("versus-round", "the bell rang");
                _rendezvous = new HubRendezvous(Guests);
                Enter(Phase.Ready, now);
            }
            else if (now - PhaseStart > HubTimeoutSec)
                Abort("versus-round", $"scene={SceneManager.GetActiveScene().name} bell={GameController.pvpOn}");
        }

        private void TickSignal(float now, string what, Phase next)
        {
            if (IsHost)
            {
                Gate gate = _rendezvous.Poll(Host, now - PhaseStart);
                if (gate == Gate.Failed) { _phase = Phase.Done; return; }
                if (gate != Gate.Open) return;
                if (next == Phase.Act) Begin(now);
                NetManager.SendMsg(MsgType.DriveGo, new byte[0]);
                if (next == Phase.Arena) GameController.LoadLevel(Arena); // once: the game calls it again itself
            }
            else if (NetManager.PendingDriveGo)
            {
                NetManager.ConsumeDriveGo();
                if (next == Phase.Act) Begin(now);
            }
            else
            {
                if (now - PhaseStart > SignalTimeoutSec || !NetManager.IsConnected)
                    Abort("host-signal-" + what, $"connected={NetManager.IsConnected}");
                return;
            }
            Enter(next, now);
        }

        protected static bool IsActing(Player p)
        {
            string s = p.fsm.currentStateName;
            return s != "Idle" && s != "Run";
        }
    }

    // view-3p: three wizards in the hub. The first guest (A) changes its outfit and attacks; the other
    // guest (B) and the host must see both on A's wizard, although B only hears from A through the
    // host. Every instance's round trip time stays sane while three instances ping each other.
    [Scenario("view-3p", 2)]
    internal sealed class ThreePlayerViewProof : HubScenario
    {
        private const int Actor = 1;
        private const string Outfit = "Patience";
        private const float CastSec = 8f;
        private const float WatchSec = 10f;
        private const float TapSec = 0.6f;
        private const int RttLimitMs = 250;

        private string _outfitBefore = "";
        private int _actorActed, _actorIdle, _hostActed, _samples;
        private readonly HashSet<string> _states = new HashSet<string>();
        private float _nextTap;
        private bool _release;
        private float _nextRttAt;
        private int _rttSamples, _rttBad, _rttWorst;

        public ThreePlayerViewProof(IScenarioHost host, int guests) : base(host, guests) { }

        private bool IsActor => !IsHost && NetManager.OwnSlot == Actor;

        protected override void Begin(float now)
        {
            var wizard = GameController.playerScripts[Actor];
            _outfitBefore = wizard.outfitID;
            _nextRttAt = now + 1f;
            if (!IsActor) return;
            bool accepted = wizard.EquipOutfit(Outfit);
            Check("actor-changes-outfit", accepted && wizard.outfitID == Outfit && _outfitBefore != Outfit,
                $"{_outfitBefore} -> {wizard.outfitID}");
        }

        protected override void Drive(InputState state)
        {
            if (!IsActor) return;
            float t = Time.unscaledTime - PhaseStart;
            if (_release)
            {
                state.ReleasedButtons.Add("Skill0");
                _release = false;
            }
            else if (t > 1f && t < CastSec && Time.unscaledTime >= _nextTap)
            {
                _nextTap = Time.unscaledTime + TapSec;
                state.AimVector = Vector2.right;
                state.PressedButtons.Add("Skill0");
                state.HeldButtons.Add("Skill0");
                _release = true;
            }
        }

        protected override bool Act(float now)
        {
            var actor = GameController.playerScripts[Actor];
            var hostWizard = GameController.playerScripts[0];
            _samples++;
            if (IsActing(actor))
            {
                _actorActed++;
                _states.Add(actor.fsm.currentStateName);
            }
            else _actorIdle++;
            if (IsActing(hostWizard)) _hostActed++;
            SampleRtt(now);
            if (now - PhaseStart < WatchSec) return false;

            var states = new List<string>(_states);
            string seen = $"acted in {_actorActed} of {_samples} frames ({string.Join(",", states.ToArray())})";
            Check("actor-wizard-attacks", _actorActed > 0 && _actorIdle > 0, seen);
            Host.None("host-wizard-does-not-attack", _hostActed, _actorActed, "frames in which the actor attacked had the host's wizard acting");
            Check("actor-wizard-wears-outfit", actor.outfitID == Outfit && _outfitBefore != Outfit,
                $"{_outfitBefore} -> {actor.outfitID}");
            Check("rtt-sane", _rttSamples >= 4 && _rttBad == 0,
                $"{_rttBad} of {_rttSamples} samples missing or over {RttLimitMs} ms, worst {_rttWorst} ms");
            return true;
        }

        // Forgotten after each sample: the next one needs a fresh Pong (pings go out every 0.5 s).
        private void SampleRtt(float now)
        {
            if (now < _nextRttAt) return;
            _nextRttAt = now + 1.5f;
            int rtt = NetManager.LastRttMs;
            _rttSamples++;
            if (rtt < 0 || rtt > RttLimitMs) _rttBad++;
            _rttWorst = Mathf.Max(_rttWorst, rtt);
            AccessTools.PropertySetter(typeof(NetManager), nameof(NetManager.LastRttMs)).Invoke(null, new object[] { -1 });
        }
    }
}
#endif

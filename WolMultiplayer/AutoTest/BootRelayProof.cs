#if DEBUG
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // boot-relay: the host starts the game while the guest still sits at its first title screen, which
    // the game reports as scene "InitialLoad". The scene is relayed once, by the game's own load, and
    // the guest has to follow. No bootstrapper here: its backstop re-sends the scene and would hide a
    // lost relay.
    //
    // Not covered: a relay before GameController.Start. A player cannot join before the title menu.
    [Scenario("boot-relay")]
    internal sealed class BootRelayProof : IAutoTestScenario
    {
        private enum Phase { Boot, Join, Arrive, Load, Grace, Done }

        private const float JoinTimeoutSec = 120f;
        private const float ArriveTimeoutSec = 60f;
        private const float LoadTimeoutSec = 90f;
        private const float GraceSec = 4f;
        private const float SettleSec = 3f; // the host's join replay is done before it starts

        private readonly IScenarioHost _host;
        private Phase _phase = Phase.Boot;
        private float _start;
        private float _nextRetry;
        private bool _started;
        private bool _waitingAtTitle;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public BootRelayProof(IScenarioHost host) { _host = host; }

        public void Tick(float now)
        {
            DebugMarkers.StatusText = "phase=" + _phase;
            switch (_phase)
            {
                case Phase.Boot:
                    if (_start == 0f) _start = now;
                    if (SceneThings.One<TitleScreen>() == null)
                    {
                        if (now - _start > JoinTimeoutSec) Abort("title-screen", "not reached");
                        return;
                    }
                    if (_host.IsHostRole) NetManager.StartHost();
                    Enter(Phase.Join, now);
                    break;
                case Phase.Join: TickJoin(now); break;
                case Phase.Arrive: if (_host.IsHostRole) TickStart(now); else TickArrive(now); break;
                case Phase.Load: if (_host.IsHostRole) TickHostWait(now); else TickLoad(now); break;
                case Phase.Grace: TickGrace(now); break;
            }
        }

        private void Enter(Phase phase, float now)
        {
            _phase = phase;
            _start = now;
        }

        private void Abort(string check, string detail)
        {
            _host.Fail(check, detail);
            Finish();
        }

        private void Finish()
        {
            _phase = Phase.Done;
            _host.Finish();
        }

        private void TickJoin(float now)
        {
            if (!_host.IsHostRole && NetManager.State == ConnectionState.Idle && now >= _nextRetry)
            {
                _nextRetry = now + 3f;
                NetManager.StartClient(RawPeer.Loopback);
            }
            if (F4Mesh.Joined(_host.IsHostRole, 1))
            {
                _waitingAtTitle = SceneManager.GetActiveScene().name == "InitialLoad";
                _host.Pass("joined", $"in scene {SceneManager.GetActiveScene().name}");
                Enter(Phase.Arrive, now);
            }
            else if (now - _start > JoinTimeoutSec) Abort("joined", $"state={NetManager.State}");
        }

        private void TickStart(float now)
        {
            if (now - _start < SettleSec) return;
            var title = SceneThings.One<TitleScreen>();
            if (title == null) { Abort("game-started", "no title screen"); return; }
            GameController.coopOn = true;       // what "Two Players" does,
            title.StartGame(loadPvP: false);    // without the local-controller check
            _started = true;
            Enter(Phase.Load, now);
        }

        private void TickHostWait(float now)
        {
            // The guest reports with its pause flag once it stands in the host's scene.
            if (_started && PauseSync.IsMenuOpen(1))
            {
                _host.Pass("guest-arrived", $"host in {SceneManager.GetActiveScene().name}");
                Enter(Phase.Grace, now);
            }
            else if (now - _start > LoadTimeoutSec) Abort("guest-arrived", "the guest never reported");
        }

        private void TickArrive(float now)
        {
            // The relay counter restarts with the Welcome, so it counts this session's relays.
            if (NetManager.DebugRoomTransitionArrivals > 0)
            {
                if (_waitingAtTitle) _host.Pass("relay-arrived-at-first-title", "guest was in InitialLoad when it joined");
                else _host.Fail("relay-arrived-at-first-title", "the guest had already left InitialLoad");
                Enter(Phase.Load, now);
            }
            else if (now - _start > ArriveTimeoutSec) Abort("relay-arrived-at-first-title", "no scene from the host");
        }

        // Judged at the end: a second relay would come after the first.
        private void TickGrace(float now)
        {
            if (now - _start < (_host.IsHostRole ? GraceSec + 2f : GraceSec)) return; // the guest needs the host
            if (!_host.IsHostRole)
            {
                if (NetManager.DebugRoomTransitionArrivals == 1) _host.Pass("one-relay", "the scene was sent once");
                else _host.Fail("one-relay", $"{NetManager.DebugRoomTransitionArrivals} relays arrived");
            }
            Finish();
        }

        private void TickLoad(float now)
        {
            string scene = SceneManager.GetActiveScene().name;
            if (scene != ScenarioGates.HubScene || LoadingScreen.loading)
            {
                if (now - _start > LoadTimeoutSec) Abort("relay-landed", $"still in {scene}");
                return;
            }
            _host.Pass("relay-landed", $"in {scene} after {now - _start:F1}s");
            NetManager.SendMsg(MsgType.PauseState, new byte[] { 0, 1 });
            Enter(Phase.Grace, now);
        }
    }
}
#endif

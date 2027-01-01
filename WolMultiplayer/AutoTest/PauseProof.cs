#if DEBUG
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // pause-sync / pause-sync-3p: the online pause menu, in the hub.
    //   1 the host alone opens the menu: guests see the flag and the label, the world runs
    //   2 everyone opens it: time stops everywhere, the link stays alive for 6 s
    //   3 guest 1 closes it: the world runs again everywhere, menus still open
    //   4 versus flag on, everyone in the menu: the world keeps running; flag off: it stops
    //   5 (3 players) the last guest drops: the world runs again for the two who stay
    //   6 it stays running until a menu is opened anew
    // With nobody left the host's own pause goes on: pause-alone (PauseAloneProof.cs).
    // The menu is opened and closed with the Menu button, so the game's own way there is covered too.
    // The menu flags themselves tell each instance how far the others are. Everything is read at
    // the start of the pump, a frame or more after the mod last wrote it.
    [Scenario("pause-sync", 1)]
    [Scenario("pause-sync-3p", 2)]
    internal sealed class PauseProof : IAutoTestScenario
    {
        private enum Phase
        {
            Boot, Join, Hub, HostMenu, AllMenu, Hold, OneCloses, Running,
            Versus, PausesAgain, Drop, StaysRunning, NewPause, Grace, Done
        }

        private const float JoinTimeoutSec = 120f;
        private const float HubTimeoutSec = 210f;
        private const float StepTimeoutSec = 30f;
        private const float SlowGuestSec = 90f;  // the host may be ready long before the last guest
        private const float RetrySec = 5f;
        private const float WindowSec = 3f;      // how long a running world is watched
        private const float GuestOpensAt = 7f;    // leaves the label on screen for the harness to take its picture
        private const float HoldSec = 6f;
        private const float ReactSec = 1f;       // from "I see the flag" to "time changed here"
        private const float VersusSec = 3f;
        private const float DropTimeoutSec = 15f; // the 5 s liveness check plus slack
        private const float MinWalkUnits = 1f;
        private const int MenuHeldFrames = 5;

        private readonly IScenarioHost _host;
        private readonly int _guests;
        private readonly F4HostBootstrapper _bootstrap;

        private Phase _phase = Phase.Boot;
        private float _start;
        private float _nextRetry;
        private bool _acted;          // this phase's one-time action or check is done
        private bool _reacted;
        private int _menuFrames;      // the Menu button stays down for so many more
        private float _reactStart;

        private float _watchReal, _watchGame;
        private Vector2 _walkFrom;
        private float _walked;
        private float _nextRttAt;
        private int _rttSamples, _rttMissing;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public PauseProof(IScenarioHost host, int guests)
        {
            _host = host;
            _guests = guests;
            _bootstrap = new F4HostBootstrapper(host, "hub-ready");
            DebugMarkers.Ensure(host.ScenarioName, host.IsHostRole ? "host" : "client");
            InputCapture.SetScriptedProvider(Script);
        }

        private bool IsHost => _host.IsHostRole;
        private int Own => InputCapture.LocalSlot;
        private bool IsCloser => Own == 1;
        private bool IsDropper => Own == _guests;

        private static bool TimeStopped => PauseSync.WorldPaused && Time.timeScale == 0f;
        private static bool TimeRuns => Time.timeScale == 1f && Mathf.Abs(Time.fixedDeltaTime - 0.01f) < 0.0001f;
        private static string TimeText => string.Format(CultureInfo.InvariantCulture,
            "worldPaused={0} timeScale={1} fixedDeltaTime={2}", PauseSync.WorldPaused, Time.timeScale, Time.fixedDeltaTime);

        // The game opens the menu when the button goes down and closes it when it comes up again.
        private void PressMenu()
        {
            if (_menuFrames == 0) _menuFrames = MenuHeldFrames;
        }

        // Guest 1 walks right, then left, while only the host is in the menu. Not for 2 s: there a
        // run turns into a sprint, which ends in a slide.
        private InputState Script()
        {
            var state = new InputState();
            if (_menuFrames > 0)
            {
                if (_menuFrames == MenuHeldFrames) state.PressedButtons.Add("Menu");
                if (--_menuFrames == 0) state.ReleasedButtons.Add("Menu");
                else state.HeldButtons.Add("Menu");
            }
            if (_phase != Phase.HostMenu || !IsCloser || !PauseSync.IsMenuOpen(0)) return state;
            float t = Time.unscaledTime - _start;
            if (t < 0.75f) state.MoveVector = Vector2.right;
            else if (t < 1.5f) state.MoveVector = Vector2.left;
            return state;
        }

        public void Tick(float now)
        {
            DebugMarkers.StatusText = "phase=" + _phase;
            switch (_phase)
            {
                case Phase.Boot:
                    if (NetManager.State == ConnectionState.Idle) F4Mesh.StartOurRole(IsHost);
                    Enter(Phase.Join, now);
                    break;
                case Phase.Join: TickJoin(now); break;
                case Phase.Hub: TickHub(now); break;
                case Phase.HostMenu: TickHostMenu(now); break;
                case Phase.AllMenu: TickAllMenu(now); break;
                case Phase.Hold: TickHold(now); break;
                case Phase.OneCloses: TickOneCloses(now); break;
                case Phase.Running: TickRunning(now); break;
                case Phase.Versus: TickVersus(now); break;
                case Phase.PausesAgain: TickPausesAgain(now); break;
                case Phase.Drop: TickDrop(now); break;
                case Phase.StaysRunning: TickStaysRunning(now); break;
                case Phase.NewPause: TickNewPause(now); break;
                case Phase.Grace: // the guests need the host for their last check
                    if (now - _start > 4f) Finish();
                    break;
            }
        }

        private void Enter(Phase phase, float now)
        {
            _phase = phase;
            _start = now;
            _acted = false;
            _reacted = false;
        }

        private void Finish()
        {
            _phase = Phase.Done;
            _host.Finish();
        }

        private void Check(string name, bool ok, string detail)
        {
            if (ok) _host.Pass(name, detail);
            else _host.Fail(name, detail);
        }

        private void Abort(string name, string detail)
        {
            _host.Fail(name, detail);
            Finish();
        }

        private bool TimedOut(string name, float now, float limit = StepTimeoutSec)
        {
            if (now - _start <= limit) return false;
            Abort(name, $"nothing after {limit:F0}s: {TimeText} menus={Menus()} connected={NetManager.IsConnected}");
            return true;
        }

        private string Menus()
        {
            string text = "";
            for (int slot = 0; slot <= _guests; slot++) text += PauseSync.IsMenuOpen(slot) ? "1" : "0";
            return text;
        }

        private bool AllMenusOpen()
        {
            for (int slot = 0; slot <= _guests; slot++)
                if (!PauseSync.IsMenuOpen(slot)) return false;
            return true;
        }

        // Within ReactSec of the first call: passes the check when the condition holds, fails and
        // ends the run when it does not. True once passed.
        private bool Within(string name, bool condition, float now, float limit = ReactSec)
        {
            if (!_reacted) { _reacted = true; _reactStart = now; }
            float took = now - _reactStart;
            if (condition)
            {
                _host.Pass(name, $"after {took:F2}s, {TimeText}");
                return true;
            }
            if (took > limit) Abort(name, $"not within {limit:F0}s: {TimeText} menus={Menus()}");
            return false;
        }

        private void StartWatch(float now)
        {
            _watchReal = now;
            _watchGame = Time.time;
        }

        private void CheckWatch(string name, float now)
        {
            float real = now - _watchReal, game = Time.time - _watchGame;
            Check(name, TimeRuns && game > real * 0.7f, $"{game:F1}s of game time in {real:F1}s, {TimeText}");
        }

        private void TickJoin(float now)
        {
            if (!IsHost && NetManager.State == ConnectionState.Idle && now >= _nextRetry)
            {
                _nextRetry = now + RetrySec;
                NetManager.StartClient(Plugin.HostIP.Value);
            }
            if (F4Mesh.Joined(IsHost, _guests))
            {
                _host.Pass("joined", IsHost ? $"{_guests} guests" : $"slot {Own}");
                Enter(Phase.Hub, now);
            }
            else TimedOut("joined", now, JoinTimeoutSec);
        }

        private void TickHub(float now)
        {
            if (_bootstrap.Pump(now) == F4HostBootstrapper.Status.Failed) { Finish(); return; }
            var scripts = GameController.playerScripts;
            bool ready = SceneManager.GetActiveScene().name == ScenarioGates.HubScene && !LoadingScreen.loading && scripts != null;
            for (int slot = 0; ready && slot <= _guests; slot++) ready = scripts![slot] != null;
            if (!ready) { TimedOut("hub-ready", now, HubTimeoutSec); return; }
            if (ScenarioGates.PollHub(_host, now) != Gate.Open) return;
            _host.Pass("hub-ready", $"{_guests + 1} wizards");
            Enter(Phase.HostMenu, now);
        }

        private void TickHostMenu(float now)
        {
            if (IsHost && !_reacted)
            {
                if (now - _start < 2f) return;
                _reacted = true;
                PressMenu();
                _start = now;
                StartWatch(now);
                _walkFrom = GameController.playerScripts[1].transform.position;
                return;
            }
            if (!IsHost && !_reacted)
            {
                if (!PauseSync.IsMenuOpen(0)) { TimedOut("host-flag-seen", now, HubTimeoutSec); return; }
                _reacted = true;
                _host.Pass("host-flag-seen", $"menus={Menus()}");
                _start = now;
                StartWatch(now);
                PauseHud.DrawnFrames = 0;
                return;
            }

            if (IsHost && GameController.playerScripts[1] != null)
                _walked = Mathf.Max(_walked, Vector2.Distance(_walkFrom, GameController.playerScripts[1].transform.position));

            if (!_acted && now - _start >= WindowSec)
            {
                _acted = true;
                CheckWatch("world-runs-one-paused", now);
                Check("not-paused-yet", !PauseSync.WorldPaused, $"menus={Menus()}");
                // The host is in its menu: the game itself silences every sound while it is open.
                Check("sound-goes-on", !SoundManager.isPaused, $"menu open here: {PauseSync.IsMenuOpen(Own)}");
                if (!IsHost) Check("label-drawn", PauseHud.DrawnFrames > 0, $"{PauseHud.DrawnFrames} labels drawn");
                Plugin.Log.LogInfo("[AUTOTEST-CAPTURE] label=paused-label");
            }
            bool open = PauseSync.IsMenuOpen(Own);
            if (!IsHost && _acted && !open && now - _start >= GuestOpensAt) PressMenu();

            if (_acted && AllMenusOpen())
            {
                CoverageProbe.Hit("menu.PauseMenuUI"); // open on every screen
                if (IsHost) Check("guest-walks-host-paused", _walked > MinWalkUnits, $"guest 1 moved {_walked:F1} units on the host");
                Enter(Phase.AllMenu, now);
            }
            else TimedOut("all-menus-open", now, SlowGuestSec);
        }

        private void TickAllMenu(float now)
        {
            if (!Within("world-pauses", TimeStopped, now)) return;
            StartWatch(now);
            _nextRttAt = now;
            _rttSamples = -1;
            _rttMissing = 0;
            Enter(Phase.Hold, now);
        }

        private void TickHold(float now)
        {
            // Forget the round trip time every 1.5 s; pings go out every 0.5 s, so it must be back.
            if (now >= _nextRttAt)
            {
                _nextRttAt = now + 1.5f;
                if (_rttSamples >= 0 && NetManager.LastRttMs < 0) _rttMissing++;
                _rttSamples++;
                AccessTools.PropertySetter(typeof(NetManager), nameof(NetManager.LastRttMs)).Invoke(null, new object[] { -1 });
            }
            if (now - _start < HoldSec) return;

            float game = Time.time - _watchGame;
            Check("world-stands-still", TimeStopped && game < 0.05f, $"{game:F2}s of game time in {HoldSec:F0}s, {TimeText}");
            Check("sound-stops", SoundManager.isPaused, TimeText);
            Check("ping-while-paused", _rttSamples >= 3 && _rttMissing == 0, $"{_rttMissing} of {_rttSamples} samples missing");
            Check("nobody-dropped", IsHost ? NetManager.PeerSlotCount == _guests : NetManager.IsConnected, $"peers={NetManager.PeerSlotCount}");
            Enter(Phase.OneCloses, now);
        }

        private void TickOneCloses(float now)
        {
            // Everyone else is done with the hold before this.
            if (IsCloser && !_acted && now - _start >= 2f)
            {
                _acted = true;
                PressMenu();
                return;
            }
            if (PauseSync.IsMenuOpen(1)) { TimedOut("guest-closes", now); return; }
            if (!Within("world-resumes", TimeRuns && !PauseSync.WorldPaused, now)) return;
            StartWatch(now);
            Enter(Phase.Running, now);
        }

        private void TickRunning(float now)
        {
            if (now - _start < WindowSec) return;
            CheckWatch("world-runs-after-close", now);
            if (IsHost) GameController.TogglePvpMode(true); // relayed to the guests by PvpModePatch
            Enter(Phase.Versus, now);
        }

        private void TickVersus(float now)
        {
            if (!_reacted)
            {
                if (GameController.pvp && IsCloser && !_acted) { _acted = true; PressMenu(); }
                if (!GameController.pvp || !AllMenusOpen()) { TimedOut("versus-all-menus-open", now); return; }
                _reacted = true;
                _start = now;
                StartWatch(now);
                return;
            }
            if (PauseSync.WorldPaused || Time.timeScale == 0f) { Abort("versus-never-pauses", TimeText); return; }
            if (now - _start < VersusSec) return;
            CheckWatch("versus-never-pauses", now);
            Enter(Phase.PausesAgain, now);
        }

        private void TickPausesAgain(float now)
        {
            if (IsHost && !_acted && now - _start >= 1f)
            {
                _acted = true;
                GameController.TogglePvpMode(false);
            }
            if (GameController.pvp) { TimedOut("versus-ends", now); return; }
            if (!Within("pauses-again-in-coop", TimeStopped, now)) return;
            if (_guests == 1) Enter(Phase.Grace, now);
            else Enter(Phase.Drop, now);
        }

        private void TickDrop(float now)
        {
            if (IsDropper)
            {
                if (now - _start < 2f) return;
                _host.Note("dropped", F4HardDrop.Execute()); // the others check what follows
                Finish();
                return;
            }
            if (!Within("world-resumes-after-drop", TimeRuns && !PauseSync.WorldPaused && !PauseSync.IsMenuOpen(_guests), now, DropTimeoutSec))
                return;
            Check("own-menu-still-open", GameUI.pauseMenu.paused, $"menus={Menus()}");
            StartWatch(now);
            Enter(Phase.StaysRunning, now);
        }

        private void TickStaysRunning(float now)
        {
            if (now - _start < WindowSec) return;
            CheckWatch("world-runs-after-drop", now);
            Check("no-pause-after-drop", !PauseSync.WorldPaused, $"menus={Menus()}");
            Enter(Phase.NewPause, now);
        }

        // Three players: host and guest 1 are still in their menus. Closing and opening one is a new pause.
        private void TickNewPause(float now)
        {
            if (IsCloser)
            {
                if (!_acted && now - _start >= 1f) { _acted = true; PressMenu(); }
                else if (_acted && !GameUI.pauseMenu.paused && now - _start >= 2f) PressMenu();
            }
            if (TimeStopped)
            {
                _host.Pass("new-pause", $"menus={Menus()}, {TimeText}");
                Enter(Phase.Grace, now);
            }
            else TimedOut("new-pause", now);
        }
    }
}
#endif

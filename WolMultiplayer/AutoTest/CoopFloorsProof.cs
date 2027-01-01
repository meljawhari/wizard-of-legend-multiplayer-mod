#if DEBUG
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // coop-floors-3p: three players leave a floor the way the game means it.
    //
    // A floor has no exit portal at first. Somebody presses Interact in the circle of the exit
    // room, which calls the floor's guardian. When it is dead the portal appears, and one player
    // pressing Interact in it takes the whole party to the next floor.
    //
    // Slot 1, a guest, does both presses, by scripted input that reaches the host over the relay.
    // Every instance checks that there is no portal before the call, that the guardian's wave and
    // then the portal appear on its own screen, and that it lands on the next floor with 3/3 wizards.
    //
    // Only the host starts the portal: a guest whose own game does it fails.
    // The host is in the circle first. The guest opens its equipment menu there and presses Interact,
    // which must call nothing, closes it, sees the button prompt and calls the guardian.
    // The host stands in the portal too: both see the button prompt, and the guest's press still counts.
    // A guest in the portal first presses Interact with its pause menu open, which must start nothing.
    // The others have a screen of the pause menu open when the party leaves; it must be gone, and
    // time must stand still, while the level summary is shown.
    //
    // Not covered: the walk across the floor (the host puts the party into the exit room) and
    // winning the fight (wizards are invulnerable, the guardian's wave is killed by force).
    internal sealed class CoopFloorsProof : IAutoTestScenario
    {
        private enum Phase { Boot, AwaitConnect, Setup, GoFloor, AwaitFloor, ExitRoom, Verify, Report }

        private const float ConnectTimeoutSec = 120f;
        private const float ConnectRetrySec = 5f;
        private const float SetupTimeoutSec = 90f;

        private const string EntryScene = "Ice";
        private const string NextScene = "Earth";
        private const float FloorLoadTimeoutSec = 60f;
        private const float ExitTimeoutSec = 120f;
        private const float GuestExtraSec = 30f;   // guests outlast the host's own timeout
        private const float VerifyTimeoutSec = 60f;
        private const string InteractButton = "Interact";
        private const int UserSlot = 1;              // the guest that presses Interact
        private const float InteractRange = 0.8f;    // well inside the circle and the portal
        private const float TapSec = 0.5f;
        private const float FightShownSec = 3f;      // the guardian lives this long on every screen
        // Seconds after the portal appeared
        private const float UserMenuFrom = 1f;
        private const float UserMenuUntil = 3f;
        private const float OthersMenuFrom = 4f;
        private const float OthersChooseAt = 4.5f;
        private const float PortalUseAt = 6f;
        private const float SummaryCheckSec = 1f;
        private const float SummaryShownSec = 2f;
        private const float ReportSec = 5f;

        private readonly IScenarioHost _host;
        private Phase _phase = Phase.Boot;
        private float _phaseStart;
        private float _nextRetry;
        private readonly F4HostBootstrapper _boot;
        private readonly HubRendezvous _hubReady = new HubRendezvous(2);
        private bool _floorRequested;
        private bool _placed;
        private bool _called;
        private bool _portalUsed;
        private static bool _startedHere;            // guest: its own game started the portal
        private Vector2 _exitPos;                    // the circle, later the portal
        private float _guardSeenAt = -1f;
        private float _portalSeenAt = -1f;
        private float _summaryAt = -1f;
        private int _menuStep;
        private bool _summaryChecked;
        private bool _promptChecked;
        private bool _circlePromptChecked;
        private float _nextKill;
        private float _nextTap;
        private string? _pressed;
        private const int MenuPresses = 3;
        private int _menuPresses;                    // Interact in the circle with the equipment menu open
        private bool _menuTested;
        private readonly HashSet<int> _before = new HashSet<int>(); // enemies older than the call
        private readonly bool[] _landed = new bool[NetManager.MaxSlots];

        public string[] RequiredTags =>
            new[]
            {
                "F8.floors.setup", "F8.floors.entry-entered", "F8.floors.guardian", "F8.floors.portal-found",
                "F8.floors.interact", "F8.floors.next-entered",
            };

        public string[] ResidueTags => new string[0];

        public CoopFloorsProof(IScenarioHost host)
        {
            _host = host;
            _boot = new F4HostBootstrapper(host, "host-bootstrap");
            DebugMarkers.Ensure(_host.ScenarioName, _host.IsHostRole ? "host" : "client");
            InputCapture.SetScriptedProvider(BotPolicy);
            _startedHere = false;
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(NextLevelLoader), "Update"),
                prefix: new HarmonyMethod(typeof(CoopFloorsProof), "PortalPrefix"),
                postfix: new HarmonyMethod(typeof(CoopFloorsProof), "PortalPostfix"));
        }

        // The game starts a portal in here. The host's word sets the same field, but from outside.
        private static void PortalPrefix(bool ___portalEntered, out bool __state) => __state = ___portalEntered;

        private static void PortalPostfix(bool ___portalEntered, bool __state)
        {
            if (___portalEntered && !__state && NetManager.IsConnected && !NetManager.IsHost) _startedHere = true;
        }

        private int OwnSlot => _host.IsHostRole ? 0 : NetManager.OwnSlot;

        private void Finish()
        {
            F4Patches.UnpatchAll();
            _host.Finish();
        }

        // Guest: past its own hub gate, host not gone yet.
        private bool WaitingInHub => !_host.IsHostRole && _phase == Phase.AwaitFloor &&
                                     SceneManager.GetActiveScene().name == ScenarioGates.HubScene;

        private InputState BotPolicy()
        {
            var state = new InputState();
            if (WaitingInHub) { _hubReady.Beat(state); return state; }
            if (_phase == Phase.Report && !_host.IsHostRole) { _hubReady.Beat(state); return state; }
            if (_phase != Phase.ExitRoom || SceneManager.GetActiveScene().name != EntryScene) return state;

            var scripts = GameController.playerScripts;
            int own = OwnSlot;
            var me = scripts != null && own >= 0 && own < scripts.Length ? scripts[own] : null;
            if (me == null || _exitPos == Vector2.zero) return state;

            // The host stands in the portal beside the guest who uses it, the third player out of the way.
            // The game's shortcut portals are further up in the room.
            if (own == 2 && !_called) return state;
            if (own == UserSlot && !_called && !HostInCircle(scripts![0])) return state;
            Vector2 goal = own == 2 ? _exitPos + new Vector2(4f, -1f) : _exitPos;
            // Aim by the position the host has for this wizard, since the host decides who is close enough.
            Vector2 at = _host.IsHostRole ? (Vector2)me.transform.position : PlayerStateSync.LastStreamPos[own];
            Vector2 to = goal - at;
            DebugMarkers.StatusText = $"exit room d={to.magnitude:F1} called={_called} portal={_portalSeenAt >= 0f}";
            if (to.magnitude > InteractRange) { state.MoveVector = to.normalized; return state; }
            if (own != UserSlot) return state;

            float now = Time.unscaledTime;
            if (_pressed != null)
            {
                state.ReleasedButtons.Add(_pressed);
                _pressed = null;
            }
            else if (now >= _nextTap && (!_called || _menuStep == 1 || (_portalSeenAt >= 0f && now - _portalSeenAt > PortalUseAt)))
            {
                _nextTap = now + TapSec;
                _pressed = _called ? InteractButton : CircleButton(me);
                state.PressedButtons.Add(_pressed);
                state.HeldButtons.Add(_pressed);
            }
            return state;
        }

        private bool HostInCircle(Player? host) =>
            host != null && Vector2.Distance(host.transform.position, _exitPos) <= InteractRange + 0.3f;

        // The guest in the circle: open the menu, press Interact in it, close it, then call the guardian.
        private string CircleButton(Player me)
        {
            // The own menu is the left one of the two.
            bool open = MenuStance.IsOpen(me) && Traverse.Create(GameUI.P1Hud).Field("equipMenuActive").GetValue<bool>();
            if (!_menuTested)
            {
                if (!open) return "EquipMenu";
                if (_menuPresses++ < MenuPresses) return InteractButton;
                _menuTested = true;
                _host.Pass("circle-waits-for-host", "Interact with the equipment menu open called nothing");
            }
            if (open) return "EquipMenu";
            if (!_circlePromptChecked)
            {
                _circlePromptChecked = true;
                if (OwnPrompts.Shows(MiniBossActivationCircle.currentMiniBossActivationCircle))
                    _host.Pass("circle-prompt", "shown to this player, with the host in the circle first");
                else _host.Fail("circle-prompt", $"not shown, wizards at {Positions()}");
            }
            return InteractButton;
        }

        private bool InRealScene()
        {
            string s = SceneManager.GetActiveScene().name;
            return s != "InitialLoad" && s != "TitleScreen";
        }

        private bool WizardsPresent(int n)
        {
            if (!InRealScene() || LoadingScreen.loading) return false;
            var scripts = GameController.playerScripts;
            if (scripts == null || scripts.Length < n) return false;
            for (int i = 0; i < n; i++)
                if (scripts[i] == null) return false;
            return true;
        }

        public void Tick(float now)
        {
            switch (_phase)
            {
                case Phase.Boot: TickBoot(now); break;
                case Phase.AwaitConnect: TickAwaitConnect(now); break;
                case Phase.Setup: TickSetup(now); break;
                case Phase.GoFloor: TickGoFloor(now); break;
                case Phase.AwaitFloor: TickAwaitFloor(now); break;
                case Phase.ExitRoom: TickExitRoom(now); break;
                case Phase.Verify: TickVerify(now); break;
                case Phase.Report: TickReport(now); break;
            }
        }

        private void EnterPhase(Phase p, float now) { _phase = p; _phaseStart = now; }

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
                ? NetManager.PeerSlotCount >= 2
                : NetManager.OwnSlot >= 1 && NetManager.IsConnected;
            if (joined)
            {
                _host.Pass("joined", _host.IsHostRole ? "2/2 clients slotted" : $"slot {NetManager.OwnSlot}");
                EnterPhase(Phase.Setup, now);
                return;
            }
            if (now - _phaseStart > ConnectTimeoutSec)
            { _host.Fail("joined", "no mesh in time"); Finish(); }
        }

        private void TickSetup(float now)
        {
            var boot = _boot.Pump(now);
            if (boot == F4HostBootstrapper.Status.Failed) { Finish(); return; }
            if (boot == F4HostBootstrapper.Status.Started) CoverageProbe.Hit("F8.floors.setup");
            if (WizardsPresent(3))
            {
                if (ScenarioGates.PollHub(_host, now, Finish) != Gate.Open) return;
                _host.Pass("slotted-ready", "3/3 wizards present");
                EnterPhase(Phase.GoFloor, now);
                return;
            }
            if (now - _phaseStart > SetupTimeoutSec + ConnectTimeoutSec)
            { _host.Fail("slotted-ready", "wizards missing"); Finish(); }
        }

        private void TickGoFloor(float now)
        {
            if (!_host.IsHostRole || SceneManager.GetActiveScene().name == EntryScene ||
                _floorRequested)
            { EnterPhase(Phase.AwaitFloor, now); return; }
            if (LoadingScreen.loading) return;
            if (_hubReady.Poll(_host, now - _phaseStart) != Gate.Open) return;
            _floorRequested = true;
            // The portal leads to the first floor of the run's order, which is shuffled and could be
            // the entry floor again. Lock it the way the game's own level-lock NPC does; guests get
            // the order from the host.
            GameController.NextLevelName = NextScene;
            Plugin.Log.LogInfo($"[AUTOTEST] host queuing {EntryScene}");
            GameController.LoadLevel(EntryScene);
            EnterPhase(Phase.AwaitFloor, now);
        }

        private void TickAwaitFloor(float now)
        {
            if (SceneManager.GetActiveScene().name == EntryScene && !LoadingScreen.loading &&
                WizardsPresent(3))
            {
                CoverageProbe.Hit("F8.floors.entry-entered");
                _host.Pass("entry-entered", EntryScene);
                EnterPhase(Phase.ExitRoom, now);
                return;
            }
            if (now - _phaseStart > FloorLoadTimeoutSec)
            {
                _host.Fail("entry-entered", $"never reached {EntryScene}");
                Finish();
            }
        }

        private void TickExitRoom(float now)
        {
            string scene = SceneManager.GetActiveScene().name;
            if (scene != EntryScene)
            {
                if (_portalSeenAt < 0f) _host.Fail("portal-found", $"{EntryScene} was left before its ExitPortal was seen here");
                else if (scene != NextScene) _host.Fail("next-entered", $"left {EntryScene} for {scene}, expected {NextScene}");
                else if (_host.IsHostRole && !_portalUsed) _host.Fail("portal-used", "the floor was left without the portal");
                else if (_startedHere) _host.Fail("portal-waits-for-host", "this guest's own game started the portal");
                else if (!_summaryChecked) _host.Fail("summary-clear", "the level summary was not seen here");
                else
                {
                    CoverageProbe.Hit("F8.floors.interact");
                    EnterPhase(Phase.Verify, now);
                    return;
                }
                Finish();
                return;
            }

            float limit = ExitTimeoutSec + (_host.IsHostRole ? 0f : GuestExtraSec);
            if (now - _phaseStart > limit)
            {
                string state = $"after {limit:F0}s, timeScale={Time.timeScale}, wizards at {Positions()}";
                if (_exitPos == Vector2.zero) _host.Fail("exit-room", $"no circle in {EntryScene} {state}");
                else if (!_called) _host.Fail("guardian-called", $"the circle at {_exitPos} was never set off here {state}");
                else if (_guardSeenAt < 0f) _host.Fail("guardian-seen", $"no enemy came {state}");
                else if (_portalSeenAt < 0f) _host.Fail("portal-found", $"no ExitPortal after the call {state}");
                else if (_host.IsHostRole && !_portalUsed) _host.Fail("portal-used", $"nobody got into the portal {state}");
                else _host.Fail("next-entered", $"still in {EntryScene} {state}");
                Finish();
                return;
            }
            if (LoadingScreen.loading) return;

            var circle = MiniBossActivationCircle.currentMiniBossActivationCircle;
            if (circle == null) return;
            _exitPos = circle.transform.position;
            var portal = SceneThings.One<ExitPortal>();

            if (_host.IsHostRole)
            {
                foreach (var p in GameController.playerScripts)
                    if (p != null && p.health != null) p.health.invulnerable = true;
                if (!_placed) PlaceParty();
            }

            if (!_called)
            {
                if (portal != null)
                {
                    _host.Fail("portal-found", "there is an ExitPortal before the guardian was called");
                    Finish();
                    return;
                }
                _called = SurvivalRoomSync.Called(circle);
                if (!_called)
                {
                    foreach (var pair in EnemyStateSync.SnapshotIds()) _before.Add(pair.Key);
                    return;
                }
                if (OwnSlot == UserSlot && !_menuTested)
                {
                    _host.Fail("circle-waits-for-host", "the guardian was called here while only the equipment menu was used");
                    Finish();
                    return;
                }
                var caller = (Player)AccessTools.Field(typeof(MiniBossActivationCircle), "player").GetValue(circle);
                int slot = caller != null ? caller.playerID : -1;
                if (_host.IsHostRole && slot != UserSlot) _host.Fail("guardian-called", $"by slot {slot}, expected {UserSlot}");
                else _host.Pass("guardian-called", $"the circle at {_exitPos} was set off, no portal yet");
            }

            if (_guardSeenAt < 0f)
            {
                foreach (var pair in EnemyStateSync.SnapshotIds())
                    if (Guards(pair)) { _guardSeenAt = now; break; }
                if (_guardSeenAt >= 0f)
                {
                    CoverageProbe.Hit("F8.floors.guardian");
                    _host.Pass("guardian-seen", "its wave is here");
                }
            }
            else if (_host.IsHostRole && portal == null && now - _guardSeenAt > FightShownSec && now >= _nextKill)
            {
                _nextKill = now + 0.5f;
                foreach (var pair in new List<KeyValuePair<int, Enemy>>(EnemyStateSync.SnapshotIds()))
                    if (Guards(pair) && pair.Value.gameObject.activeInHierarchy) pair.Value.health.TakeDamage(new AttackInfo { skillID = "FloorsTest", damage = 9999 });
            }

            if (portal == null) return;
            if (_portalSeenAt < 0f)
            {
                _portalSeenAt = now;
                CoverageProbe.Hit("F8.floors.portal-found");
                _host.Pass("portal-found", $"exit portal at {(Vector2)portal.transform.position}");
            }
            if (OwnSlot != 2 && !_promptChecked && now - _portalSeenAt > (UserMenuUntil + OthersMenuFrom) / 2f)
            {
                _promptChecked = true;
                bool shown = OwnPrompts.Shows(portal.GetComponentInChildren<NextLevelLoader>());
                if (shown) _host.Pass("exit-prompt", "shown to this player, with two of them in the portal");
                else _host.Fail("exit-prompt", $"not shown, wizards at {Positions()}");
            }
            if (OwnSlot == UserSlot) UserMenu(portal, now - _portalSeenAt);
            else OthersMenu(now - _portalSeenAt);
            WatchSummary(now);
            if (_host.IsHostRole) WatchPortal(portal, now);
        }

        private void UserMenu(ExitPortal portal, float age)
        {
            if (_menuStep == 0 && age > UserMenuFrom)
            {
                _menuStep = 1;
                GameUI.TogglePause();
            }
            else if (_menuStep == 1 && age > UserMenuUntil)
            {
                _menuStep = 2;
                bool started = (bool)AccessTools.Field(typeof(ExitPortal), "tpStarted").GetValue(portal);
                if (started) _host.Fail("portal-waits-for-host", "Interact under the pause menu started the portal on this screen only");
                else _host.Pass("portal-waits-for-host", "Interact under the pause menu did nothing");
                GameUI.TogglePause();
            }
        }

        // The host opens the game's Options, the other guest our settings, as a click does.
        private void OthersMenu(float age)
        {
            PauseMenuUI menu = GameUI.pauseMenu;
            if (_menuStep == 0 && age > OthersMenuFrom)
            {
                _menuStep = 1;
                GameUI.TogglePause();
            }
            else if (_menuStep == 1 && age > OthersChooseAt)
            {
                _menuStep = 2;
                menu.SelectOption(_host.IsHostRole ? 2 : 3);
                menu.OptionWasClicked();
            }
            else if (_menuStep == 2 && age > (OthersChooseAt + PortalUseAt) / 2f)
            {
                _menuStep = 3;
                bool open = _host.IsHostRole ? OptionsOpen : SettingsMenu.IsOpen;
                if (open && menu.paused) _host.Pass("menu-open", _host.IsHostRole ? "Options" : "Multiplayer Settings");
                else _host.Fail("menu-open", $"paused={menu.paused} options={OptionsOpen} settings={SettingsMenu.IsOpen}");
            }
        }

        private static bool OptionsOpen => PauseMenuSettingsPatch.GameOptions(GameUI.pauseMenu).gameObject.activeInHierarchy;

        private static bool SummaryOpen => GameController.levelSummary != null
            && (bool)AccessTools.Field(typeof(LevelSummary), "activated").GetValue(GameController.levelSummary);

        // Everybody: nothing lies over the summary, the world stands still, and a guest reads who goes on.
        private void WatchSummary(float now)
        {
            if (_summaryChecked || !SummaryOpen) return;
            if (_summaryAt < 0f) _summaryAt = now;
            if (now - _summaryAt < SummaryCheckSec) return;
            _summaryChecked = true;
            string prompt = LevelSummarySync.ContinueLabel().text;
            string state = $"paused={GameUI.pauseMenu.paused} options={OptionsOpen} settings={SettingsMenu.IsOpen} " +
                           $"timeScale={Time.timeScale} prompt='{prompt}'";
            bool clear = !GameUI.pauseMenu.paused && !OptionsOpen && !SettingsMenu.IsOpen && Time.timeScale == 0f;
            if (clear && (prompt == RunOverWait.WaitingText) != _host.IsHostRole) _host.Pass("summary-clear", state);
            else _host.Fail("summary-clear", state);
        }

        // Host: who used the portal, and the level summary that follows on this screen.
        private void WatchPortal(ExitPortal portal, float now)
        {
            if (!_portalUsed)
            {
                var loader = portal.GetComponentInChildren<NextLevelLoader>();
                if (loader == null || !(bool)AccessTools.Field(typeof(NextLevelLoader), "portalEntered").GetValue(loader)) return;
                _portalUsed = true;
                var user = (Player)AccessTools.Field(typeof(NextLevelLoader), "player").GetValue(loader);
                int slot = user != null ? user.playerID : -1;
                if (slot == UserSlot) _host.Pass("portal-used", $"by slot {slot}, over the relay");
                else _host.Fail("portal-used", $"by slot {slot}, expected {UserSlot}");
            }

            // It listens to the real devices only, which scripted input cannot press.
            if (SummaryOpen && now - _summaryAt > SummaryShownSec)
                AccessTools.Method(typeof(LevelSummary), "Deactivate").Invoke(GameController.levelSummary, null);
        }

        private bool Guards(KeyValuePair<int, Enemy> pair) =>
            !_before.Contains(pair.Key) && pair.Value != null && pair.Value.health != null &&
            pair.Value.health.CurrentHealthValue > 0;

        // Host: everybody to the lower end of the exit room. Guests follow the position stream.
        private void PlaceParty()
        {
            _placed = true;
            for (int i = 0; i < 3; i++)
            {
                var p = GameController.playerScripts[i];
                Vector2 spot = _exitPos + new Vector2(2f * (i == 0 ? -1 : i - 1), -3.5f);
                HostPlaces.Put(p, spot);
            }
            _host.Note("exit-room", $"party placed below the circle at {_exitPos}");
        }

        private static string Positions()
        {
            var parts = new List<string>();
            foreach (var p in GameController.playerScripts)
                if (p != null) parts.Add($"s{p.playerID}{(Vector2)p.transform.position}");
            return string.Join(" ", parts.ToArray());
        }

        private void TickVerify(float now)
        {
            string scene = SceneManager.GetActiveScene().name;
            if (scene == NextScene && WizardsPresent(3))
            {
                CoverageProbe.Hit("F8.floors.next-entered");
                _host.Pass("next-entered", $"full roster landed in {scene} through the portal");
                string map = $"{MapPieces.LastShown} wizards on the loading map";
                if (MapPieces.LastShown == 3) _host.Pass("map-pieces", map);
                else _host.Fail("map-pieces", map);
                EnterPhase(Phase.Report, now);
            }
            else if (now - _phaseStart > VerifyTimeoutSec)
            {
                _host.Fail("next-entered", $"no full roster in {NextScene} after the transition (scene={scene}, loading={LoadingScreen.loading})");
                Finish();
            }
        }

        // Guests tell the host that they landed (Confirm taps), so that it does not quit on them.
        private void TickReport(float now)
        {
            if (!_host.IsHostRole)
            {
                if (now - _phaseStart > ReportSec) Finish();
                return;
            }
            for (int s = 1; s <= 2; s++)
                if (NetManager.RemoteInputs[s].PressedButtons.Contains("Confirm")) _landed[s] = true;
            if (_landed[1] && _landed[2])
                _host.Pass("party-landed", "both guests are on the next floor");
            else if (now - _phaseStart > VerifyTimeoutSec)
                _host.Fail("party-landed", $"slot 1 {_landed[1]}, slot 2 {_landed[2]}");
            else return;
            Finish();
        }
    }
}
#endif

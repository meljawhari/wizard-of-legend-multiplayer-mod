#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // menus-title (2 instances): the title menu and the mod's windows by scripted buttons, on host and guest.
    //   TitleScreen   "press any button", down to Online, in and out of the panel
    //   panel         Multiplayer settings: a switch there and back; the host then chooses Host Game
    //   lobby         through its lines; the guest chooses Ready and takes it back; settings from there
    //   lost          the guest's connection goes while its settings are open: it is back in the lobby, or reads
    //                 why not and closes the message
    //   started       the host chooses Start Adventure while the guest's settings are open: both are in the hub and
    //                 no window is left
    // Not here: the join address is typed on a real keyboard, so the guest dials without it. Steam's lines need Steam.
    [Scenario("menus-title")]
    internal sealed class TitleMenusProof : IAutoTestScenario
    {
        private const float StepLimitSec = 150f, SpawnSec = 10f, LobbySec = 60f, BackSec = 100f;
        private const int OnlineAt = TitleScreenPatch.OnlineAt; // place in the title menu

        private enum Step { Title, Lobby, Lost, Open, Start, Hub, Done }

        private readonly IScenarioHost _host;
        private readonly F4HostBootstrapper _boot;
        private readonly MenuDriver _driver = new MenuDriver();
        private readonly MenuUse _menus;
        private readonly StageFile _own, _other;
        private Step _step = Step.Title;
        private float _start = -1f, _nextDial;
        private bool _told;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public TitleMenusProof(IScenarioHost host, int arg)
        {
            _host = host;
            _boot = new F4HostBootstrapper(host, "hub");
            _menus = new MenuUse(_driver);
            _own = new StageFile("menus-title-" + (IsHost ? "host" : "guest"));
            _other = new StageFile("menus-title-" + (IsHost ? "guest" : "host"));
            // Both, because the other one's may be left from the run before. Each is written anew every second.
            _own.Clear();
            try { _other.Clear(); }
            catch (System.IO.IOException) { } // being written, so it is not an old one
            DebugMarkers.Ensure(host.ScenarioName, IsHost ? "host" : "client");
            MenuDriver.Apply();
            InputCapture.SetScriptedProvider(_driver.Poll);
        }

        private bool IsHost => _host.IsHostRole;
        private static bool InLobby => LobbyScreen.Current == LobbyScreen.View.Lobby && NetManager.IsConnected;
        private bool OtherDid(Step step) => _other.Read().Contains(step + ";");

        public void Tick(float now)
        {
            DebugMarkers.StatusText = "step=" + _step;
            if (_step == Step.Done) return;
            if (_start < 0f)
            {
                if (!TitleScreenPatch.IsQuiet) return;
                Begin(Step.Title, now);
            }
            if (_progress != "") _own.Write(_progress + (int)now);
            if (_driver.Failure != "") { Fail(_driver.Failure); return; }
            if (now - _start > StepLimitSec) { Fail("not finished in time"); return; }
            if (_step == Step.Hub) { TickHub(now); return; }
            if (_step == Step.Lobby && !IsHost && NetManager.State == ConnectionState.Idle && now >= _nextDial)
            {
                _nextDial = now + 5f;
                NetManager.StartClient(Plugin.HostIP.Value);
            }
            if (_driver.Busy) return;
            if (!_told) // by step, so that the other screen knows how far this one is
            {
                _told = true;
                _progress += _step + ";";
                _host.Pass("window." + _step, Describe());
            }
            if (!OtherDid(_step)) return;
            if (_step == Step.Title && IsHost) _host.Pass("menu.TitleScreen", "host and guest");
            Begin(_step + 1, now);
        }

        private string _progress = "";

        private void Begin(Step step, float now)
        {
            _step = step;
            _start = now;
            _told = false;
            switch (step)
            {
                case Step.Title: _driver.Run(Title()); break;
                case Step.Lobby: _driver.Run(LobbyLines()); break;
                case Step.Lost: if (!IsHost) _driver.Run(LoseConnection()); break;
                case Step.Open: if (!IsHost) _driver.Run(OpenSettings()); break;
                case Step.Start: if (IsHost) _driver.Run(StartAdventure()); break;
            }
        }

        // -- What the player does ------------------------------------------------------------------------

        private static T Panel<T>(string field) => MenuDriver.Static<T>(typeof(TitleScreenPatch), field);
        private static bool PanelOpen => Panel<bool>("_netPanelActive");
        private static string PanelLine() => Panel<List<TitleScreenPatch.NetMenuItem>>("_items")[Panel<int>("_netIndex")].Label();
        private static string LobbyLine() => MenuDriver.Static<MenuEntry>(typeof(LobbyScreen), "_focus")?.Label() ?? "";

        private IEnumerator To(string label, Func<string> line) =>
            MenuDriver.Repeat($"line \"{label}\"", 12, () => _driver.Push(Vector2.down), () => line() == label);

        private IEnumerator Title()
        {
            var title = SceneThings.One<TitleScreen>();
            yield return 2f;
            yield return MenuDriver.Repeat("title menu after any button", 5, () => _driver.Tap("Confirm"),
                () => title.currentState != TitleScreen.TitleScreenState.Standby);
            yield return 1f;
            yield return IntoPanel(title);
            yield return To("Back", PanelLine);
            yield return _driver.Tap("Confirm");
            if (PanelOpen) throw new TimeoutException("Back does not close the panel");
            yield return 0.5f;
            yield return IntoPanel(title);
            yield return To(SettingsMenu.Title, PanelLine);
            yield return Settings(() => PanelOpen);
            if (!IsHost) yield break;
            yield return To("Host Game", PanelLine);
            yield return _driver.Tap("Confirm");
            yield return MenuDriver.Until("lobby after Host Game", 10f, () => LobbyScreen.Current == LobbyScreen.View.Lobby);
        }

        private IEnumerator IntoPanel(TitleScreen title)
        {
            yield return MenuDriver.Repeat("Online in the title menu", 10, () => _driver.Push(Vector2.down), () => title.currentMenuIndex == OnlineAt);
            yield return _driver.Tap("Confirm");
            yield return MenuDriver.Until("panel opens", 3f, () => PanelOpen);
        }

        // From the line that is chosen now, there and back.
        private IEnumerator Settings(Func<bool> behind)
        {
            yield return _driver.Tap("Confirm");
            yield return MenuDriver.Until("settings open", 3f, () => SettingsMenu.IsShown);
            yield return _menus.ChangeSetting();
            yield return _driver.Tap("Cancel");
            if (SettingsMenu.IsOpen || !behind()) throw new TimeoutException("Cancel in the settings does not lead back to the window before");
        }

        private IEnumerator LobbyLines()
        {
            yield return MenuDriver.Until("both in the lobby", LobbySec, () => InLobby && WolMultiplayer.Lobby.Players().Count == 2);
            yield return 1f;
            if (!IsHost)
            {
                PatchStopCheck.Even(_host);
                yield return To("Ready", LobbyLine);
                yield return _driver.Tap("Confirm");
                yield return MenuDriver.Until("ready", 3f, () => WolMultiplayer.Lobby.OwnReady);
                yield return 1f;
                yield return _driver.Tap("Confirm");
                yield return MenuDriver.Until("not ready any more", 3f, () => !WolMultiplayer.Lobby.OwnReady);
            }
            yield return To(SettingsMenu.Title, LobbyLine);
            yield return Settings(() => InLobby);
        }

        private IEnumerator OpenSettings()
        {
            yield return To(SettingsMenu.Title, LobbyLine);
            yield return _driver.Tap("Confirm");
            yield return MenuDriver.Until("settings open", 3f, () => SettingsMenu.IsShown);
        }

        private IEnumerator LoseConnection()
        {
            yield return OpenSettings();
            _host.Note("dropped", F4HardDrop.Execute());
            yield return MenuDriver.Until("connection lost", 60f, () => !NetManager.IsConnected);
            yield return 1f;
            if (SettingsMenu.IsOpen) yield return MenuDriver.Repeat("settings close", 3, () => _driver.Tap("Cancel"), () => !SettingsMenu.IsOpen);
            yield return MenuDriver.Until("back in the lobby, or a message", BackSec,
                () => InLobby || LobbyScreen.Current == LobbyScreen.View.Message);
            _host.Note("after-the-loss", Describe());
            if (InLobby) yield break;
            yield return _driver.Tap("Confirm");
            yield return MenuDriver.Until("message closes", 3f, () => !LobbyScreen.IsOpen);
            NetManager.StartClient(Plugin.HostIP.Value);
            yield return MenuDriver.Until("in the lobby again", 30f, () => InLobby);
        }

        private IEnumerator StartAdventure()
        {
            yield return MenuDriver.Until("guest in the lobby", LobbySec, () => InLobby && NetManager.PeerSlotCount == 1);
            yield return To("Start Adventure", LobbyLine);
            yield return _driver.Tap("Confirm");
        }

        // -- The end ---------------------------------------------------------------------------------------

        private void TickHub(float now)
        {
            if (IsHost && now - _start > SpawnSec && !_boot.PumpRejoin(now)) { _step = Step.Done; _host.Finish(); return; }
            if (SceneManager.GetActiveScene().name != ScenarioGates.HubScene || LoadingScreen.loading || now - _start < SpawnSec
                || GameController.playerScripts[0] == null || GameController.playerScripts[1] == null) return;
            string open = string.Join(" ", MenuUse.OpenNow().ToArray());
            if (open != "") { Fail("still open in the hub: " + open); return; }
            _host.Pass("window.closed-by-the-start", Describe());
            _step = Step.Done;
            _host.Finish();
        }

        private void Fail(string why)
        {
            _host.Fail("window." + _step, $"{why}; {Describe()}");
            _step = Step.Done;
            _host.Finish();
        }

        private static string Describe() =>
            $"scene={SceneManager.GetActiveScene().name} connected={NetManager.IsConnected} window={LobbyScreen.Current} " +
            $"\"{LobbyScreen.StatusText.Replace('\n', ' ')}\" settings={SettingsMenu.IsOpen}";
    }
}
#endif

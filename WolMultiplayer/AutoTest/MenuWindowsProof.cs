#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // menus-windows (2 instances): the mod's windows, with the simulated devices of MenuDevicesProof.
    //   wheel      one line for each notch; none while a text is typed
    //   keyboard   the on-screen keyboard by mouse: pointing does nothing, clicks type, OK keeps, Cancel leaves it as it was
    //   shapes     another resolution while the settings, the keyboard, the panel or the lobby is open: all of it is on the
    //              screen, the mouse hits what it points at
    //   guest      connecting, given up by controller, Cancel and mouse; then the message after nobody answered
    //   lobby      by mouse on both sides, up to the start of the game
    // menus-hub (2 instances): two menus at once.
    //   pause      our line of the pause menu and those after it by mouse, there and back
    //   talk       pause menu and settings over a talk: it neither goes on nor ends by what is pressed there
    //   lost       the connection goes with settings and pause menu open: only the window about it is left; Stop Trying
    //   language   the host changes it as in the Options, a guest has its settings open: both are in the lobby, and the
    //              host's windows have the new font and words
    internal sealed partial class MenuDevicesProof
    {
        private const byte NameSetting = 11, AddressSetting = 4;
        private const string NewLanguage = "Japanese", ThisPc = "127.0.0.1";
        private const int DeadPort = 9; // nobody listens there

        // 4:3 and very wide; the usual one last.
        private static readonly int[][] OtherShapes = { new[] { 1024, 768 }, new[] { 1720, 720 }, new[] { 1280, 720 } };

        // What the test changes and puts back, also when it breaks off.
        private readonly Dictionary<byte, string> _texts = new Dictionary<byte, string>();
        private int _width, _height, _port = -1;
        private ChaosLang? _language;

        private void PutBack()
        {
            foreach (var text in _texts) Settings.Set(text.Key, text.Value);
            if (_width > 0) Screen.SetResolution(_width, _height, false);
            Dial(false);
            if (_language != null) TextManager.SetLanguage(_language.Value);
        }

        private void SetText(byte id, string text)
        {
            if (!_texts.ContainsKey(id)) _texts[id] = Settings.GetString(id);
            Settings.Set(id, text);
        }

        // In a lane the port to dial is an option of the test, read at each attempt.
        private void Dial(bool nobody)
        {
            var port = Plugin.AutoTestConnectPort;
            if (nobody && _port < 0) { _port = port.Value; port.Value = DeadPort; }
            else if (!nobody && _port >= 0) { port.Value = _port; _port = -1; }
        }

        // -- Mouse ---------------------------------------------------------------------------------------

        private static IEnumerator PointAt(Vector2 at)
        {
            SimulatedMouse.MoveTo(at);
            yield return LookSec;
        }

        private static IEnumerator ClickOn(Component what)
        {
            yield return PointAt(SimulatedMouse.On(what));
            SimulatedMouse.Click();
            yield return LookSec;
        }

        // Away at once: the title menu's own lines take the focus from a pointer that only lies there.
        private static IEnumerator ClickAndLeave(Component what)
        {
            yield return PointAt(SimulatedMouse.On(what));
            SimulatedMouse.Click();
            SimulatedMouse.MoveAway();
            yield return LookSec;
        }

        private static Text LobbyText(string label) =>
            MenuDriver.Static<List<Text>>(typeof(LobbyScreen), "_lines")[LobbyEntries.FindIndex(entry => entry.Label() == label)];

        private static Text BackRow => RowText(Rows.Count - 1);

        // "" or by how much a window leaves the screen.
        private static string Outside(Type window)
        {
            var panel = MenuDriver.Static<GameObject>(window, "_panel");
            var canvas = panel.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var corners = new Vector3[4];
            ((RectTransform)panel.transform).GetWorldCorners(corners);
            Vector2 low = RectTransformUtility.WorldToScreenPoint(camera, corners[0]), high = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
            bool inside = low.x > -1f && low.y > -1f && high.x < Screen.width + 1f && high.y < Screen.height + 1f;
            return inside ? "" : $"{window.Name} from {low} to {high} on {Screen.width}x{Screen.height}";
        }

        // -- menus-windows -------------------------------------------------------------------------------

        private IEnumerator Windows()
        {
            _at = "windows";
            _width = Screen.width;
            _height = Screen.height;
            var title = SceneThings.One<TitleScreen>();
            yield return Awaken(title);
            yield return IntoPanel(title, DPad);
            yield return FromPanelToSettings();
            yield return WheelAndKeyboard();
            _at = "shapes";
            for (int i = 0; i < OtherShapes.Length; i++)
            {
                if (i > 0) yield return FromPanelToSettings();
                int[] shape = MenuDriver.ShapeThatFits(OtherShapes[i][0], OtherShapes[i][1]);
                yield return Shape(title, shape[0], shape[1]);
            }
            SimulatedMouse.MoveAway();
            if (!IsHost)
            {
                _at = "connecting";
                yield return Connecting(title);
            }
            _at = "lobby";
            yield return IsHost ? HostByMouse(title) : GuestByMouse();
            SimulatedMouse.MoveAway();
            _at = "hub";
            yield return Arrive();
        }

        private static IEnumerator Awaken(TitleScreen title)
        {
            yield return 2f;
            yield return MenuDriver.Repeat("title menu after any button", 5, () => Tap(DPad, "confirm"),
                () => title.currentState != TitleScreen.TitleScreenState.Standby);
            yield return 1f;
        }

        private IEnumerator FromPanelToSettings()
        {
            yield return To(DPad, SettingsMenu.Title, () => PanelLine() == SettingsMenu.Title);
            yield return Tap(DPad, "confirm");
            yield return MenuDriver.Until("settings open", 3f, () => SettingsMenu.IsShown);
            yield return LookSec;
        }

        private static Text Face(Func<ScreenKeys.Key, bool> wanted) =>
            MenuDriver.Static<Dictionary<ScreenKeys.Key, Text>>(typeof(OnScreenKeyboard), "_faces").First(face => wanted(face.Key), "the key on the keyboard").Value;
        private static Text Face(char letter) => Face(key => key.Kind == ScreenKeys.KeyKind.Letter && key.Letter == letter);
        private static Text Face(ScreenKeys.KeyKind kind) => Face(key => key.Kind == kind);

        private IEnumerator OpenKeyboard()
        {
            yield return To(DPad, "name", () => SettingsMenu.FocusedId == NameSetting);
            yield return Tap(DPad, "confirm");
            yield return MenuDriver.Until("on-screen keyboard", 3f, () => OnScreenKeyboard.IsOpen);
            yield return LookSec;
        }

        private IEnumerator WheelAndKeyboard()
        {
            for (int i = 0; i < 3; i++) yield return SimulatedMouse.Turn(-1f);
            int down = RowAt;
            yield return SimulatedMouse.Turn(1f);
            Check("wheel.settings", down == 3 && RowAt == 2 && LitRows() == 1, $"3 notches down to line {down}, one up to {RowAt}");

            SetText(NameSetting, "");
            yield return OpenKeyboard();
            int row = RowAt;
            yield return SimulatedMouse.Turn(-1f);
            Check("wheel.typing", RowAt == row && OnScreenKeyboard.IsOpen, "the line that is typed in stays");

            var focused = OnScreenKeyboard.Keys!.Focused;
            yield return PointAt(SimulatedMouse.On(Face('m')));
            Check("keyboard.mouse-points", OnScreenKeyboard.Keys!.Focused == focused, "the controller's key stays");
            SimulatedMouse.Click();
            yield return LookSec;
            yield return ClickOn(Face('a'));
            yield return ClickOn(Face(ScreenKeys.KeyKind.Page));
            yield return ClickOn(Face('X'));
            yield return ClickOn(Face(ScreenKeys.KeyKind.Delete));
            yield return ClickOn(Face('Z'));
            SimulatedMouse.Click(UnityEngine.EventSystems.PointerEventData.InputButton.Right);
            yield return LookSec;
            string typed = OnScreenKeyboard.Shown.TrimEnd('_', ' ');
            yield return ClickOn(RowText(0));
            Check("keyboard.mouse-beside", OnScreenKeyboard.IsOpen && RowAt == row, "a click on a line behind it does nothing");
            yield return ClickOn(Face(ScreenKeys.KeyKind.Ok));
            Check("keyboard.mouse-types", typed == "maZ" && Settings.GetString(NameSetting) == "maZ" && !OnScreenKeyboard.IsOpen && SettingsMenu.IsShown && RowAt == row,
                $"\"{typed}\", then line {RowAt}");

            yield return OpenKeyboard();
            yield return ClickOn(Face('q'));
            yield return ClickOn(Face(ScreenKeys.KeyKind.Cancel));
            Check("keyboard.mouse-cancels", Settings.GetString(NameSetting) == "maZ" && !OnScreenKeyboard.IsOpen && SettingsMenu.IsShown, Settings.GetString(NameSetting));
            SimulatedMouse.MoveAway();
        }

        // From the open settings; it ends in the panel.
        private IEnumerator Shape(TitleScreen title, int width, int height)
        {
            string name = $"shape.{width}x{height}";
            int row = RowAt;
            yield return Resize(width, height);
            string outside = Outside(typeof(SettingsMenu));
            Check(name + ".settings", outside == "" && SettingsMenu.IsShown && RowAt == row && LitRows() == 1, $"line {RowAt} {outside}");
            yield return PointAt(SimulatedMouse.On(BackRow));
            Check(name + ".settings-mouse", RowAt == Rows.Count - 1, $"line {RowAt}");
            SimulatedMouse.MoveAway();
            yield return OpenKeyboard();
            string misfits = OnScreenKeyboard.Misfits();
            Check(name + ".keyboard", misfits == "", misfits);
            yield return Tap(DPad, "cancel");
            yield return LookSec;
            yield return Tap(DPad, "cancel");
            yield return LookSec;

            // The panel stands where the title menu stood, line for line.
            var menu = title.transform.Find("TitleMenu");
            Vector2 first = SimulatedMouse.On(menu.Find("SinglePlayer")), step = SimulatedMouse.On(menu.Find("TwoPlayers")) - first;
            var lines = Panel<Text[]>("_itemTexts");
            float off = Enumerable.Range(0, lines.Length).Max(i => Vector2.Distance(SimulatedMouse.On(lines[i]), first + step * i));
            Check(name + ".panel", PanelOpen && off < 2f, $"lines up to {off:F1} pixels from their place, step {step.magnitude:F1}");
            var wrong = new List<string>();
            int pointed = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                if (!PanelItems[i].Selectable()) continue;
                foreach (float part in new[] { -0.4f, 0.4f })
                {
                    yield return PointAt(SimulatedMouse.On(lines[i]) + step * part);
                    pointed++;
                    if (PanelAt != i) wrong.Add($"{i}{(part < 0f ? " above" : " below")} leads to {PanelAt}");
                }
            }
            _host.None(name + ".panel-mouse", wrong.Count, pointed, "places lead to another line " + string.Join(", ", wrong.ToArray()));
            SimulatedMouse.MoveAway();
        }

        private static IEnumerator Resize(int width, int height)
        {
            Screen.SetResolution(width, height, false);
            yield return MenuDriver.Until($"window of {width}x{height}", 5f, () => Screen.width == width && Screen.height == height);
            yield return 1f;
        }

        // From the panel to the address on the on-screen keyboard, and dial.
        private IEnumerator DialNobody()
        {
            yield return To(DPad, "Join Game", () => PanelLine() == "Join Game");
            yield return Tap(DPad, "confirm");
            yield return MenuDriver.Until("keyboard for the address", 3f, () => OnScreenKeyboard.IsOpen);
            yield return Tap(DPad, "confirm");
            yield return MenuDriver.Until("window \"Connecting\"", 3f, () => LobbyScreen.Current == LobbyScreen.View.Connecting);
            yield return LookSec;
        }

        private IEnumerator Connecting(TitleScreen title)
        {
            SetText(AddressSetting, ThisPc);
            Dial(nobody: true);
            foreach (string by in new[] { "confirm", "cancel", "mouse" })
            {
                yield return DialNobody();
                Check($"connecting.{by}.opens-only", NetManager.State == ConnectionState.Connecting && LitLobby() == 1 && LobbyLine() == "Cancel" && !OnScreenKeyboard.IsOpen, LobbyLine());
                if (by == "mouse") yield return ClickAndLeave(LobbyText("Cancel"));
                else yield return Tap(DPad, by);
                yield return LookSec;
                Check($"connecting.{by}.gives-up", NetManager.State == ConnectionState.Idle && !LobbyScreen.IsOpen && !PanelOpen && title.currentMenuIndex == OnlineAt, "back in the title menu");
                yield return IntoPanel(title, DPad);
            }
            foreach (string by in new[] { "confirm", "mouse" })
            {
                yield return DialNobody();
                yield return MenuDriver.Until("message that nobody answered", 40f, () => LobbyScreen.Current == LobbyScreen.View.Message);
                yield return LookSec;
                Check($"message.{by}.shown", LitLobby() == 1 && LobbyLine() == "Back" && LobbyScreen.StatusText != "", LobbyScreen.StatusText);
                if (by == "mouse") yield return ClickAndLeave(LobbyText("Back"));
                else yield return Tap(DPad, by);
                yield return LookSec;
                Check($"message.{by}.closes", !LobbyScreen.IsOpen && !PanelOpen && title.currentMenuIndex == OnlineAt, "back in the title menu");
                yield return IntoPanel(title, DPad);
            }
            Dial(nobody: false);
        }

        private IEnumerator HostByMouse(TitleScreen title)
        {
            yield return ClickOn(PanelText("Host Game"));
            yield return MenuDriver.Until("lobby after Host Game", 10f, () => LobbyScreen.Current == LobbyScreen.View.Lobby);
            yield return LookSec;
            string line = LobbyLine();
            yield return ClickOn(LobbyText("Start Adventure"));
            Check("lobby.mouse-greyed", LobbyScreen.Current == LobbyScreen.View.Lobby && LobbyLine() == line, "alone, Start does nothing");
            yield return Resize(OtherShapes[0][0], OtherShapes[0][1]);
            string outside = Outside(typeof(LobbyScreen));
            Check("lobby.other-shape", outside == "" && LitLobby() == 1, outside);
            yield return SettingsByMouse();
            yield return Resize(_width, _height);
            yield return ClickAndLeave(LobbyText("Close Lobby"));
            Check("lobby.mouse-closes", NetManager.State == ConnectionState.Idle && !LobbyScreen.IsOpen && title.currentMenuIndex == OnlineAt, "back in the title menu");
            yield return IntoPanel(title, DPad);
            yield return ClickOn(PanelText("Host Game"));
            _hostFile.Write("open"); // the guest waits for this one
            yield return Everybody();
            yield return MenuDriver.Until("guest ready", 60f, () => Lobby.Players().All(player => player.Slot == 0 || player.Ready) && _turns[1].Read() == "looked");
            yield return ClickOn(LobbyText("Start Adventure"));
        }

        private IEnumerator GuestByMouse()
        {
            // The host closes its first lobby.
            yield return MenuDriver.Until("the lobby that stays", 120f, () => _hostFile.Read() == "open");
            _dials = true;
            yield return Everybody();
            _dials = false;
            yield return LookSec;
            yield return SettingsByMouse();
            yield return Tap(DPad, "down");
            string line = LobbyLine();
            yield return LookSec;
            Check("lobby.mouse-rests", line != SettingsMenu.Title && LobbyLine() == line, "the controller has the focus at " + line);
            yield return ClickOn(LobbyText("Ready"));
            Check("lobby.mouse-ready", Lobby.OwnReady && LitLobby() == 1, LobbyLine());
            _turns[1].Write("looked");
        }

        private IEnumerator SettingsByMouse()
        {
            yield return PointAt(SimulatedMouse.On(LobbyText(SettingsMenu.Title)));
            Check("lobby.mouse-hover", LobbyLine() == SettingsMenu.Title && LitLobby() == 1, LobbyLine());
            SimulatedMouse.Click();
            yield return LookSec;
            bool shown = SettingsMenu.IsShown;
            if (shown) yield return ClickOn(BackRow);
            Vector2 at = SimulatedMouse.On(LobbyText(SettingsMenu.Title));
            Check("lobby.mouse-settings", shown && !SettingsMenu.IsOpen && LobbyLine() == SettingsMenu.Title, "there and back at " + LobbyLine());
            yield return PointAt(at);
        }

        // -- menus-hub -----------------------------------------------------------------------------------

        private IEnumerator InTheHub()
        {
            _at = "lobby";
            var title = SceneThings.One<TitleScreen>();
            yield return Awaken(title);
            if (IsHost)
            {
                yield return IntoPanel(title, DPad);
                yield return Tap(DPad, "confirm");
                yield return Everybody();
                yield return LookSec;
                yield return To(DPad, "Start Adventure", () => LobbyLine() == "Start Adventure");
                yield return Tap(DPad, "confirm");
            }
            else
            {
                _dials = true;
                yield return Everybody();
                _dials = false;
            }
            _at = "hub";
            yield return Arrive();
            _at = "pause";
            yield return PauseByMouse();
            _at = "talk";
            // One after the other: with everybody in the pause menu the world stands still, and so does the talk.
            if (IsHost)
            {
                yield return MenuDriver.Until("the guest is out of its pause menu", 60f, () => _turns[1].Read() == "out of the menu");
                yield return Talk();
                _hostFile.Write("talked");
                yield return MenuDriver.Until("the guest has talked", 120f, () => _turns[1].Read() == "talked");
            }
            else
            {
                _turns[1].Write("out of the menu");
                yield return MenuDriver.Until("the host has talked", 180f, () => _hostFile.Read() == "talked");
                yield return Talk();
                _turns[1].Write("talked");
            }
            _at = "lost";
            if (IsHost)
            {
                yield return MenuDriver.Until("the guest's connection goes", 90f, () => !NetManager.IsConnected);
                yield return MenuDriver.Until("the guest is back", 150f, () => NetManager.IsConnected && AllHere);
            }
            else yield return Lost();
            _at = "language";
            yield return Language();
        }

        private static IEnumerator OpenPause(bool settings)
        {
            yield return Tap(SimulatedInput.Pad, "Start");
            yield return PauseIs(true);
            yield return LookSec;
            if (!settings) yield break;
            int at = Array.IndexOf(PauseMenuChoice.Entries(), "Multiplayer");
            yield return To(DPad, "Multiplayer", () => MenuDriver.Get<int>(GameUI.pauseMenu, "currentIndex") == at);
            yield return Tap(DPad, "confirm");
            yield return MenuDriver.Until("settings open", 3f, () => SettingsMenu.IsShown);
            yield return LookSec;
        }

        private IEnumerator PauseByMouse()
        {
            yield return OpenPause(settings: false);
            var lines = MenuDriver.Get<List<Text>>(GameUI.pauseMenu, "pauseMenuOptions");
            Func<int> at = () => MenuDriver.Get<int>(GameUI.pauseMenu, "currentIndex");
            int ours = Array.IndexOf(PauseMenuChoice.Entries(), "Multiplayer");
            // The game's own handlers carry the numbers of a menu without our line.
            var wrong = new List<string>();
            for (int i = lines.Count - 1; i >= 2; i--)
            {
                yield return PointAt(SimulatedMouse.On(lines[i]));
                if (at() != i || Lit(lines) != 1) wrong.Add($"line {i} leads to {at()}");
            }
            Check("pause.mouse-points", ours >= 2 && wrong.Count == 0, string.Join(", ", wrong.ToArray()));
            yield return PointAt(SimulatedMouse.On(lines[ours]));
            yield return Tap(DPad, "down");
            yield return LookSec;
            Check("pause.mouse-rests", at() == (ours + 1) % lines.Count, "the controller has the focus at " + at());
            yield return Tap(DPad, "up");
            SimulatedMouse.Click();
            yield return LookSec;
            bool shown = SettingsMenu.IsShown;
            if (shown) yield return ClickAndLeave(BackRow);
            Check("pause.mouse-settings", shown && !SettingsMenu.IsOpen && Paused && at() == ours, "there and back at " + at());
            SimulatedMouse.MoveAway();
            yield return Tap(DPad, "cancel");
            yield return PauseIs(false);
            yield return LookSec;
        }

        private static string Talking() => !GameUI.dialogManager.IsActive ? "nobody talks"
            : DialogManager.currentDialogID + " " + DialogManager.dialogDict[DialogManager.currentDialogID].CurrentIndex;
        private static string OpenWindows() => string.Join(" ", MenuUse.OpenNow().ToArray());

        // Whoever keeps the spell book talks first and then opens it. Here it need not stand beside the wizard.
        private IEnumerator Talk()
        {
            var own = Wizard(InputCapture.LocalSlot)!;
            MenuUse.PlaceMissing(own.transform.position);
            yield return 1f;
            var keeper = (Npc)MenuUse.Keeper("spells")!;
            float range = keeper.maxPlayerRange;
            keeper.maxPlayerRange = float.MaxValue;
            keeper.player = own;
            yield return MenuDriver.Repeat("a talk begins", 4, () => Tap(SimulatedInput.Pad, SimulatedInput.Pad.ButtonOf("Interact")), () => GameUI.dialogManager.IsActive);
            yield return 2f;
            string before = Talking();

            yield return OpenPause(settings: true);
            yield return To(DPad, "recorder", () => SettingsMenu.FocusedId == RecorderSetting);
            bool stood = false;
            for (int i = 0; i < 4; i++) // there and back, twice
            {
                yield return Tap(DPad, "confirm");
                yield return LookSec;
                stood |= PauseSync.WorldPaused;
            }
            Check("talk.world-runs", !stood, "while the menu is open, or no press could reach the talk");
            Check("talk.settings-over-it", Talking() == before && SettingsMenu.IsShown, $"{before} -> {Talking()}, open: {OpenWindows()}");
            yield return Tap(DPad, "cancel");
            yield return LookSec;
            Check("talk.settings-closed", Talking() == before && Paused && !SettingsMenu.IsOpen, $"{before} -> {Talking()}, open: {OpenWindows()}");
            yield return Tap(DPad, "cancel");
            yield return PauseIs(false);
            yield return LookSec;
            Check("talk.pause-cancelled", Talking() == before, $"{before} -> {Talking()}, open: {OpenWindows()}");
            if (GameUI.dialogManager.IsActive)
            {
                yield return OpenPause(settings: false);
                yield return Tap(DPad, "confirm");
                yield return PauseIs(false);
                yield return LookSec;
                Check("talk.resumed", Talking() == before, $"{before} -> {Talking()}, open: {OpenWindows()}");
            }

            // Now it hears the buttons again.
            yield return MenuDriver.Repeat("the talk goes on", 4, () => Tap(DPad, "confirm", 0.3f), () => Talking() != before);
            yield return LookSec;
            yield return MenuDriver.Repeat("everything closes", 8, () => Tap(DPad, "cancel", 0.3f), () => MenuUse.OpenNow().Count == 0);
            keeper.maxPlayerRange = range;
            yield return MenuDriver.Until("the wizard is free", 5f, () => !own.fsm.currentStateName.Contains("Paused"));
            yield return 1f;
        }

        private IEnumerator Lost()
        {
            yield return OpenPause(settings: true);
            Dial(nobody: true);
            _host.Note("dropped", F4HardDrop.Execute());
            yield return MenuDriver.Until("window \"Reconnecting\"", 60f, () => LobbyScreen.Current == LobbyScreen.View.Reconnecting && !LoadingScreen.loading);
            yield return 1f;
            Check("lost.one-window", OpenWindows() == "lobby" && LitLobby() == 1 && LobbyLine() == "Stop Trying" && Time.timeScale == 1f,
                $"open: {OpenWindows()}, time runs at {Time.timeScale}");
            yield return Tap(DPad, "confirm");
            yield return LookSec;
            var title = SceneThings.One<TitleScreen>();
            Check("lost.stop-trying", !ReconnectFlow.Active && NetManager.State == ConnectionState.Idle && !LobbyScreen.IsOpen && title.currentMenuIndex == OnlineAt, "back in the title menu");
            yield return 3f;
            Check("lost.stays-stopped", NetManager.State == ConnectionState.Idle && !LobbyScreen.IsOpen, "it does not dial again");
            Dial(nobody: false);
            _dials = true;
            yield return MenuDriver.Until("in the game again", 90f, () => NetManager.IsConnected && SceneManager.GetActiveScene().name == ScenarioGates.HubScene && AllHere);
            _dials = false;
            yield return 3f;
        }

        private IEnumerator Language()
        {
            if (!IsHost)
            {
                yield return OpenPause(settings: true);
                _turns[1].Write("reads");
                yield return MenuDriver.Until("in the lobby with the host", 60f, () => InLobby);
                yield return 2f;
                Check("language.guest-one-window", OpenWindows() == "lobby" && LitLobby() == 1, "open: " + OpenWindows());
                yield return MenuDriver.Until("the host has looked", 60f, () => _hostFile.Read() == "looked");
                yield break;
            }
            yield return MenuDriver.Until("the guest has its settings open", 60f, () => _turns[1].Read() == "reads");
            yield return LookSec;
            // What the game's Options do once the player has said yes.
            _language = TextManager.currentLanguage;
            var language = (ChaosLang)Enum.Parse(typeof(ChaosLang), NewLanguage);
            TextManager.SetLanguage(language);
            GameUI.dialogManager.InitDialogDicts(language);
            GameController.LoadLevel("TitleScreen");
            yield return MenuDriver.Until("in the lobby with the guest", 60f, () => InLobby);
            yield return 2f;
            var font = GameController.optionsMenu.transform.Find("BackText").GetComponent<Text>();
            Check("language.lobby", LobbyText(SettingsMenu.Title).font == font.font && LitLobby() == 1, $"{LobbyText(SettingsMenu.Title).font.name}, the game has {font.font.name}");
            yield return To(DPad, SettingsMenu.Title, () => LobbyLine() == SettingsMenu.Title);
            yield return Tap(DPad, "confirm");
            yield return MenuDriver.Until("settings open", 3f, () => SettingsMenu.IsShown);
            yield return LookSec;
            Check("language.settings", BackRow.text == font.text && RowText(0).font == font.font, $"\"{BackRow.text}\", the game says \"{font.text}\"");
            yield return Tap(DPad, "cancel");
            var line = Panel<Text[]>("_itemTexts")[0];
            var game = SceneThings.One<TitleScreen>().transform.Find("TitleMenu/SinglePlayer").GetComponent<Text>();
            Check("language.panel", line.font == game.font, $"{line.font.name}, the title menu has {game.font.name}");
            _hostFile.Write("looked");
            yield return 3f;
        }
    }
}
#endif

#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // menus-devices (2 to 4 instances), menus-devices-versus: the mod's screens with a controller (D-pad and stick),
    // a keyboard and a mouse (SimulatedInput), on host and guest alike.
    //   title    panel and settings with each device: every line is reached and lit alone, a press acts in one window
    //            only, Cancel goes back one step, a held direction repeats on numbers and nowhere else, a slanted stick
    //            changes nothing. The mouse: hovering, resting, clicking, clicking beside
    //   lobby    the same; the line under the focus goes grey when the only guest leaves
    //   hub      one after the other: every device moves the own wizard and only that, on all screens; the button pictures
    //            follow, unless the game's option locks them; presses in the pause menu, or that close it or the ping wheel, make no wizard cast; the
    //            controller is unplugged and plugged in again
    // A failed check is written down and the run goes on; a step that cannot be done ends it.
    // menus-windows, menus-hub: see MenuWindowsProof.cs. menus-invite: see MenuInviteProof.cs. menus-invited: see MenuInvitedProof.cs. menus-lines: see TitleLinesProof.cs. menus-steam-start: see MenuSteamStartProof.cs.
    [Scenario("menus-devices", 0)]
    [Scenario("menus-devices-versus", 1)]
    [Scenario("menus-windows", 2)]
    [Scenario("menus-hub", 3)]
    [Scenario("menus-invite", 4)]
    [Scenario("menus-invited", 5)]
    [Scenario("menus-lines", 6)]
    [Scenario("menus-steam-start", 7)]
    internal sealed partial class MenuDevicesProof : IAutoTestScenario
    {
        private const float LimitSec = 780f, TapSec = 0.08f, GapSec = 0.14f, LookSec = 0.4f;
        private const float WalkSec = 0.5f, WalksAtLeast = 1f, StandsWithin = 0.6f, SamePlace = 1.5f; // units
        private const int OnlineAt = TitleScreenPatch.OnlineAt; // place in the title menu
        private const byte RecorderSetting = 7;   // a switch
        private static readonly string[] Quiet = { "Idle", "Run", "Paused" };
        private static readonly string[] Verbs = { "confirm", "cancel", "up", "right", "down", "left" };
        private static readonly Vector2[] Pushes = { Vector2.zero, Vector2.zero, Vector2.up, Vector2.right, Vector2.down, Vector2.left };

        // One way to use a menu.
        private sealed class Way
        {
            public readonly string Name;
            public readonly SimulatedInput.Device Device;
            private readonly string[] _buttons; // as Verbs; "" = the stick

            public Way(string name, SimulatedInput.Device device, params string[] buttons)
            {
                Name = name;
                Device = device;
                _buttons = buttons;
            }

            public bool Gamepad => Device == SimulatedInput.Pad;

            public void Set(string verb, bool down)
            {
                int at = Array.IndexOf(Verbs, verb);
                if (_buttons[at] != "") Device.Set(_buttons[at], down);
                else Device.Push(down ? Pushes[at] : Vector2.zero);
            }
        }

        private static readonly Way DPad = new Way("dpad", SimulatedInput.Pad, "A", "B", "Up", "Right", "Down", "Left");
        private static readonly Way Stick = new Way("stick", SimulatedInput.Pad, "A", "B", "", "", "", "");
        private static readonly Way Arrows = new Way("keyboard", SimulatedInput.Keys, "Space", "Escape", "UpArrow", "RightArrow", "DownArrow", "LeftArrow");
        private static readonly Way[] Ways = { DPad, Stick, Arrows };

        private readonly IScenarioHost _host;
        private readonly bool _versus;
        private readonly int _part;
        private readonly int _players = Plugin.AutoTestExpectedClients.Value + 1;
        private readonly MenuDriver _driver = new MenuDriver();
        private readonly StageFile _hostFile = new StageFile("menus-devices-host");
        private readonly StageFile[] _turns = new StageFile[NetManager.MaxSlots];
        private readonly HashSet<string> _states = new HashSet<string>(); // of the wizard whose turn it is, while it is in menus
        private bool _done, _dials, _inMenus;
        private int _turn = -1;
        private float _start = -1f, _nextDial;
        private string _at = "start";

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public MenuDevicesProof(IScenarioHost host, int arg)
        {
            _host = host;
            _versus = arg == 1;
            _part = arg;
            for (int slot = 0; slot < _turns.Length; slot++) _turns[slot] = new StageFile("menus-devices-turn-" + slot);
            if (IsHost)
            {
                _hostFile.Clear();
                foreach (var file in _turns) file.Clear();
            }
            DebugMarkers.Ensure(host.ScenarioName, IsHost ? "host" : "client");
        }

        private bool IsHost => _host.IsHostRole;
        private static bool InLobby => LobbyScreen.Current == LobbyScreen.View.Lobby && NetManager.IsConnected;
        private static Player? Wizard(int slot) =>
            GameController.playerScripts != null && slot >= 0 && slot < GameController.playerScripts.Length ? GameController.playerScripts[slot] : null;
        private static Vector2 PlaceOf(int slot) => Wizard(slot)!.transform.position;

        public void Tick(float now)
        {
            if (_done) return;
            DebugMarkers.StatusText = _at;
            if (_start < 0f)
            {
                if (!TitleScreenPatch.IsQuiet || !Rewired.ReInput.isReady) return;
                _start = now;
                SimulatedInput.Start();
                _host.Note("devices", $"controller: {SimulatedInput.Pad.Buttons}; keyboard: {SimulatedInput.Keys.Buttons}");
                _driver.Run(_part == 2 ? Windows() : _part == 3 ? InTheHub() : _part == 4 ? Inviting() : _part == 5 ? Invited() : _part == 6 ? TitleLines() : _part == 7 ? SteamStartWindow() : Everything());
            }
            _steam?.RunCallbacks();
            _driver.Poll(); // only the clock of the script here: nothing reads what it returns
            SimulatedInput.Tick();
            if (_dials && NetManager.State == ConnectionState.Idle && now >= _nextDial)
            {
                _nextDial = now + 5f;
                NetManager.StartClient(Plugin.HostIP.Value);
            }
            var watched = _inMenus ? Wizard(_turn) : null;
            if (watched != null && watched.fsm != null) _states.Add(watched.fsm.currentStateName);

            string why = _driver.Failure != "" ? _driver.Failure : now - _start > LimitSec ? "not finished in time" : "";
            if (why != "") _host.Fail("devices." + _at, $"{why}; {Describe()}");
            else if (_driver.Busy) return;
            _done = true;
            PutBack();
            SimulatedInput.Pad.LetGo();
            SimulatedInput.Keys.LetGo();
            _host.Finish();
        }

        private void Check(string name, bool good, string detail)
        {
            if (good) _host.Pass(name, detail);
            else _host.Fail(name, detail + "; " + Describe());
        }

        private static string Describe() =>
            $"scene={SceneManager.GetActiveScene().name} state={NetManager.State} slot={NetManager.OwnSlot} window={LobbyScreen.Current} " +
            $"panel={(TitleScreenPatch.IsOpen && PanelOpen ? PanelLine() : "-")} settings={SettingsMenu.IsOpen}/{SettingsMenu.FocusedId}";

        private IEnumerator Everything()
        {
            _at = "title";
            yield return Title();
            _at = "lobby";
            yield return IsHost ? HostLobby() : GuestLobby();
            _at = "hub";
            yield return Hub();
        }

        // -- Presses ---------------------------------------------------------------------------------------

        private static IEnumerator Tap(Way way, string verb, float sec = TapSec)
        {
            way.Set(verb, true);
            yield return sec;
            way.Set(verb, false);
            yield return GapSec;
        }

        private static IEnumerator Tap(SimulatedInput.Device device, string button)
        {
            device.Set(button, true);
            yield return TapSec;
            device.Set(button, false);
            yield return GapSec;
        }

        private static IEnumerator To(Way way, string what, Func<bool> there) =>
            MenuDriver.Repeat($"\"{what}\" by {way.Name}", 45, () => Tap(way, "down"), there);

        // -- Reading the windows ---------------------------------------------------------------------------

        private static T Panel<T>(string field) => MenuDriver.Static<T>(typeof(TitleScreenPatch), field);
        private static bool PanelOpen => Panel<bool>("_netPanelActive");
        private static List<TitleScreenPatch.NetMenuItem> PanelItems => Panel<List<TitleScreenPatch.NetMenuItem>>("_items");
        private static int PanelAt => Panel<int>("_netIndex");
        private static string PanelLine() => PanelItems[PanelAt].Label();
        private static Text PanelText(string label) => Panel<Text[]>("_itemTexts")[PanelItems.FindIndex(item => item.Label() == label)];

        private static IList Rows => MenuDriver.Static<IList>(typeof(SettingsMenu), "_rows");
        private static int RowAt => MenuDriver.Static<int>(typeof(SettingsMenu), "_focus");
        private static Text RowText(int at) => MenuDriver.Get<Text>(Rows[at], "Label");
        private static SettingDef? RowDef(int at) => (SettingDef?)AccessTools.Field(Rows[at].GetType(), "Def").GetValue(Rows[at]);
        private static int RowOf(byte id) => Enumerable.Range(0, Rows.Count).First(at => RowDef(at)?.Id == id, "the row of setting " + id);

        private static List<MenuEntry> LobbyEntries => MenuDriver.Static<List<MenuEntry>>(typeof(LobbyScreen), "_entries");
        private static int LobbyAt => LobbyEntries.IndexOf(MenuDriver.Static<MenuEntry>(typeof(LobbyScreen), "_focus"));
        private static string LobbyLine() => LobbyAt >= 0 ? LobbyEntries[LobbyAt].Label() : "";

        private static int Lit(IEnumerable<Text> lines) => lines.Count(line => line.gameObject.activeInHierarchy && line.color == Globals.uiSelectedColor);
        private static int LitPanel() => Lit(Panel<Text[]>("_itemTexts"));
        private static int LitRows() => Lit(Enumerable.Range(0, Rows.Count).Select(at => RowText(at)));
        private static int LitLobby() => Lit(MenuDriver.Static<List<Text>>(typeof(LobbyScreen), "_lines"));

        private static string[] Values() => Settings.All.Select(def => def.Key + "=" +
            (def.Kind == SettingKind.Text || def.Kind == SettingKind.Secret ? Settings.GetString(def.Id).GetHashCode() : Settings.Effective(def.Id))).ToArray();
        private static string ChangedSince(string[] before) => string.Join(" ", Values().Except(before).ToArray());

        // Down through every line and once around, then one up. Exactly one line is lit all the time.
        private IEnumerator WalkAll(string name, Way way, int lines, Func<int> at, Func<int> lit)
        {
            var seen = new List<int>();
            int dark = 0, start = at();
            for (int i = 0; i < lines; i++)
            {
                yield return Tap(way, "down");
                seen.Add(at());
                if (lit() != 1) dark++;
            }
            int before = lines > 1 ? seen[lines - 2] : start;
            yield return Tap(way, "up");
            Check(name + ".every-line", seen.Distinct().Count() == lines && seen[lines - 1] == start && at() == before && dark == 0,
                $"{lines} lines from {start}: {string.Join(" ", seen.ConvertAll(line => line.ToString()).ToArray())}, up to {at()}; {dark} times not one lit line");
        }

        // -- Title screen ----------------------------------------------------------------------------------

        private IEnumerator Title()
        {
            var title = SceneThings.One<TitleScreen>();
            var before = Values();
            yield return 2f;
            yield return MenuDriver.Repeat("title menu after any button", 5, () => Tap(DPad, "confirm"),
                () => title.currentState != TitleScreen.TitleScreenState.Standby);
            yield return 1f;
            Vector2 aRow = Vector2.zero;
            foreach (var way in Ways)
            {
                yield return IntoPanel(title, way);
                yield return WalkAll($"panel.{way.Name}", way, PanelItems.Count(item => item.Selectable()), () => PanelAt, LitPanel);
                yield return To(way, SettingsMenu.Title, () => PanelLine() == SettingsMenu.Title);
                yield return OpenSettings(way);
                aRow = SimulatedMouse.On(RowText(4));
                yield return WalkAll($"settings.{way.Name}", way, SettingsMenu.RowCount, () => RowAt, LitRows);
                yield return HoldOnNumber(way);
                if (way == Stick) yield return Slanted();
                yield return Tap(way, "cancel");
                yield return LookSec;
                Check($"settings.{way.Name}.one-step-back", !SettingsMenu.IsOpen && PanelOpen && LitPanel() == 1, "back in the panel");
                yield return Tap(way, "cancel");
                yield return LookSec;
                Check($"panel.{way.Name}.one-step-back", !PanelOpen && title.currentState == TitleScreen.TitleScreenState.Menu && title.currentMenuIndex == OnlineAt,
                    $"title menu at {title.currentMenuIndex}");
            }
            yield return Mouse(title, aRow);
            Check("settings.as-before", ChangedSince(before) == "", "changed: " + ChangedSince(before));
        }

        private IEnumerator IntoPanel(TitleScreen title, Way way)
        {
            yield return To(way, "Online", () => title.currentMenuIndex == OnlineAt);
            yield return Tap(way, "confirm");
            yield return MenuDriver.Until("panel opens", 3f, () => PanelOpen);
            yield return LookSec;
            Check($"panel.{way.Name}.opens-only", NetManager.State == ConnectionState.Idle && PanelAt == 0 && !SettingsMenu.IsOpen, "the press did nothing in the panel");
        }

        // With Left or Right held all the while, whichever could change the number on the first line: neither that nor the press
        // may do anything in the new window.
        private IEnumerator OpenSettings(Way way)
        {
            var before = Values();
            var first = Settings.All.First(def => def.Owner == SettingOwner.Host, "a setting of the host's");
            string held = Value(first) > first.Min ? "left" : "right";
            way.Set(held, true);
            yield return LookSec;
            yield return Tap(way, "confirm");
            yield return 0.8f;
            way.Set(held, false);
            yield return GapSec;
            if (!SettingsMenu.IsShown) throw new TimeoutException("the settings do not open by " + way.Name);
            Check($"settings.{way.Name}.opens-only", RowAt == 0 && ChangedSince(before) == "", $"{held} held, line {RowAt}, changed: {ChangedSince(before)}");
        }

        // A number with room to go up.
        private static SettingDef Number() => Settings.All.First(def => IsNumber(def)
            && (def.Max - def.Min) / def.Step >= 10f && SettingsMenu.LockReason(def) == null, "a setting with a number");

        private static bool IsNumber(SettingDef? def) => def != null && (def.Kind == SettingKind.Int || def.Kind == SettingKind.Float);

        private static float Value(SettingDef def) => def.Kind == SettingKind.Int ? Settings.GetInt(def.Id) : Settings.GetFloat(def.Id);

        private IEnumerator HoldOnNumber(Way way)
        {
            var def = Number();
            float old = Value(def);
            yield return To(way, def.Key, () => SettingsMenu.FocusedId == def.Id);
            Settings.Set(def.Id, def.Min);
            way.Set("right", true);
            yield return 1.2f;
            float steps = (Value(def) - def.Min) / def.Step;
            Check($"settings.{way.Name}.held", steps >= 4f, $"{def.Key} went {steps:F0} steps up in 1.2 s");
            if (way != Stick) // which cannot be pushed two ways at once
            {
                yield return Tap(way, "down");
                var before = Values();
                // On to another number that can still go up. Only numbers repeat, so on any other line this would show nothing.
                yield return To(way, "another number", () => IsNumber(RowDef(RowAt)) && RowAt != RowOf(def.Id) && Value(RowDef(RowAt)!) < RowDef(RowAt)!.Max);
                var other = RowDef(RowAt)!;
                float was = Value(other);
                yield return 0.8f;
                Check($"settings.{way.Name}.held-not-carried", ChangedSince(before) == "", $"from {def.Key} to {other.Key}, changed: {ChangedSince(before)}");
                Settings.Set(other.Id, was);
            }
            way.Set("right", false);
            yield return GapSec;
            Settings.Set(def.Id, old);
        }

        private IEnumerator Slanted()
        {
            var before = Values();
            var lines = new HashSet<int>();
            for (int i = 0; i < SettingsMenu.RowCount; i++)
            {
                SimulatedInput.Pad.Push(new Vector2(0.8f, -0.8f));
                yield return TapSec;
                SimulatedInput.Pad.Push(Vector2.zero);
                yield return GapSec;
                if (RowDef(RowAt) != null) lines.Add(RowAt); // an option that a push to the side could change
            }
            Check("settings.stick.slanted", ChangedSince(before) == "" && lines.Count > 1, $"over {lines.Count} options, changed: {ChangedSince(before)}");
        }

        private IEnumerator Mouse(TitleScreen title, Vector2 aRow)
        {
            yield return IntoPanel(title, DPad);
            SimulatedMouse.MoveTo(SimulatedMouse.On(PanelText(SettingsMenu.Title)));
            yield return LookSec;
            Check("mouse.hover", PanelLine() == SettingsMenu.Title && LitPanel() == 1, PanelLine());
            SimulatedMouse.Click(PointerEventData.InputButton.Right);
            yield return LookSec;
            Check("mouse.right-click", !SettingsMenu.IsOpen, "does nothing");
            yield return Tap(DPad, "down");
            string line = PanelLine();
            yield return LookSec;
            Check("mouse.rests", line != SettingsMenu.Title && PanelLine() == line, "the controller has the focus at " + line);
            SimulatedMouse.MoveTo(new Vector2(4f, 4f));
            yield return LookSec;
            SimulatedMouse.Click();
            yield return LookSec;
            Check("mouse.click-beside", PanelOpen && PanelLine() == line && LitPanel() == 1, PanelLine());

            // The window opens under a pointer that rests.
            SimulatedMouse.MoveTo(aRow);
            yield return LookSec;
            yield return To(DPad, SettingsMenu.Title, () => PanelLine() == SettingsMenu.Title);
            yield return Tap(DPad, "confirm");
            yield return LookSec;
            Check("mouse.rests-under-new-window", SettingsMenu.IsShown && RowAt == 0, $"line {RowAt}");
            yield return Tap(Arrows, "down");
            Check("mouse.rests-beside-keyboard", RowAt == 1, $"line {RowAt}");
            SimulatedMouse.MoveTo(aRow + new Vector2(3f, 0f));
            yield return LookSec;
            Check("mouse.moves-on-line", RowAt == 4 && LitRows() == 1, $"line {RowAt}");

            yield return To(DPad, "recorder", () => SettingsMenu.FocusedId == RecorderSetting);
            bool on = Settings.GetBool(RecorderSetting);
            SimulatedMouse.MoveTo(SimulatedMouse.On(RowText(RowOf(RecorderSetting))));
            yield return LookSec;
            SimulatedMouse.Click();
            bool once = Settings.GetBool(RecorderSetting);
            yield return LookSec;
            SimulatedMouse.Click();
            Check("mouse.switch", once != on && Settings.GetBool(RecorderSetting) == on, "there and back");

            var number = Number();
            float old = Value(number);
            yield return To(DPad, number.Key, () => SettingsMenu.FocusedId == number.Id);
            Settings.Set(number.Id, number.Min);
            var value = MenuDriver.Get<Text>(Rows[RowOf(number.Id)], "Value");
            SimulatedMouse.MoveTo(SimulatedMouse.On(value, 0.5f));
            yield return LookSec;
            SimulatedMouse.Click();
            float up = Value(number);
            SimulatedMouse.MoveTo(SimulatedMouse.On(value, -0.5f));
            yield return LookSec;
            SimulatedMouse.Click();
            Check("mouse.arrows", up > number.Min && Value(number) == number.Min, $"{number.Key}: {number.Min} -> {up} -> {Value(number)}");
            Settings.Set(number.Id, old);

            SimulatedMouse.MoveTo(SimulatedMouse.On(RowText(Rows.Count - 1)));
            yield return LookSec;
            SimulatedMouse.Click();
            yield return LookSec;
            Check("mouse.settings-back", !SettingsMenu.IsOpen && PanelOpen, "one step back");
            if (SettingsMenu.IsOpen) yield return Tap(DPad, "cancel");
            SimulatedMouse.MoveTo(SimulatedMouse.On(PanelText("Back")));
            yield return LookSec;
            SimulatedMouse.Click();
            yield return LookSec;
            Check("mouse.panel-back", !PanelOpen, "back in the title menu");
            SimulatedMouse.MoveAway();
            if (PanelOpen) yield return Tap(DPad, "cancel");
            yield return LookSec;
        }

        // -- Lobby -----------------------------------------------------------------------------------------

        private static int EnabledLines => LobbyEntries.Count(entry => entry.Enabled());
        private IEnumerator Everybody() => MenuDriver.Until("everybody in the lobby", 180f, () => InLobby && Lobby.Players().Count == _players);

        private IEnumerator HostLobby()
        {
            yield return IntoPanel(SceneThings.One<TitleScreen>(), DPad);
            yield return Tap(DPad, "confirm");
            yield return MenuDriver.Until("lobby after Host Game", 10f, () => LobbyScreen.Current == LobbyScreen.View.Lobby);
            yield return Everybody();
            yield return 1f;
            foreach (var way in Ways) yield return WalkAll($"lobby.{way.Name}", way, EnabledLines, () => LobbyAt, LitLobby);
            yield return To(Stick, "Start Adventure", () => LobbyLine() == "Start Adventure");
            _hostFile.Write("looks at the start");
            if (_players == 2)
            {
                yield return MenuDriver.Until("the guest leaves", 90f, () => !NetManager.IsConnected);
                yield return LookSec;
                Check("lobby.focus-after-leave", LitLobby() == 1 && LobbyAt >= 0 && LobbyEntries[LobbyAt].Enabled(), "now at " + LobbyLine());
                yield return Everybody();
            }
            yield return MenuDriver.Until("all guests ready", 120f, () => Lobby.Players().Count == _players && Lobby.Players().All(player => player.Slot == 0 || player.Ready));
            // Starting takes "ready" back, so the guests look at theirs first.
            yield return MenuDriver.Until("all guests looked", 20f, () => Enumerable.Range(1, _players - 1).All(slot => _turns[slot].Read() == "looked"));
            yield return LookSec;
            string start = _versus ? "Start Versus" : "Start Adventure";
            yield return To(Arrows, start, () => LobbyLine() == start);
            yield return Tap(DPad, "confirm");
        }

        private IEnumerator GuestLobby()
        {
            _dials = true;
            yield return Everybody();
            _dials = false;
            yield return 1f;
            foreach (var way in Ways)
            {
                yield return WalkAll($"lobby.{way.Name}", way, EnabledLines, () => LobbyAt, LitLobby);
                yield return To(way, SettingsMenu.Title, () => LobbyLine() == SettingsMenu.Title);
                yield return Tap(way, "confirm");
                yield return LookSec;
                bool shown = SettingsMenu.IsShown;
                yield return Tap(way, "cancel");
                yield return LookSec;
                Check($"lobby.{way.Name}.settings", shown && !SettingsMenu.IsOpen && InLobby && LobbyLine() == SettingsMenu.Title && LitLobby() == 1, "there and back at " + LobbyLine());
                yield return Tap(way, "cancel");
                yield return LookSec;
                Check($"lobby.{way.Name}.cancel-asks", InLobby && LobbyLine() == "Leave", "the first Cancel only goes to " + LobbyLine());
            }
            if (_players == 2)
            {
                yield return MenuDriver.Until("the host looks at the start", 60f, () => _hostFile.Read() != "");
                yield return Tap(Arrows, "cancel");
                yield return MenuDriver.Until("left", 10f, () => NetManager.State == ConnectionState.Idle);
                yield return 1f;
                Check("lobby.left", !LobbyScreen.IsOpen && !PanelOpen, "at the title menu");
                _dials = true;
                yield return Everybody();
                _dials = false;
                yield return LookSec;
            }
            yield return To(Stick, "Ready", () => LobbyLine() == "Ready");
            int changes = 0;
            bool ready = Lobby.OwnReady;
            Stick.Set("confirm", true);
            for (float end = Time.unscaledTime + 1f; Time.unscaledTime < end;)
            {
                yield return null;
                if (Time.unscaledTime > end - 0.5f) Stick.Set("confirm", false);
                if (Lobby.OwnReady != ready) changes++;
                ready = Lobby.OwnReady;
            }
            Check("lobby.confirm-once", ready && changes == 1 && InLobby, $"one long press changed it {changes} times, ready={ready}");
            _turns[NetManager.OwnSlot].Write("looked");
        }

        // -- Hub -------------------------------------------------------------------------------------------

        private bool AllHere => !LoadingScreen.loading && Enumerable.Range(0, _players).All(slot => Wizard(slot) != null);

        private IEnumerator Arrive()
        {
            string scene = _versus ? "PvP" : ScenarioGates.HubScene;
            yield return MenuDriver.Until("the room of the wizards", 120f, () => SceneManager.GetActiveScene().name == scene && !LoadingScreen.loading);
            if (IsHost)
            {
                yield return 10f; // the guests load
                yield return MenuDriver.Repeat("the host's wizard after Confirm", 8, () => Tap(DPad, "confirm", 0.3f), () => Wizard(0) != null);
            }
            yield return MenuDriver.Until("all wizards", 60f, () => AllHere);
            yield return 4f;
            int own = InputCapture.LocalSlot, number = Wizard(own)!.inputDevice.playerID;
            Check("hub.own-device", number == own, $"it has number {number}, the wizard {own}");
            // The menus that the title screen could leave open: that they are found open, the menu sweeps show.
            string left = string.Join(" ", MenuUse.OpenNow().ToArray());
            Check("hub.no-window-left", left == "", left);
        }

        private IEnumerator Hub()
        {
            yield return Arrive();
            for (int slot = 0; slot < _players; slot++)
            {
                _turn = slot;
                _states.Clear();
                if (slot == InputCapture.LocalSlot) yield return OwnTurn();
                else yield return OthersTurn(slot);
                _inMenus = false;
                yield return 1f;
            }
            yield return 3f; // so that nobody misses the last report
        }

        private void Report(string what) =>
            _turns[_turn].Write(string.Format(CultureInfo.InvariantCulture, "{0}|{1:F2}|{2:F2}", what, PlaceOf(_turn).x, PlaceOf(_turn).y));

        private IEnumerator OthersTurn(int slot)
        {
            int own = InputCapture.LocalSlot;
            Vector2 stood = PlaceOf(own), first = PlaceOf(slot);
            float away = 0f, walked = 0f, limit = Time.unscaledTime + 150f;
            var windows = new HashSet<string>();
            string report = "";
            while (!report.StartsWith("end"))
            {
                if (Time.unscaledTime > limit) throw new TimeoutException($"wizard {slot} did not finish its turn");
                yield return null;
                if (!AllHere) throw new TimeoutException("a wizard is gone");
                report = _turns[slot].Read();
                _inMenus = report.StartsWith("menus");
                away = Mathf.Max(away, Vector2.Distance(stood, PlaceOf(own)));
                walked = Mathf.Max(walked, Vector2.Distance(first, PlaceOf(slot)));
                windows.UnionWith(MenuUse.OpenNow());
            }
            _inMenus = false;
            yield return 1f;
            string[] parts = report.Split('|');
            var there = new Vector2(float.Parse(parts[1], CultureInfo.InvariantCulture), float.Parse(parts[2], CultureInfo.InvariantCulture));
            float apart = Vector2.Distance(there, PlaceOf(slot));
            Check($"turn{slot}.own-stands", away < StandsWithin && windows.Count == 0, $"own wizard moved {away:F2}, windows here: {string.Join(" ", windows.ToArray())}");
            Check($"turn{slot}.copy-follows", walked > WalksAtLeast && apart < SamePlace, $"walked {walked:F1}, now {apart:F2} from where its own screen has it");
            CheckNoCast($"turn{slot}.copy-casts-nothing");
        }

        private void CheckNoCast(string name) =>
            Check(name, _states.Count > 0 && _states.IsSubsetOf(Quiet), "while in menus: " + string.Join(" ", _states.ToArray()));

        private IEnumerator Walks(string name, Way way)
        {
            Vector2 start = PlaceOf(_turn);
            yield return Tap(way, "right", WalkSec);
            Vector2 turned = PlaceOf(_turn);
            yield return Tap(way, "left", WalkSec);
            float far = Mathf.Max(Vector2.Distance(start, turned), Vector2.Distance(turned, PlaceOf(_turn)));
            bool gamepad = Wizard(_turn)!.inputDevice.inputScheme == ChaosInputDevice.InputScheme.Gamepad;
            Check($"{name}.{way.Name}", far > WalksAtLeast && gamepad == way.Gamepad, $"walked {far:F1}, button pictures of {(gamepad ? "a controller" : "the keyboard")}");
        }

        private static bool Paused => GameUI.pauseMenu.paused;
        private static IEnumerator PauseIs(bool open) => MenuDriver.Until(open ? "pause menu opens" : "pause menu closes", 3f, () => Paused == open);

        private IEnumerator OwnTurn()
        {
            Report("walks");
            foreach (var way in Ways) yield return Walks("own", way);

            // The game's option, for this run only: without it the last press of the controller would have changed the pictures (own.dpad).
            ChaosInputDevice.lockControllerInput = true;
            yield return Tap(DPad, "right", 0.2f);
            var scheme = Wizard(_turn)!.inputDevice.inputScheme;
            ChaosInputDevice.lockControllerInput = false;
            Check("option.lockControllerInput", scheme == ChaosInputDevice.InputScheme.Keyboard, $"after a press of the controller: {scheme}");
            yield return Walks("unlocked", DPad);
            yield return Walks("own-again", Arrows);

            _inMenus = true;
            Report("menus");
            yield return LookSec;
            foreach (var way in new[] { DPad, Arrows }) yield return Pausing(way, way == DPad ? "Start" : "Escape");
            _inMenus = false;
            // Behind its pause menu the own wizard feels no key (InputInjector.BehindMenu). What a press there does without
            // SpentPresses shows on the others' screens: turn<slot>.copy-casts-nothing.
            CheckNoCast("own.casts-nothing");
            Report("walks");

            // Pressed for itself, the button of Confirm still casts.
            var states = new HashSet<string>();
            DPad.Set("confirm", true);
            for (int i = 0; i < 12; i++)
            {
                yield return null;
                states.Add(Wizard(_turn)!.fsm.currentStateName);
            }
            DPad.Set("confirm", false);
            yield return 1f;
            Check("own.dashes-again", !states.IsSubsetOf(Quiet), string.Join(" ", states.ToArray()));

            // And that of Cancel, which did nothing while the ping wheel was open (own.casts-nothing).
            states.Clear();
            DPad.Set("cancel", true);
            for (int i = 0; i < 12; i++)
            {
                yield return null;
                states.Add(Wizard(_turn)!.fsm.currentStateName);
            }
            DPad.Set("cancel", false);
            yield return 2f;
            Check("own.cancel-casts-again", !states.IsSubsetOf(Quiet), string.Join(" ", states.ToArray()));

            yield return Tap(Stick, "right", 0.2f);
            SimulatedInput.Pad.Unplug();
            yield return LookSec;
            Check("unplugged.pauses", Paused, "the pause menu opens by itself");
            if (Paused)
            {
                yield return Tap(Arrows, "cancel");
                yield return PauseIs(false);
            }
            yield return Walks("unplugged", Arrows);
            SimulatedInput.Pad.PlugIn();
            yield return LookSec;
            yield return Walks("plugged-in", Stick);
            yield return 1f;
            Report("end");
        }

        private IEnumerator Pausing(Way way, string menu)
        {
            yield return Tap(way.Device, menu);
            yield return PauseIs(true);
            yield return LookSec;
            yield return Tap(way, "confirm", 0.3f); // Resume; the same button dashes
            yield return PauseIs(false);
            yield return LookSec;

            yield return Tap(way.Device, menu);
            yield return PauseIs(true);
            yield return LookSec;
            int at = Array.IndexOf(PauseMenuChoice.Entries(), "Multiplayer");
            yield return To(way, "Multiplayer", () => MenuDriver.Get<int>(GameUI.pauseMenu, "currentIndex") == at);
            yield return Tap(way, "confirm");
            yield return LookSec;
            bool shown = SettingsMenu.IsShown;
            yield return Tap(way, "cancel");
            yield return LookSec;
            Check($"pause.{way.Name}.settings-one-step-back", shown && !SettingsMenu.IsOpen && Paused, "back in the pause menu");
            if (Paused) yield return Tap(way, "cancel"); // B casts an arcana
            yield return PauseIs(false);
            yield return LookSec;

            // The press that opens the wheel cannot be simulated, the one that closes it can.
            AccessTools.Property(typeof(PingEmote), "WheelOpen").SetValue(null, true, null);
            yield return null;
            yield return Tap(way, "cancel");
            yield return LookSec;
            Check($"wheel.{way.Name}.cancel", !Paused && PingEmote.WheelOpen, $"pause menu={Paused}, the wheel was open all the time={PingEmote.WheelOpen}");
            AccessTools.Method(typeof(PingEmote), "CloseWheel").Invoke(null, null);
            if (Paused)
            {
                yield return Tap(way, "cancel");
                yield return PauseIs(false);
            }
        }
    }
}
#endif

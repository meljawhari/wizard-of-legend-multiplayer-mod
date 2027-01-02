#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using WolMultiplayer.Network;
using Kind = WolMultiplayer.ScreenKeys.KeyKind;

namespace WolMultiplayer.AutoTest
{
    // screen-keyboard, on the title screen, without a connection: a player who has only a controller types the password,
    // the name and the address of a host on the screen's own keyboard, by stick and buttons.
    //   password  small and capital letters, a digit and a sign; hidden as stars; OK with nothing typed removes it
    //   name      Cancel leaves it as it was, OK keeps what was typed
    //   address   in the settings it begins on OK, because there is one already; at Join Game an impossible one is not
    //             taken and can be corrected; Cancel dials nobody
    //   keyboard  Confirm on the real keyboard opens no keyboard on the screen
    // The player's own values are put back at the end.
    [Scenario("screen-keyboard")]
    internal sealed class ScreenKeyboardProof : IAutoTestScenario
    {
        private const byte PasswordId = 2, AddressId = 4, NameId = 11;
        private const int OnlineAt = TitleScreenPatch.OnlineAt; // place in the title menu
        private const float LimitSec = 300f;
        private const string Remembered = "10.0.0.5";

        private readonly IScenarioHost _host;
        private readonly MenuDriver _driver = new MenuDriver();
        private readonly Dictionary<byte, string> _before = new Dictionary<byte, string>();
        private float _start = -1f;
        private bool _finished;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public ScreenKeyboardProof(IScenarioHost host)
        {
            _host = host;
            DebugMarkers.Ensure(host.ScenarioName, host.IsHostRole ? "host" : "client");
            MenuDriver.Apply();
            InputCapture.SetScriptedProvider(_driver.Poll);
        }

        public void Tick(float now)
        {
            if (_finished) return;
            if (_start < 0f)
            {
                if (!TitleScreenPatch.IsQuiet || !Picture.EveryInstanceUp()) return;
                _start = now;
                foreach (byte id in new[] { PasswordId, AddressId, NameId }) _before[id] = Settings.GetString(id);
                Settings.Set(PasswordId, "");
                Settings.Set(NameId, "");
                Settings.Set(AddressId, Remembered);
                SimulatedInput.Start();
                _driver.Run(Script());
            }
            SimulatedInput.Tick();
            if (_driver.Failure != "") _host.Fail("script", $"{_driver.Failure}; keyboard={OnScreenKeyboard.IsOpen} \"{Shown}\" on {OnScreenKeyboard.Keys?.Focused.Label}");
            else if (now - _start > LimitSec) _host.Fail("script", "not finished in time");
            else if (_driver.Busy) return;
            _finished = true;
            _driver.ByController = false;
            foreach (var pair in _before) Settings.Set(pair.Key, pair.Value);
            _host.Finish();
        }

        private void Check(string name, bool ok, string detail)
        {
            if (ok) _host.Pass(name, detail);
            else _host.Fail(name, detail);
        }

        private static string Shown => OnScreenKeyboard.Shown.TrimEnd('_', ' ');
        private static bool PanelOpen => MenuDriver.Static<bool>(typeof(TitleScreenPatch), "_netPanelActive");
        private static string PanelLine() =>
            MenuDriver.Static<List<TitleScreenPatch.NetMenuItem>>(typeof(TitleScreenPatch), "_items")[MenuDriver.Static<int>(typeof(TitleScreenPatch), "_netIndex")].Label();

        private IEnumerator Down(string what, int times, Func<bool> there) =>
            MenuDriver.Repeat(what, times, () => _driver.Push(Vector2.down), there);

        private IEnumerator Script()
        {
            _driver.ByController = true;
            var title = SceneThings.One<TitleScreen>();
            yield return 2f;
            yield return MenuDriver.Repeat("title menu", 5, () => _driver.Tap("Confirm"), () => title.currentState != TitleScreen.TitleScreenState.Standby);
            yield return 1f;
            yield return Down("Online", 10, () => title.currentMenuIndex == OnlineAt);
            yield return _driver.Tap("Confirm");
            yield return MenuDriver.Until("panel opens", 3f, () => PanelOpen);
            yield return Down("the settings", 12, () => PanelLine() == SettingsMenu.Title);
            yield return _driver.Tap("Confirm");
            yield return MenuDriver.Until("settings open", 3f, () => SettingsMenu.IsShown);

            yield return Begin(PasswordId);
            yield return Type("aB3#");
            Check("password-hidden", Shown == "****", Shown.Length + " signs");
            yield return Photograph("screen-keyboard-password");
            yield return PressKey(k => k.Kind == Kind.Ok);
            Check("password-typed", Settings.GetString(PasswordId) == "aB3#" && Closed, "small, capital, digit and sign");
            yield return Begin(PasswordId);
            yield return PressKey(k => k.Kind == Kind.Ok);
            Check("password-removed", Settings.GetString(PasswordId) == "" && Closed, "OK with nothing typed");

            yield return Begin(NameId);
            yield return Type("Ann");
            yield return _driver.Tap("Cancel");
            Check("cancel-keeps-the-name", Settings.GetString(NameId) == "" && Closed && SettingsMenu.IsShown, "and leads back to the settings");
            yield return Begin(NameId);
            yield return Type("Ann x");
            yield return PressKey(k => k.Kind == Kind.Delete);
            yield return Type("B");
            yield return Photograph("screen-keyboard-name");
            yield return PressKey(k => k.Kind == Kind.Ok);
            Check("name-typed", Settings.GetString(NameId) == "Ann B" && Closed, Settings.GetString(NameId));

            yield return Begin(AddressId);
            yield return _driver.Tap("Confirm");
            Check("address-confirmed", Settings.GetString(AddressId) == Remembered && Closed, "it begins on OK");

            _driver.ByController = false;
            yield return _driver.Tap("Confirm");
            Check("real-keyboard-as-before", SettingsMenu.IsTyping && !OnScreenKeyboard.IsOpen, "no keyboard on the screen");
            SettingsMenu.FinishTyping(SettingsMenu.TypingResult.Cancelled, false); // Escape cannot be scripted
            _driver.ByController = true;
            yield return _driver.Tap("Cancel");
            yield return MenuDriver.Until("back in the panel", 3f, () => !SettingsMenu.IsOpen && PanelOpen);

            yield return Down("Join Game", 12, () => PanelLine() == "Join Game");
            yield return _driver.Tap("Confirm");
            yield return MenuDriver.Until("keyboard for the address", 3f, () => OnScreenKeyboard.IsOpen);
            Check("address-suggested", Shown == Remembered && OnScreenKeyboard.Keys!.Focused.Kind == Kind.Ok, Shown);
            for (int i = 0; i < 2; i++) yield return PressKey(k => k.Kind == Kind.Delete);
            yield return PressKey(k => k.Kind == Kind.Ok);
            Check("impossible-address", OnScreenKeyboard.IsOpen && Shown == "10.0.0" && NetManager.State == ConnectionState.Idle, "still there to be corrected");
            yield return Type(".72");
            Check("address-typed", Shown == "10.0.0.72", Shown);
            yield return Photograph("screen-keyboard-address");
            yield return _driver.Tap("Cancel");
            Check("cancel-dials-nobody", Closed && PanelOpen && NetManager.State == ConnectionState.Idle && Settings.GetString(AddressId) == Remembered,
                "the remembered address stays");
        }

        private static bool Closed => !OnScreenKeyboard.IsOpen && !SettingsMenu.IsTyping;

        private IEnumerator Begin(byte id)
        {
            yield return Down("option " + id, 25, () => SettingsMenu.FocusedId == id);
            yield return _driver.Tap("Confirm");
            yield return MenuDriver.Until("keyboard for option " + id, 3f, () => OnScreenKeyboard.IsOpen);
        }

        private IEnumerator Type(string text)
        {
            foreach (char c in text)
            {
                for (int page = 0; !On(k => Is(k, c)); page++)
                {
                    if (page == 3) throw new TimeoutException($"no key for '{c}'");
                    yield return PressKey(k => k.Kind == Kind.Page);
                }
                yield return PressKey(k => Is(k, c));
            }
        }

        private static bool Is(ScreenKeys.Key key, char c) => (key.Kind == Kind.Letter || key.Kind == Kind.Space) && key.Letter == c;

        private static bool On(Func<ScreenKeys.Key, bool> wanted)
        {
            foreach (var key in OnScreenKeyboard.Keys!.Keys) if (wanted(key)) return true;
            return false;
        }

        // Down to its row, then along it, one push at a time.
        private IEnumerator PressKey(Func<ScreenKeys.Key, bool> wanted)
        {
            int row = -1;
            foreach (var key in OnScreenKeyboard.Keys!.Keys) if (wanted(key)) { row = key.Row; break; }
            yield return Down("row of the key", 6, () => OnScreenKeyboard.Keys!.Focused.Row == row);
            yield return MenuDriver.Repeat("the key", 10, () => _driver.Push(Vector2.right), () => wanted(OnScreenKeyboard.Keys!.Focused));
            yield return _driver.Tap("Confirm");
        }

        private IEnumerator Photograph(string label)
        {
            string wrong = OnScreenKeyboard.Misfits();
            Check(label + "-fits", wrong == "", wrong == "" ? "every key in its place" : wrong);
            Picture.Take(label);
            yield return Picture.HoldSec;
        }
    }
}
#endif

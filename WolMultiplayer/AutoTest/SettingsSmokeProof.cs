#if DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // settings-smoke: the settings registry and the "Multiplayer Settings" screen, on the title screen,
    // without a connection. Every instance runs the same checks. The screen is driven through the same
    // methods its key and mouse handlers call; real key presses and the look need a person.
    // Values are only changed within one frame and always put back, so an aborted run can't leave this
    // instance's config altered.
    [Scenario("settings-smoke")]
    internal sealed class SettingsSmokeProof : IAutoTestScenario
    {
        private enum Phase { WaitForTitle, Settle, Show, Closed, Done }

        private const float TitleTimeoutSec = 90f;
        private const string TestPassword = "smoke-7Qx";

        private readonly IScenarioHost _host;
        private Phase _phase = Phase.WaitForTitle;
        private float _phaseStart = -1f;
        private bool _atBottom;
        private int _closeCalls;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public SettingsSmokeProof(IScenarioHost host) { _host = host; }

        public void Tick(float now)
        {
            if (_phaseStart < 0f) _phaseStart = now;
            float elapsed = now - _phaseStart;
            switch (_phase)
            {
                case Phase.WaitForTitle:
                    if (GameController.optionsMenu != null && GameController.gameUI != null
                        && SceneThings.One<TitleScreen>() != null)
                        Enter(Phase.Settle, now);
                    else if (elapsed > TitleTimeoutSec)
                    {
                        _host.Fail("title-screen", $"not reached in {TitleTimeoutSec}s");
                        Finish(now);
                    }
                    break;

                case Phase.Settle:
                    if (elapsed < 2f) break;
                    if (!Picture.EveryInstanceUp() && elapsed < TitleTimeoutSec) break;
                    Guarded("registry", CheckRegistry);
                    Guarded("screen", CheckScreen);
                    CheckPingInput();
                    OpenScreen();
                    Picture.Take("settings-screen-top");
                    Enter(Phase.Show, now);
                    break;

                case Phase.Show: // one picture of each end of the list
                    if (elapsed >= Picture.HoldSec && !_atBottom)
                    {
                        _atBottom = true;
                        SettingsMenu.MoveFocus(-3); // past Back and Reset to the last option
                        Picture.Take("settings-screen-bottom");
                    }
                    if (elapsed < 2f * Picture.HoldSec) break;
                    Check("stays-open", SettingsMenu.IsShown && SettingsMenu.FramesHandled > 0,
                        $"on display={SettingsMenu.IsShown} after {2f * Picture.HoldSec}s without input, input read in {SettingsMenu.FramesHandled} frames");
                    _closeCalls = 0;
                    SettingsMenu.Close();
                    Check("close-frame", SettingsMenu.IsOpen, "still holds the input in the frame it closes");
                    Enter(Phase.Closed, now);
                    break;

                case Phase.Closed:
                    if (elapsed < 0.5f) break;
                    Check("closed", !SettingsMenu.IsOpen && _closeCalls == 1, $"close callbacks={_closeCalls}");
                    Finish(now);
                    break;
            }
        }

        private void Enter(Phase phase, float now)
        {
            _phase = phase;
            _phaseStart = now;
        }

        private void Finish(float now)
        {
            Enter(Phase.Done, now);
            _host.Finish();
        }

        private void Check(string name, bool ok, string detail)
        {
            if (ok) _host.Pass(name, detail);
            else _host.Fail(name, detail);
        }

        private void OpenScreen() => SettingsMenu.Open(GameController.gameUI.transform, () => _closeCalls++);

        // Runs the checks with the player's values saved before and restored after, whatever happens.
        private void Guarded(string name, Action checks)
        {
            var saved = Settings.All.ToDictionary(d => d.Id, d => Value(d));
            var leaks = new LeakListener();
            BepInEx.Logging.Logger.Listeners.Add(leaks);
            try { checks(); }
            catch (Exception e) { _host.Fail(name, $"threw {e}"); }
            finally
            {
                BepInEx.Logging.Logger.Listeners.Remove(leaks);
                foreach (var pair in saved) Settings.Set(pair.Key, pair.Value);
            }
            _host.None(name + "-password-not-logged", leaks.Leaked ? 1 : 0, leaks.Lines, "log lines while the password was set contain it");
            Check(name + "-restored", Settings.All.All(d => Equals(Value(d), saved[d.Id])), "config values put back");
        }

        private static object Value(SettingDef def)
        {
            switch (def.Kind)
            {
                case SettingKind.Bool: return Settings.GetBool(def.Id);
                case SettingKind.Int: return Settings.GetInt(def.Id);
                case SettingKind.Float: return Settings.GetFloat(def.Id);
                default: return Settings.GetString(def.Id);
            }
        }

        private void CheckRegistry()
        {
            var ids = Settings.All.Select(d => (int)d.Id).ToArray();
            var expected = new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 11, 12, 13, 14, 16, 20, 21, 22, 23, 24, 25, 26 }; // 17 was Tougher Enemies, now a part of 21
            Check("all-options-registered", expected.All(ids.Contains),
                "ids " + string.Join(",", ids.Select(i => i.ToString()).ToArray()));
            // F12 is Steam's screenshot key.
            var saveKey = Settings.All.FirstOrDefault(d => d.Id == 9);
            Check("save-key-not-f12", saveKey != null && !saveKey.Choices.Contains("F12"), "Save Problem Key choices");

            foreach (var def in Settings.All.Where(d => d.Kind == SettingKind.Int || d.Kind == SettingKind.Float))
            {
                Settings.Set(def.Id, def.Max + 1000f);
                bool top = Convert.ToSingle(Value(def)) == def.Max;
                Settings.Set(def.Id, def.Min - 1000f);
                Check("range-" + def.Key, top && Convert.ToSingle(Value(def)) == def.Min, $"{def.Min}..{def.Max}");
            }

            Settings.Set(1, 3);
            Settings.Set(2, TestPassword);
            Check("plugin-follows", Plugin.MaxPlayers.Value == 3 && Plugin.MaxPlayersValue == 3, "MaxPlayers=3 seen by the mod");
            ConfigFile config = Plugin.MaxPlayers.ConfigFile;
            Check("saved", File.ReadAllText(config.ConfigFilePath).Contains("MaxPlayers = 3"), "MaxPlayers=3 in the config file");

            byte[] sent = Settings.BuildHostValues();
            Check("password-not-sent", sent.Length == 1 + 5 * sent[0] && !HostValueIds(sent).Contains(2), $"{sent[0]} values");
        }

        private static List<byte> HostValueIds(byte[] payload)
        {
            var ids = new List<byte>();
            for (int at = 1; at < payload.Length; at += 5) ids.Add(payload[at]);
            return ids;
        }

        private void CheckScreen()
        {
            _closeCalls = 0;
            bool hiddenBefore = PingEmote.Hidden;
            OpenScreen();
            try
            {
                Check("opens", SettingsMenu.IsShown && _closeCalls == 0, "built from the game's Options window");
                Check("all-options-listed", SettingsMenu.RowCount == Settings.All.Count + 2, $"{SettingsMenu.RowCount} rows");
                // Until 1.9.2 all lines stood on the screen at once. Group Balance has seven, and the list scrolls.
                var unseen = new List<int>();
                for (int i = 0; i < SettingsMenu.RowCount; i++)
                {
                    if (!SettingsMenu.FocusIsShown) unseen.Add(SettingsMenu.FocusedId);
                    SettingsMenu.MoveFocus(+1);
                }
                _host.None("every-line-comes-on-screen", unseen.Count, SettingsMenu.RowCount, "lines are not shown with the focus on them: " + string.Join(", ", unseen.Select(i => i.ToString()).ToArray()));
                Check("window-fits", SettingsMenu.Height <= 270f, $"height {SettingsMenu.Height}, {SettingsMenu.LinesScrolledOut} lines scrolled out");

                SettingsMenu.MoveFocus(-1); // Back, whose help is empty
                string back = SettingsMenu.HelpText;
                SettingsMenu.Step(-1);
                string reset = SettingsMenu.HelpText;
                SettingsMenu.Step(-1);
                bool stays = SettingsMenu.HelpText == reset;
                SettingsMenu.Step(+1);
                Check("left-right-between-buttons", back == "" && reset != "" && stays && SettingsMenu.HelpText == "",
                    "from Back to the default values and back");

                Settings.Set(1, 2);
                FocusOption(1);
                SettingsMenu.Step(+1);
                Check("right-raises", Settings.GetInt(1) == 3, $"MaxPlayers={Settings.GetInt(1)}");
                SettingsMenu.Step(-1);
                SettingsMenu.Step(-1);
                Check("left-stops-at-min", Settings.GetInt(1) == 2, $"MaxPlayers={Settings.GetInt(1)}");

                bool before = Settings.GetBool(6);
                FocusOption(6);
                SettingsMenu.Confirm();
                Check("confirm-toggles", Settings.GetBool(6) != before, "InputDelayEqualization flipped");

                CheckPasswordTyping();
                Check("hidden-under-menu", !hiddenBefore && PingEmote.Hidden, $"marks and emotes hidden before the settings screen opened: {hiddenBefore}, under it: {PingEmote.Hidden}");

                const string address = "10.1.2.3";
                const string playerName = "Smoke";
                Settings.Set(11, playerName);
                Settings.Set(2, TestPassword);
                Settings.Set(4, address);
                SettingsMenu.ResetToDefaults();
                Check("reset-keeps-typed-text", Settings.GetString(2) == TestPassword && Settings.GetString(4) == address
                    && Settings.GetString(11) == playerName, "password, host address and name");
                var wrong = Settings.All.Where(d => d.Kind != SettingKind.Text && d.Kind != SettingKind.Secret)
                    .Where(d => !Equals(Value(d).ToString(), d.Default.ToString())).Select(d => d.Key).ToArray();
                Check("reset", wrong.Length == 0, wrong.Length == 0 ? "all other options at their defaults" : string.Join(",", wrong));
            }
            finally { SettingsMenu.Close(); }
            Check("close-callback", _closeCalls == 1, $"calls={_closeCalls}");
        }

        private void CheckPasswordTyping()
        {
            Settings.Set(2, TestPassword);
            FocusOption(2);
            SettingsMenu.Confirm();
            Check("typing-says-keyboard", SettingsMenu.HelpText.Contains("keyboard"), "help while typing");
            SettingsMenu.FinishTyping(SettingsMenu.TypingResult.Done, byEnter: false);
            Check("pad-confirm-keeps-password", !SettingsMenu.IsTyping && Settings.GetString(2) == TestPassword,
                "controller confirm with nothing typed");
            SettingsMenu.Confirm();
            SettingsMenu.FinishTyping(SettingsMenu.TypingResult.Done, byEnter: true);
            Check("enter-removes-password", Settings.GetString(2) == "", "Enter with nothing typed");
        }

        // What the screen can't be driven into without a session and real key presses.
        private void CheckPingInput()
        {
            Func<KeyCode, bool> two = key => key == KeyCode.Alpha2;
            Check("digit-emotes", PingEmote.EmoteKey(two, key => false) == 2, "2 alone");
            Check("right-ctrl-digit-is-the-games", PingEmote.EmoteKey(two, key => false) == 2 && PingEmote.EmoteKey(two, key => key == KeyCode.RightControl) == 0,
                "Right Ctrl + 2 sends nothing from the mod");
            Check("wheel-cancel", PingEmote.EndOfPress(true, true, 3, true) == PingEmote.PressEnd.Nothing
                && PingEmote.EndOfPress(false, true, 3, false) == PingEmote.PressEnd.Emote,
                "cancel closes the wheel without sending, letting go still sends");
        }

        private static void FocusOption(int id)
        {
            for (int i = 0; i < SettingsMenu.RowCount && SettingsMenu.FocusedId != id; i++) SettingsMenu.MoveFocus(+1);
        }

        private sealed class LeakListener : ILogListener
        {
            public bool Leaked;
            public int Lines; // while there was one to leak
            public void LogEvent(object sender, LogEventArgs eventArgs)
            {
                if (Settings.GetString(2) == TestPassword) Lines++;
                if (eventArgs.Data != null && eventArgs.Data.ToString().Contains(TestPassword)) Leaked = true;
            }
            public void Dispose() { }
        }
    }
}
#endif

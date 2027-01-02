#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // menus-balance (1 instance): the seven lines of "Group Balance" on the settings screen, at the title, by the same methods that its keys call.
    //   presets-set-the-lines   each preset gives the six lines below it their steps
    //   a-line-makes-custom     one of them changed by itself: the preset says Custom; changed back, it says By Group again
    //   lines-fit-<window>-<language>   every line, name and value, lies inside the window and its words fit, in the smallest and the usual window, in English and in the language whose
    //                           own two words on this screen are the longest. A picture of each, for a person
    // What the mod writes there is English in every language; the two buttons are the game's words, and the letters are the language's.
    [Scenario("menus-balance")]
    internal sealed class BalanceMenuProof : IAutoTestScenario
    {
        private const float TitleSec = 90f, ResizeSec = 1f;
        private static readonly int[][] Shapes = { new[] { 1280, 720 }, new[] { 640, 360 } };

        private readonly IScenarioHost _host;
        private readonly Queue<KeyValuePair<float, Action>> _steps = new Queue<KeyValuePair<float, Action>>();
        private readonly Dictionary<byte, int> _before = new Dictionary<byte, int>();
        private float _started = -1f, _next;
        private int _width, _height;
        private ChaosLang _own;
        private bool _planned, _done;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public BalanceMenuProof(IScenarioHost host) { _host = host; }

        public void Tick(float now)
        {
            if (_done) return;
            if (_started < 0f) _started = now;
            if (!_planned)
            {
                if (now - _started > TitleSec) { _host.Fail("title-screen", $"not reached in {TitleSec} s"); End(); return; }
                if (GameController.optionsMenu == null || GameController.gameUI == null || SceneThings.One<TitleScreen>() == null || now - _started < 2f || !Picture.EveryInstanceUp()) return;
                _planned = true;
                Plan();
                _next = now;
            }
            if (now < _next) return;
            if (_steps.Count == 0) { End(); return; }
            var step = _steps.Dequeue();
            try { step.Value(); }
            catch (Exception e) { _host.Fail("test-code", e.ToString()); End(); return; }
            _next = now + step.Key;
        }

        private void Then(float wait, Action what) => _steps.Enqueue(new KeyValuePair<float, Action>(wait, what));

        private void Plan()
        {
            _width = Screen.width;
            _height = Screen.height;
            _own = TextManager.currentLanguage;
            for (byte id = GroupBalance.PresetId; id <= GroupBalance.GoldId; id++) _before[id] = Settings.GetInt(id);
            Then(0f, Rules);
            var longest = Longest();
            foreach (var shape in Shapes)
            {
                Look(ChaosLang.English, shape[0], shape[1]);
                Look(longest, shape[0], shape[1]);
            }
        }

        private void Look(ChaosLang language, int width, int height)
        {
            string name = $"{width}x{height}-{language}";
            Then(ResizeSec, () =>
            {
                TextManager.SetLanguage(language);
                Screen.SetResolution(width, height, false);
            });
            Then(ResizeSec, () =>
            {
                SettingsMenu.Open(GameController.gameUI.transform, () => { });
                Settings.Set(GroupBalance.PresetId, BalanceTable.Scaled);
                Focus(GroupBalance.GoldId); // the last of them: then all seven are on display
            });
            Then(Picture.HoldSec, () =>
            {
                Fits(name);
                Picture.Take("balance-lines-" + name);
            });
            Then(ResizeSec, () => Focus(GroupBalance.PresetId));
            Then(Picture.HoldSec, () => Picture.Take("balance-preset-" + name));
            Then(0f, SettingsMenu.Close);
        }

        private static ChaosLang Longest()
        {
            var all = (ChaosLang[])Enum.GetValues(typeof(ChaosLang));
            int[] letters = all.Select(Letters).ToArray();
            int most = Array.IndexOf(letters, letters.Max());
            Plugin.Log.LogInfo($"[AUTOTEST] note longest language {all[most]}, {letters[most]} letters");
            return all[most];
        }

        // Of the two buttons, which keep the game's words: in the game's Options window, from which the settings screen copies them.
        private static int Letters(ChaosLang language)
        {
            var own = TextManager.currentLanguage;
            TextManager.SetLanguage(language);
            var options = GameController.optionsMenu.transform; // the game changes every text at once
            int letters = options.Find("ResetText").GetComponent<Text>().text.Length + options.Find("BackText").GetComponent<Text>().text.Length;
            TextManager.SetLanguage(own);
            return letters;
        }

        // A window that was closed in this picture still is there until its end.
        private static GameObject? Panel() => GameController.gameUI.transform.Cast<Transform>().LastOrDefault(one => one.name == "MultiplayerSettings" && one.gameObject.activeInHierarchy)?.gameObject;

        private static void Focus(int id)
        {
            for (int i = 0; i < SettingsMenu.RowCount && SettingsMenu.FocusedId != id; i++) SettingsMenu.MoveFocus(+1);
        }

        private void Rules()
        {
            SettingsMenu.Open(GameController.gameUI.transform, () => { });
            var wrong = new List<string>();
            int looked = 0;
            Settings.Set(GroupBalance.PresetId, BalanceTable.Original);
            Focus(GroupBalance.PresetId);
            for (int preset = 0; preset < BalanceTable.Custom; preset++)
            {
                if (Settings.GetInt(GroupBalance.PresetId) != preset) wrong.Add($"the preset is {Settings.GetInt(GroupBalance.PresetId)}, not {preset}");
                for (int i = 0; i < BalanceTable.Values; i++, looked++)
                {
                    int step = Settings.GetInt((byte)(GroupBalance.HealthId + i));
                    if (step != BalanceTable.StepOf(preset, (BalanceValue)i)) wrong.Add($"{BalanceTable.Presets[preset]}: {(BalanceValue)i} is {step}");
                }
                if (preset + 1 < BalanceTable.Custom) SettingsMenu.Step(+1);
            }
            _host.None("presets-set-the-lines", wrong.Count, looked, "steps were wrong: " + string.Join("; ", wrong.ToArray()));

            Settings.Set(GroupBalance.PresetId, BalanceTable.Scaled);
            Focus(GroupBalance.RoomsId);
            SettingsMenu.Step(-1);
            int mixed = Settings.GetInt(GroupBalance.PresetId);
            SettingsMenu.Step(+1);
            int back = Settings.GetInt(GroupBalance.PresetId);
            string said = $"with Rooms per Floor off: {BalanceTable.Presets[mixed]}, by group again: {BalanceTable.Presets[back]}";
            if (mixed == BalanceTable.Custom && back == BalanceTable.Scaled) _host.Pass("a-line-makes-custom", said);
            else _host.Fail("a-line-makes-custom", said);
            SettingsMenu.Close();
        }

        private void Fits(string name)
        {
            var panel = Panel();
            if (panel == null) { _host.Fail("lines-fit-" + name, "nothing was tested: the window is not open"); return; }
            Rect window = Around((RectTransform)panel.transform);
            var wrong = new List<string>();
            int looked = 0;
            foreach (var text in panel.GetComponentsInChildren<Text>())
            {
                if (text.text == "") continue;
                looked++;
                Rect its = Around(text.rectTransform);
                if (its.xMin < window.xMin - 1f || its.xMax > window.xMax + 1f || its.yMin < window.yMin - 1f || its.yMax > window.yMax + 1f) wrong.Add($"'{text.text}' is outside");
                if (text.horizontalOverflow == HorizontalWrapMode.Wrap ? text.preferredHeight > text.rectTransform.rect.height + 1f : text.preferredWidth > text.rectTransform.rect.width + 1f)
                    wrong.Add($"'{text.text}' needs {text.preferredWidth:F0} x {text.preferredHeight:F0}, has {text.rectTransform.rect.width:F0} x {text.rectTransform.rect.height:F0}");
            }
            if (window.yMin < -1f || window.yMax > Screen.height + 1f) wrong.Add($"the window goes from {window.yMin:F0} to {window.yMax:F0} of {Screen.height}");
            _host.None("lines-fit-" + name, wrong.Count, looked, "texts do not fit: " + string.Join("; ", wrong.ToArray()));
        }

        // On the screen, in its pixels.
        private static Rect Around(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
            Vector2 a = CanvasPlace.Pixel(canvas, corners[0]), b = CanvasPlace.Pixel(canvas, corners[2]);
            return Rect.MinMaxRect(a.x, a.y, b.x, b.y);
        }

        private void End()
        {
            _done = true;
            if (SettingsMenu.IsShown) SettingsMenu.Close();
            if (_planned)
            {
                TextManager.SetLanguage(_own);
                Screen.SetResolution(_width, _height, false);
                foreach (var one in _before) Settings.Set(one.Key, one.Value);
            }
            _host.Finish();
        }
    }
}
#endif

#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace WolMultiplayer.AutoTest
{
    // menus-outlines (1 instance): the line "Outlines" on the settings screen, at the title, by the same methods that its keys call, in the usual and in the smallest window.
    //   outlines-steps-<window>   right goes through Off, You, Players, Players and Enemies, the value is kept each time, and the line is on display while it has the focus
    //   outlines-fit-<window>     every text on display with each choice lies inside the window and its words fit. A picture of the longest, for a person
    [Scenario("menus-outlines")]
    internal sealed class ClearViewMenuProof : IAutoTestScenario
    {
        private const float TitleSec = 90f, ResizeSec = 1f;
        private static readonly int[][] Shapes = { new[] { 1280, 720 }, new[] { 640, 360 } };

        private readonly IScenarioHost _host;
        private readonly Queue<KeyValuePair<float, Action>> _steps = new Queue<KeyValuePair<float, Action>>();
        private float _started = -1f, _next;
        private int _width, _height, _before, _looked;
        private readonly List<string> _wrong = new List<string>(), _unfit = new List<string>();
        private bool _planned, _done;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public ClearViewMenuProof(IScenarioHost host) { _host = host; }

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
            _before = Settings.GetInt(ClearView.SettingId);
            foreach (var shape in Shapes)
            {
                string name = $"{shape[0]}x{shape[1]}";
                Then(ResizeSec, () => Screen.SetResolution(shape[0], shape[1], false));
                Then(Picture.HoldSec, () =>
                {
                    _wrong.Clear();
                    _unfit.Clear();
                    _looked = 0;
                    Settings.Set(ClearView.SettingId, ClearView.Choices[0]);
                    SettingsMenu.Open(GameController.gameUI.transform, () => { });
                    for (int i = 0; i < SettingsMenu.RowCount && SettingsMenu.FocusedId != ClearView.SettingId; i++) SettingsMenu.MoveFocus(+1);
                });
                for (int choice = 0; choice < ClearView.Choices.Length; choice++)
                {
                    int now = choice;
                    Then(Picture.HoldSec, () =>
                    {
                        if (now > 0) SettingsMenu.Step(+1);
                    });
                    Then(Picture.HoldSec, () =>
                    {
                        if (Settings.GetInt(ClearView.SettingId) != now) _wrong.Add($"the value is {Settings.GetInt(ClearView.SettingId)}, not {now}");
                        LookAt(ClearView.Choices[now]);
                        if (now == ClearView.Choices.Length - 1) Picture.Take("outlines-line-" + name);
                    });
                }
                Then(0f, () =>
                {
                    _host.None("outlines-steps-" + name, _wrong.Count, ClearView.Choices.Length, string.Join("; ", _wrong.ToArray()));
                    _host.None("outlines-fit-" + name, _unfit.Count, _looked, "texts do not fit: " + string.Join("; ", _unfit.ToArray()));
                    SettingsMenu.Close();
                });
            }
        }

        // A window that was closed in this picture still is there until its end.
        private static GameObject? Panel() => GameController.gameUI.transform.Cast<Transform>().LastOrDefault(one => one.name == "MultiplayerSettings" && one.gameObject.activeInHierarchy)?.gameObject;

        private void LookAt(string choice)
        {
            var panel = Panel();
            if (panel == null) { _wrong.Add("the window is not open"); return; }
            Rect window = Around((RectTransform)panel.transform);
            bool isThere = false;
            foreach (var text in panel.GetComponentsInChildren<Text>())
            {
                if (text.text == "") continue;
                _looked++;
                isThere |= text.text == choice;
                Rect its = Around(text.rectTransform);
                if (its.xMin < window.xMin - 1f || its.xMax > window.xMax + 1f || its.yMin < window.yMin - 1f || its.yMax > window.yMax + 1f) _unfit.Add($"'{text.text}' is outside");
                if (text.horizontalOverflow == HorizontalWrapMode.Wrap ? text.preferredHeight > text.rectTransform.rect.height + 1f : text.preferredWidth > text.rectTransform.rect.width + 1f)
                    _unfit.Add($"'{text.text}' needs {text.preferredWidth:F0} x {text.preferredHeight:F0}, has {text.rectTransform.rect.width:F0} x {text.rectTransform.rect.height:F0}");
            }
            if (!isThere) _wrong.Add($"'{choice}' is not on display");
            if (window.yMin < -1f || window.yMax > Screen.height + 1f) _unfit.Add($"the window goes from {window.yMin:F0} to {window.yMax:F0} of {Screen.height}");
        }

        // On the screen, in its pixels, y down.
        private static Rect Around(RectTransform rect)
        {
            ScreenBox box = CanvasPlace.Box(rect.GetComponentInParent<Canvas>(), rect);
            return Rect.MinMaxRect(box.Left, box.Top, box.Right, box.Bottom);
        }

        private void End()
        {
            _done = true;
            if (SettingsMenu.IsShown) SettingsMenu.Close();
            if (_planned)
            {
                Screen.SetResolution(_width, _height, false);
                Settings.Set(ClearView.SettingId, ClearView.Choices[_before]);
            }
            _host.Finish();
        }
    }
}
#endif

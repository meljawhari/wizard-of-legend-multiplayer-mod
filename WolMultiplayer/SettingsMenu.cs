using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace WolMultiplayer
{
    /// <summary>
    /// The "Multiplayer Settings" screen. It is assembled from copies of the game's own Options window
    /// (frame, title, rows, toggles, arrows), so it has the same look at every resolution, and it follows
    /// that window's rules: up/down moves, confirm toggles, left/right changes, cancel goes back.
    /// The rows come from <see cref="Settings.All"/>. Opened from the title screen and the pause menu.
    /// </summary>
    internal static class SettingsMenu
    {
        internal const string Title = "Multiplayer Settings";

        // Sizes in the units of the game's Options window (its canvas is 480 x 270, the window 180 x 260).
        private const float Width = 300f;
        private const float LineHeight = 11f;
        private const float ListTop = 21f;
        private const float HelpHeight = 33f;     // two lines of help and a reason
        private const int MaxLines = 17;          // with this the window is 266 of the canvas's 270 high. There are more: the list scrolls, and a sign says where it goes on

        private const byte HostAddressSetting = 4;

        private const float RepeatDelay = 0.4f;    // holding left/right on a number
        private const float RepeatInterval = 0.1f;
        private const float AfterUpDown = 0.1f;    // a stick on its way back to the middle

        private static readonly Color LockedColor = new Color(0.72f, 0.75f, 0.76f, 0.25f); // the game's resting colour, fainter

        private enum RowType { Header, Option, Reset, Back }

        private sealed class Row
        {
            public RowType Type;
            public SettingDef? Def;
            public GameObject Go = null!;
            public Text Label = null!;
            public Text? Value;
            public GameObject? ToggleFill;
            public Image? LeftArrow, RightArrow;
        }

        private static GameObject? _panel;
        private static Action? _onClose;
        private static readonly List<Row> _lines = new List<Row>();  // the scrolling part: headers and options
        private static readonly List<Row> _rows = new List<Row>();   // what can be focused, top to bottom
        private static Text _help = null!;
        private static Image _moreAbove = null!, _moreBelow = null!;
        private static int _focus;
        private static int _firstLine;
        private static int _openedFrame = -1;
        private static int _closedFrame = -1;
        private static string _scene = "";

        private static bool _typing;
        private static string _typed = "";

        private static int _heldDirection;
        private static float _nextRepeat;
        private static float _mayStepAt;

        // Tests put their own mouse here.
        internal static Func<float> Wheel = () => Input.mouseScrollDelta.y;

        /// <summary>
        /// True while the screen has the input. It stays true for the rest of the frame it closes in, so
        /// the button press that closed it does not also reach the menu underneath.
        /// </summary>
        internal static bool IsOpen => _panel != null || Time.frameCount == _closedFrame;

        /// <summary>True while the player types text; other menus and hotkeys must ignore the keyboard.</summary>
        internal static bool IsTyping => _panel != null && _typing;

        /// <summary>True while the screen is really on display, so its input is being read.</summary>
        internal static bool IsShown => _panel != null && _panel.activeInHierarchy;

        /// <summary>Frames of input handled since the screen was opened (for the settings-smoke test).</summary>
        internal static int FramesHandled { get; private set; }

        /// <param name="parent">Any object on the game's UI canvas; the screen closes with it.</param>
        /// <param name="onClose">Called exactly once, however the screen closes.</param>
        internal static void Open(Transform parent, Action onClose)
        {
            if (_panel != null) Close();
            _onClose = onClose;
            try
            {
                Build(parent);
                // It would hold the input without ever reading it.
                if (!IsShown) throw new InvalidOperationException($"'{parent.name}' is not on display");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[Settings] could not build the settings screen: {e}");
                SoundManager.PlayAudio("MenuError");
                Close();
                return;
            }
            _typing = false;
            _heldDirection = Sideways(); // still held from before: does nothing here
            _nextRepeat = float.MaxValue;
            _mayStepAt = 0f;
            _focus = 0;
            _firstLine = 0;
            FramesHandled = 0;
            _openedFrame = Time.frameCount;
            _scene = SceneManager.GetActiveScene().name;
            Refresh();
        }

        internal static void Close()
        {
            var panel = _panel;
            var onClose = _onClose;
            _panel = null;
            _onClose = null;
            if (_typing) OnScreenKeyboard.Close();
            _typing = false;
            _lines.Clear();
            _rows.Clear();
            _closedFrame = Time.frameCount;
            if (panel != null) UnityEngine.Object.Destroy(panel);
            onClose?.Invoke();
        }

        // ── Building from the game's Options window ──────────────────────────

        private static void Build(Transform parent)
        {
            Transform options = GameController.optionsMenu.transform;

            _lines.Clear();
            _rows.Clear();
            _panel = new GameObject("MultiplayerSettings", typeof(RectTransform));
#if DEBUG
            AutoTest.LayoutWatch.Built(_panel, "settings");
#endif
            _panel.layer = options.gameObject.layer;
            _panel.SetActive(false);
            _panel.transform.SetParent(parent, false);

            var frame = _panel.AddComponent<Image>();
            var gameFrame = options.GetComponent<Image>();
            frame.sprite = gameFrame.sprite;
            frame.type = gameFrame.type;
            frame.material = gameFrame.material;
            frame.color = gameFrame.color;
            _panel.AddComponent<Canvas>();
            _panel.AddComponent<GraphicRaycaster>();

            Transform root = _panel.transform;
            var title = Copy(options, "Title", root);
            title.GetComponent<Text>().text = Title;
            Place(title, 0f, 2f, Width, 16f);

            AddGroup(options, root, SettingOwner.Host, "- Host -");
            AddGroup(options, root, SettingOwner.Personal, "- Just You -");

            _moreAbove = MoreSign(options, root, 90f, ListTop + LineHeight / 2f);
            _moreBelow = MoreSign(options, root, -90f, ListTop + (MaxLines - 0.5f) * LineHeight);

            float y = ListTop + Math.Min(_lines.Count, MaxLines) * LineHeight + 4f;
            // Side by side, under the names and the values; one below the other there is no room.
            AddButton(options, root, RowType.Reset, "ResetText", 0f, y);
            AddButton(options, root, RowType.Back, "BackText", Width / 2f, y);

            y += LineHeight + 3f;
            var divider = Copy(options, "Title/Border", root);
            Place(divider, 15f, y, Width - 30f, 0.8f);
            y += 3f;
            var help = Copy(options, "BackText", root);
            Place(help, 10f, y, Width - 20f, HelpHeight);
            _help = help.GetComponent<Text>();
            _help.alignment = TextAnchor.MiddleCenter;
            _help.horizontalOverflow = HorizontalWrapMode.Wrap;
            _help.raycastTarget = false;
            y += HelpHeight + 4f;

            // Same place on screen as the Options window, whichever menu it is opened from.
            var rect = (RectTransform)root;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(Width, y);
            rect.position = options.position;
            Fit();

            _panel.AddComponent<Driver>();
            _panel.SetActive(true);
        }

        // As large as the Options window, but a wide screen has less room from top to bottom. Every frame,
        // because the resolution can change while the window is open.
        private static void Fit()
        {
            var rect = (RectTransform)_panel!.transform;
            var parent = (RectTransform)rect.parent;
            float parentScale = parent.lossyScale.x;
            float scale = parentScale > 0f ? GameController.optionsMenu.transform.lossyScale.x / parentScale : 1f;
            rect.localScale = Vector3.one * Mathf.Min(scale, parent.rect.height / rect.sizeDelta.y);
        }

        private static void AddGroup(Transform options, Transform root, SettingOwner owner, string header)
        {
            bool first = true;
            foreach (var def in Settings.All)
            {
                if (def.Owner != owner) continue;
                if (first)
                {
                    first = false;
                    var title = Copy(options, "VideoSettings/TitleText", root);
                    title.GetComponent<Text>().text = header;
                    _lines.Add(new Row { Type = RowType.Header, Go = title });
                }
                AddOption(options, root, def);
            }
        }

        private static void AddOption(Transform options, Transform root, SettingDef def)
        {
            bool toggle = def.Kind == SettingKind.Bool;
            var go = Copy(options, toggle ? "VideoSettings/FullScreen" : "VideoSettings/Resolution", root);
            go.name = def.Key;
            var row = new Row { Type = RowType.Option, Def = def, Go = go };
            row.Label = go.transform.Find("Text").GetComponent<Text>();
            row.Label.text = def.Label;
            if (toggle)
            {
                var box = (RectTransform)go.transform.Find("ButtonToggle");
                box.anchoredPosition = new Vector2(Width / 4f, 0f);
                row.ToggleFill = box.Find("Fill").gameObject;
            }
            else
            {
                row.Value = go.transform.Find("ValueText").GetComponent<Text>();
                row.Value.supportRichText = false;   // shows what the player typed, not markup
                row.LeftArrow = Arrow(go, "LeftArrow", -Width / 4f - 40f);
                row.RightArrow = Arrow(go, "RightArrow", -Width / 4f + 40f);
            }
            _lines.Add(row);
            AddFocusable(row);
        }

        private static Image Arrow(GameObject row, string name, float fromRight)
        {
            var rect = (RectTransform)row.transform.Find(name);
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 0.5f);
            rect.anchoredPosition = new Vector2(fromRight, 0f);
            return rect.GetComponent<Image>();
        }

        // One of the game's arrows, which point to the sides, turned up or down.
        private static Image MoreSign(Transform options, Transform root, float turned, float y)
        {
            var go = Copy(options, "VideoSettings/Resolution/RightArrow", root);
            go.name = turned > 0f ? "MoreAbove" : "MoreBelow";
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(Width - 12f, -y);
            rect.localRotation = Quaternion.Euler(0f, 0f, turned);
            var sign = go.GetComponent<Image>();
            sign.raycastTarget = false;
            sign.color = Globals.uiNotSelectedColor;
            return sign;
        }

        // These two keep the game's own words, in the player's language.
        private static void AddButton(Transform options, Transform root, RowType type, string source, float x, float y)
        {
            var go = Copy(options, source, root);
            Place(go, x, y, Width / 2f, LineHeight);
            AddFocusable(new Row { Type = type, Go = go, Label = go.GetComponent<Text>() });
        }

        private static void AddFocusable(Row row)
        {
            int index = _rows.Count;
            _rows.Add(row);

            var trigger = row.Go.AddComponent<EventTrigger>();
            HoverLine.Add(row.Go, () => { if (!_typing) FocusRow(index); });
            var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
            click.callback.AddListener(data => Clicked(index, (PointerEventData)data));
            trigger.triggers.Add(click);
        }

        internal static GameObject Copy(Transform options, string path, Transform parent)
        {
            var source = options.Find(path);
            if (source == null) throw new InvalidOperationException($"the game's Options window has no '{path}'");
            var go = UnityEngine.Object.Instantiate(source.gameObject, parent, false);
            // The copies still point at the Options window: hovering one would move its selection.
            foreach (var trigger in go.GetComponentsInChildren<EventTrigger>(true)) UnityEngine.Object.DestroyImmediate(trigger);
            foreach (var button in go.GetComponentsInChildren<Selectable>(true)) UnityEngine.Object.DestroyImmediate(button);
            go.SetActive(true);
            return go;
        }

        // Position from the window's top left corner.
        internal static void Place(GameObject go, float x, float y, float width, float height)
        {
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        // ── Input ────────────────────────────────────────────────────────────

        private sealed class Driver : MonoBehaviour
        {
            private void Update() => Tick();

            // The menu it was opened from was closed or destroyed.
            private void OnDisable()
            {
                if (_panel == gameObject) Close();
            }
        }

        private static void Tick()
        {
            if (_panel == null || Time.frameCount == _openedFrame) return;
            FramesHandled++;
            // The host can start a level while a guest is still reading.
            if (ActiveScene.Name != _scene) { Close(); return; }

            if (_typing) TickTyping();
            else TickNavigation();
            if (_panel != null) Refresh();
        }

        private static void TickNavigation()
        {
            float wheel = Wheel();
            if (InputController.GetAnyDeviceDirection(InputDirection.Down, true) || wheel < 0f) MoveFocus(+1);
            else if (InputController.GetAnyDeviceDirection(InputDirection.Up, true) || wheel > 0f) MoveFocus(-1);

            TickLeftRight();

            var confirming = InputController.GetAnyDeviceButtonDown("Confirm");
            if (confirming != null) Confirm(IsController(confirming));
            else if (InputController.GetAnyDeviceButtonDown("Cancel") != null) Close();
        }

        private static void TickLeftRight()
        {
            int direction = Sideways();
            if (direction == 0) { _heldDirection = 0; return; }
            // A stick is never pushed exactly up or down. That must not change a value along the way.
            if (InputController.GetAnyDeviceDirection(InputDirection.Up, false) || InputController.GetAnyDeviceDirection(InputDirection.Down, false))
                _mayStepAt = Time.unscaledTime + AfterUpDown;

            if (direction != _heldDirection)
            {
                if (Time.unscaledTime < _mayStepAt) return;
                _heldDirection = direction;
                _nextRepeat = Time.unscaledTime + RepeatDelay;
                Step(direction);
            }
            else if (Time.unscaledTime >= _nextRepeat)
            {
                _nextRepeat = Time.unscaledTime + RepeatInterval;
                var def = _rows[_focus].Def;
                if (def != null && (def.Kind == SettingKind.Int || def.Kind == SettingKind.Float)) Step(direction);
            }
        }

        private static int Sideways() =>
            InputController.GetAnyDeviceDirection(InputDirection.Left, false) ? -1
            : InputController.GetAnyDeviceDirection(InputDirection.Right, false) ? 1 : 0;

        private static void Clicked(int index, PointerEventData click)
        {
            if (_typing || click.button != PointerEventData.InputButton.Left) return;
            FocusRow(index);
            var value = _rows[index].Value;
            var def = _rows[index].Def;
            // On a value with arrows, the side that was clicked decides the direction.
            if (value != null && def != null && HasSteps(def)
                && RectTransformUtility.RectangleContainsScreenPoint(value.rectTransform, click.position, click.pressEventCamera)
                && RectTransformUtility.ScreenPointToLocalPointInRectangle(value.rectTransform, click.position,
                                                                           click.pressEventCamera, out Vector2 local))
                Step(local.x < value.rectTransform.rect.center.x ? -1 : 1);
            else
                Confirm();
        }

        // ── Actions (also driven by the settings-smoke test) ─────────────────

        internal static int FocusedId => _panel != null && _rows[_focus].Def != null ? _rows[_focus].Def!.Id : -1;
        internal static int RowCount => _rows.Count;
        internal static int LinesScrolledOut => Math.Max(0, _lines.Count - MaxLines);
        internal static bool MoreAbove => _firstLine > 0;
        internal static bool MoreBelow => _firstLine + MaxLines < _lines.Count;
#if DEBUG
        /// <summary>Whether the line with the focus is among those on display, and the two signs say where the list goes on.</summary>
        internal static bool FocusIsShown
        {
            get
            {
                if (_panel == null) return false;
                Refresh();
                return _rows[_focus].Go.activeInHierarchy && _moreAbove.enabled == MoreAbove && _moreBelow.enabled == MoreBelow;
            }
        }
#endif
        internal static float Height => _panel != null ? ((RectTransform)_panel.transform).sizeDelta.y : 0f;
        internal static string HelpText => _panel != null ? HelpFor(_rows[_focus]) : "";

        internal static void MoveFocus(int direction)
        {
            FocusRow((_focus + direction + _rows.Count) % _rows.Count);
        }

        private static void FocusRow(int index)
        {
            if (index == _focus) return;
            _focus = index;
            _nextRepeat = float.MaxValue; // a held left or right was meant for the other line
            MoveSound();
        }

        /// <param name="byController">A text is then typed on the screen's own keyboard, if the player has no other.</param>
        internal static void Confirm(bool byController = false)
        {
            var row = _rows[_focus];
            if (row.Type == RowType.Back) { Close(); return; }
            if (row.Type == RowType.Reset)
            {
                ResetToDefaults();
                SoundManager.PlayConfirmAudio();
                return;
            }

            var def = row.Def!;
            if (LockReason(def) != null) { SoundManager.PlayAudio("MenuError"); return; }
            switch (def.Kind)
            {
                case SettingKind.Bool:
                    Settings.Set(def.Id, !Settings.GetBool(def.Id));
                    SoundManager.PlayConfirmAudio();
                    break;
                case SettingKind.Text:
                case SettingKind.Secret:
                    _typing = true;
                    // A hidden password can't be edited in the middle, so it is typed anew.
                    _typed = def.Kind == SettingKind.Secret ? "" : Settings.GetString(def.Id);
                    if (byController)
                        OnScreenKeyboard.Open(_panel!.transform.parent, def.Label, def.Id == HostAddressSetting,
                            def.Kind == SettingKind.Secret, Settings.MaxLength(def), null, _typed);
                    SoundManager.PlayConfirmAudio();
                    break;
                default:
                    Change(def, 1, wrap: true);
                    break;
            }
        }

        internal static void Step(int direction)
        {
            var def = _rows[_focus].Def;
            if (def == null)
            {
                // From one button to the other.
                if (_rows[_focus].Type == (direction > 0 ? RowType.Reset : RowType.Back)) MoveFocus(direction);
                return;
            }
            if (def.Kind != SettingKind.Bool && !HasSteps(def)) return;
            if (LockReason(def) != null) { SoundManager.PlayAudio("MenuError"); return; }
            if (def.Kind == SettingKind.Bool)
            {
                Settings.Set(def.Id, !Settings.GetBool(def.Id));
                SoundManager.PlayConfirmAudio();
            }
            else Change(def, direction, wrap: def.Kind == SettingKind.Choice);
        }

        internal static void ResetToDefaults()
        {
            foreach (var def in Settings.All)
                if (!IsText(def) && LockReason(def) == null) Settings.Set(def.Id, def.Default);
        }

        /// <summary>Why this player can't change the option right now, or null if they can.</summary>
        internal static string? LockReason(SettingDef def)
        {
            if (def.Owner == SettingOwner.Host && Settings.IsGuest) return "Set by the host.";
            return def.LockedReason?.Invoke();
        }

        private static bool IsText(SettingDef def) => def.Kind == SettingKind.Text || def.Kind == SettingKind.Secret;

        private static bool HasSteps(SettingDef def) =>
            def.Kind == SettingKind.Int || def.Kind == SettingKind.Float || def.Kind == SettingKind.Choice;

        private static void Change(SettingDef def, int direction, bool wrap)
        {
            if (def.Kind == SettingKind.Choice)
            {
                int count = def.Choices.Length;
                Settings.Set(def.Id, (Settings.GetInt(def.Id) + direction + count) % count);
                MoveSound();
                return;
            }

            float old = def.Kind == SettingKind.Int ? Settings.GetInt(def.Id) : Settings.GetFloat(def.Id);
            float step = def.Step > 0f ? def.Step : 1f;
            // Counted in whole steps from Min, so repeated steps never collect rounding errors.
            float target = def.Min + (float)(Math.Round((old - def.Min) / step) + direction) * step;
            if (target > def.Max) target = wrap && old >= def.Max ? def.Min : def.Max;
            if (target < def.Min) target = def.Min;
            if (Math.Abs(target - old) < 0.0001f) return;
            Settings.Set(def.Id, target);
            MoveSound();
        }

        private static void MoveSound() => SoundManager.PlayAudio("MenuMove", 1f, true);

        // ── Typing (shared with the Join Game address) ───────────────────────

        internal enum TypingResult { Going, Done, Cancelled }

        /// <summary>
        /// One frame of keyboard typing, with paste. The game's Confirm and Cancel only count from a
        /// controller here: on the keyboard they can be letters.
        /// </summary>
        internal static TypingResult ReadTyping(ref string text, int maxLength, Func<char, bool>? accept = null)
        {
            if (Input.GetKeyDown(KeyCode.Escape)) return TypingResult.Cancelled;
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) return TypingResult.Done;

            bool command = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)
                        || Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand);
            string input = command && Input.GetKeyDown(KeyCode.V) ? GUIUtility.systemCopyBuffer ?? "" : Input.inputString;
            foreach (char c in input)
            {
                if (c == '\b') { if (text.Length > 0) text = text.Substring(0, text.Length - 1); }
                else if (!char.IsControl(c) && text.Length < maxLength && (accept == null || accept(c))) text += c;
            }

            if (OnScreenKeyboard.IsOpen) return OnScreenKeyboard.Read(ref text);
            if (PressedOnController("Confirm")) return TypingResult.Done;
            if (PressedOnController("Cancel")) return TypingResult.Cancelled;
            return TypingResult.Going;
        }

        internal static bool PressedOnController(string button)
        {
            var device = InputController.GetAnyDeviceButtonDown(button);
            return device != null && IsController(device);
        }

        internal static bool IsController(Rewired.Controller device) =>
            device.type != Rewired.ControllerType.Keyboard && device.type != Rewired.ControllerType.Mouse;

        private static void TickTyping()
        {
            var result = ReadTyping(ref _typed, Settings.MaxLength(_rows[_focus].Def!));
            if (result != TypingResult.Going)
                FinishTyping(result, Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || OnScreenKeyboard.IsOpen);
        }

        internal static void FinishTyping(TypingResult result, bool byEnter)
        {
            if (!_typing) return;
            var def = _rows[_focus].Def!;
            _typing = false;
            OnScreenKeyboard.Close();
            // A password is typed anew, so a controller's confirm with nothing typed must not erase it.
            bool untouched = def.Kind == SettingKind.Secret && _typed.Length == 0 && !byEnter;
            if (result == TypingResult.Cancelled || untouched) { MoveSound(); return; }
            if (LockReason(def) != null) { SoundManager.PlayAudio("MenuError"); return; } // a session began meanwhile
            Settings.Set(def.Id, _typed.Trim());
            SoundManager.PlayConfirmAudio();
        }

        // ── Drawing ──────────────────────────────────────────────────────────

        // Runs every frame: a guest sees the host's changes, and greyed options follow the connection.
        private static void Refresh()
        {
            Fit();
            ScrollToFocus();
            for (int i = 0; i < _lines.Count; i++)
            {
                int line = i - _firstLine;
                bool visible = line >= 0 && line < MaxLines;
                if (_lines[i].Go.activeSelf != visible) _lines[i].Go.SetActive(visible);
                if (visible) Place(_lines[i].Go, 0f, ListTop + line * LineHeight, Width, LineHeight);
            }

            _moreAbove.enabled = MoreAbove;
            _moreBelow.enabled = MoreBelow;

            for (int i = 0; i < _rows.Count; i++)
            {
                var row = _rows[i];
                bool focused = i == _focus;
                var def = row.Def;
                bool locked = def != null && LockReason(def) != null;
                Color normal = focused ? Globals.uiSelectedColor : Globals.uiNotSelectedColor;
                row.Label.color = locked && !focused ? LockedColor : normal;
                if (def == null) continue;

                if (row.ToggleFill != null)
                {
                    row.ToggleFill.transform.parent.gameObject.SetActive(Settings.IsKnown(def.Id));
                    bool on = Settings.Effective(def.Id) != 0;
                    if (row.ToggleFill.activeSelf != on) row.ToggleFill.SetActive(on);
                    row.ToggleFill.GetComponent<Image>().color = locked ? LockedColor : Color.white;
                }
                if (row.Value != null)
                {
                    row.Value.text = ValueText(def, focused);
                    row.Value.color = locked ? LockedColor : normal;
                    row.LeftArrow!.enabled = row.RightArrow!.enabled = HasSteps(def) && !locked;
                    row.LeftArrow.color = row.RightArrow.color = normal;
                }
            }

            _help.text = HelpFor(_rows[_focus]);
        }

        private static void ScrollToFocus()
        {
            int line = _lines.IndexOf(_rows[_focus]);
            if (line < 0) return; // Reset and Back are always on screen
            int first = line > 0 && _lines[line - 1].Type == RowType.Header ? line - 1 : line;
            if (first < _firstLine) _firstLine = first;
            else if (line >= _firstLine + MaxLines) _firstLine = line - MaxLines + 1;
        }

        private static string ValueText(SettingDef def, bool focused)
        {
            bool typing = focused && _typing;
            string caret = typing && Time.unscaledTime % 1f < 0.5f ? "_" : typing ? " " : "";
            if (def.Kind != SettingKind.Secret && !Settings.IsKnown(def.Id)) return "-";
            switch (def.Kind)
            {
                case SettingKind.Secret:
                    if (typing) return new string('*', _typed.Length) + caret;
                    // Never the guest's own password in a row that says "Set by the host".
                    if (Settings.IsGuest) return "Hidden";
                    return Settings.GetString(def.Id).Length > 0 ? "********" : "None";
                case SettingKind.Text:
                    if (typing) return Network.JoinTarget.Shown(_typed) + caret;
                    string text = Settings.GetString(def.Id);
                    return text.Length > 0 ? Network.JoinTarget.Shown(text) : "None";
                case SettingKind.Choice:
                    return def.Choices[Settings.Effective(def.Id)];
                case SettingKind.Float:
                    return (Settings.Effective(def.Id) / 1000f).ToString("0.0#", CultureInfo.InvariantCulture);
                default:
                    return Settings.Effective(def.Id).ToString(CultureInfo.InvariantCulture);
            }
        }

        private static string HelpFor(Row row)
        {
            if (OnScreenKeyboard.IsOpen)
                return "Choose a key and confirm it. OK saves, Cancel goes back." +
                       (row.Def!.Kind == SettingKind.Secret ? "\nOK with nothing typed removes it." : "");
            if (_typing)
                return "Use a keyboard (Steam Deck: Steam+X). Enter saves, Esc cancels." +
                       (row.Def!.Kind == SettingKind.Secret ? "\nEnter with nothing typed removes it." : "");
            if (row.Type == RowType.Reset)
                return "Puts the options you can change back to how they started.\nYour name, address and password stay.";
            if (row.Type == RowType.Back) return "";
            var def = row.Def!;
            string? reason = LockReason(def);
            if (reason != null) return def.Help + "\n" + reason;
            return def.Apply == SettingApply.NextScene ? def.Help + "\nChanges in the next level." : def.Help;
        }
    }
}

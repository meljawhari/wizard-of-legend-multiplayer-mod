using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WolMultiplayer
{
    /// <summary>
    /// A small keyboard on the screen for somebody who has only a controller: stick or D-pad chooses a key, Confirm presses
    /// it, Cancel goes back. It is opened when a text is begun with a controller's Confirm; SettingsMenu.ReadTyping, which
    /// reads the real keyboard, asks it too, so both work at once. Like the other windows it is made of copies of the
    /// game's Options window.
    /// </summary>
    internal static class OnScreenKeyboard
    {
        // In the units of the Options window (its canvas is 480 x 270).
        private const float Width = 220f, Side = 10f;
        private const float TextTop = 21f, KeysTop = 40f, KeyHeight = 15f;
        private const float RepeatDelay = 0.4f, RepeatInterval = 0.1f;
        // The game's usual font draws small and capital letters alike, and a password tells them apart.
        private const string KeyFont = "Assets/Fonts/PIXELMPLUS10-REGULAR.TTF";

        private static GameObject? _panel;
        private static ScreenKeys _keys = null!;
        private static readonly Dictionary<ScreenKeys.Key, Text> _faces = new Dictionary<ScreenKeys.Key, Text>();
        private static Text _shown = null!;
        private static RectTransform _marker = null!;
        private static Font? _font;
        private static bool _secret;
        private static ScreenKeys.Key? _clicked;
        private static int _lastRead;
        private static InputDirection _held;
        private static float _nextRepeat;

        internal static bool IsOpen => _panel != null;

#if DEBUG
        /// <summary>For the tests: they read which key is chosen, and never choose one themselves.</summary>
        internal static ScreenKeys? Keys => IsOpen ? _keys : null;
        internal static string Shown => IsOpen ? _shown.text : "";
#endif

        /// <param name="parent">On the game's UI canvas; it is drawn over what is there already.</param>
        internal static void Open(Transform parent, string title, bool address, bool secret, int maxLength,
                                  Func<char, bool>? accept, string text)
        {
            Close();
            _keys = new ScreenKeys(address, maxLength, accept, startAtOk: text.Length > 0);
            _secret = secret;
            _held = Direction(); // held since before: does nothing here
            _nextRepeat = float.MaxValue;
            _lastRead = Time.frameCount;
            try
            {
                Build(parent, title);
                Draw(text);
            }
            catch (Exception e)
            {
                // The real keyboard still works, and the controller's Confirm and Cancel do as without this window.
                Plugin.Log.LogError($"[Keyboard] could not build it: {e}");
                Close();
            }
        }

        internal static void Close()
        {
            if (_panel != null) UnityEngine.Object.Destroy(_panel);
            _panel = null;
            _clicked = null;
            _faces.Clear();
        }

        private static void Build(Transform parent, string title)
        {
            Transform options = GameController.optionsMenu.transform;
            _panel = new GameObject("OnScreenKeyboard", typeof(RectTransform));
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
            _font = ChaosBundle.Get<Font>(KeyFont);
            var heading = SettingsMenu.Copy(options, "Title", root);
            heading.GetComponent<Text>().text = title;
            SettingsMenu.Place(heading, 0f, 2f, Width, 16f);
            _shown = Label(options, root);
            _shown.color = Globals.uiSelectedColor;
            SettingsMenu.Place(_shown.gameObject, Side, TextTop, Width - 2f * Side, KeyHeight);

            var marker = new GameObject("Marker", typeof(RectTransform));
            marker.layer = _panel.layer;
            marker.transform.SetParent(root, false);
            var back = marker.AddComponent<Image>();
            back.color = new Color(1f, 1f, 1f, 0.18f);
            back.raycastTarget = false;
            _marker = (RectTransform)marker.transform;

            var rect = (RectTransform)root;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(Width, KeysTop + _keys.Rows * KeyHeight + 7f);
            float parentScale = parent.lossyScale.x;
            rect.localScale = Vector3.one * (parentScale > 0f ? options.lossyScale.x / parentScale : 1f);
            rect.position = options.position;

            BuildKeys(options);
            _panel.AddComponent<Driver>();
            _panel.SetActive(true);
        }

        private static Text Label(Transform options, Transform root, bool tellsCaseApart = true)
        {
            var text = SettingsMenu.Copy(options, "BackText", root).GetComponent<Text>();
            if (tellsCaseApart && _font != null) text.font = _font;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.supportRichText = false;
            text.raycastTarget = false;
            return text;
        }

        private static void BuildKeys(Transform options)
        {
            foreach (var old in _faces.Values)
            {
                old.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(old.gameObject);
            }
            _faces.Clear();
            foreach (var one in _keys.Keys)
            {
                var key = one;
                // Space, Delete, Cancel and OK look like every other button of the game.
                var face = Label(options, _panel!.transform, key.Kind == ScreenKeys.KeyKind.Letter || key.Kind == ScreenKeys.KeyKind.Page);
                face.text = key.Label;
                face.raycastTarget = true;
                PlaceKey((RectTransform)face.transform, key);
                var trigger = face.gameObject.AddComponent<EventTrigger>();
                // A click presses it. Merely pointing does nothing: the mouse may lie there while the controller is used.
                var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
                click.callback.AddListener(data =>
                {
                    if (((PointerEventData)data).button == PointerEventData.InputButton.Left) _clicked = key;
                });
                trigger.triggers.Add(click);
                _faces.Add(key, face);
            }
        }

        private static void PlaceKey(RectTransform rect, ScreenKeys.Key key)
        {
            float unit = (Width - 2f * Side) / _keys.Columns;
            SettingsMenu.Place(rect.gameObject, Side + key.X * unit, KeysTop + key.Row * KeyHeight, key.Width * unit, KeyHeight);
        }

        // Whoever opened it reads it every frame. When nobody does, that menu is gone.
        private sealed class Driver : MonoBehaviour
        {
            private void Update()
            {
                if (_panel == gameObject && Time.frameCount > _lastRead + 2) Close();
            }
        }

        /// <summary>One frame of input.</summary>
        internal static SettingsMenu.TypingResult Read(ref string text)
        {
            _lastRead = Time.frameCount;
            Steer();
            var outcome = ScreenKeys.Outcome.Moved;
            if (_clicked != null)
            {
                if (_faces.ContainsKey(_clicked)) _keys.Focus(_clicked);
                _clicked = null;
                outcome = Press(ref text);
            }
            else if (SettingsMenu.PressedOnController("Confirm")) outcome = Press(ref text);
            else if (SettingsMenu.PressedOnController("Cancel")) outcome = ScreenKeys.Outcome.Cancelled;
            Draw(text);
            return outcome == ScreenKeys.Outcome.Done ? SettingsMenu.TypingResult.Done
                 : outcome == ScreenKeys.Outcome.Cancelled ? SettingsMenu.TypingResult.Cancelled : SettingsMenu.TypingResult.Going;
        }

        private static ScreenKeys.Outcome Press(ref string text)
        {
            int page = _keys.Page;
            var outcome = _keys.Press(ref text);
            if (_keys.Page != page) BuildKeys(GameController.optionsMenu.transform);
            // Done and Cancelled make the sound of what they lead to.
            if (outcome == ScreenKeys.Outcome.Refused) SoundManager.PlayAudio("MenuError");
            else if (outcome == ScreenKeys.Outcome.Changed || outcome == ScreenKeys.Outcome.Moved) MoveSound();
            return outcome;
        }

        private static void Steer()
        {
            var direction = Direction();
            float now = Time.unscaledTime;
            bool first = direction != _held;
            _held = direction;
            if (direction == InputDirection.None || (!first && now < _nextRepeat)) return;
            _nextRepeat = now + (first ? RepeatDelay : RepeatInterval);
            _keys.Move(direction == InputDirection.Right ? 1 : direction == InputDirection.Left ? -1 : 0,
                       direction == InputDirection.Down ? 1 : direction == InputDirection.Up ? -1 : 0);
            MoveSound();
        }

        private static InputDirection Direction() =>
            Pointed(InputDirection.Up) ? InputDirection.Up : Pointed(InputDirection.Down) ? InputDirection.Down
            : Pointed(InputDirection.Left) ? InputDirection.Left : Pointed(InputDirection.Right) ? InputDirection.Right : InputDirection.None;

        // Not by the real keyboard's movement keys: there they are letters.
        private static bool Pointed(InputDirection direction)
        {
            if (!InputController.GetAnyDeviceDirection(direction, false)) return false;
            string axis = direction == InputDirection.Up || direction == InputDirection.Down ? "MoveVertical" : "MoveHorizontal";
            bool positive = direction == InputDirection.Up || direction == InputDirection.Right;
            foreach (var player in InputController.Players)
                if ((positive ? player.GetButton(axis) : player.GetNegativeButton(axis))
                    && player.IsCurrentInputSource(axis, Rewired.ReInput.controllers.Keyboard)) return false;
            return true;
        }

#if DEBUG
        /// <summary>What is wrong with the look, or "": keys wider than their place, a window that leaves the screen.</summary>
        internal static string Misfits()
        {
            string wrong = _font == null ? "no font; " : "";
            foreach (var pair in _faces)
                if (pair.Value.preferredWidth > pair.Value.rectTransform.rect.width || !pair.Value.isActiveAndEnabled) wrong += pair.Key.Label + "; ";
            var corners = new Vector3[4];
            ((RectTransform)_panel!.transform).GetWorldCorners(corners);
            var canvas = _panel.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Vector2 low = RectTransformUtility.WorldToScreenPoint(camera, corners[0]), high = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
            if (low.x < 0f || low.y < 0f || high.x > Screen.width || high.y > Screen.height || high.x - low.x < Screen.width * 0.2f)
                wrong += $"window {low} to {high}";
            return wrong;
        }
#endif

        private static void MoveSound() => SoundManager.PlayAudio("MenuMove", 1f, true);

        private static void Draw(string text)
        {
            _shown.text = (_secret ? new string('*', text.Length) : Network.JoinTarget.Shown(text)) + (Time.unscaledTime % 1f < 0.5f ? "_" : " ");
            foreach (var pair in _faces)
                pair.Value.color = pair.Key == _keys.Focused ? Globals.uiSelectedColor : Globals.uiNotSelectedColor;
            PlaceKey(_marker, _keys.Focused);
        }
    }
}

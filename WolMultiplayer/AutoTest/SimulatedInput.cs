#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Rewired;
using Rewired.Data;
using Rewired.Data.Mapping;
using UnityEngine;
using UnityEngine.EventSystems;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// A controller, a keyboard and a mouse for tests. The first two are custom controllers of Rewired with
    /// copies of the game's own maps, so a press goes the whole way of a real one: device, map, Rewired player,
    /// game. The mouse asks Unity's UI what is under it and sends what Unity would send.
    ///   SimulatedInput.Start();                 once, when Rewired is ready
    ///   SimulatedInput.Tick();                  every frame
    ///   Pad.Set("A", true); Pad.Push(vector);   until set back; seen by the game in the next frame
    /// The mouse's buttons are part of the keyboard. Unity's own keys and pointer: UnityKeys.
    /// Not the same as real ones: Rewired knows them as type Custom, neither joystick nor keyboard. So what asks
    /// for a joystick's template (the click of the stick for a ping) is out of reach, as are typing, drivers, the
    /// maps of real models and a window that loses the focus.
    /// </summary>
    internal static class SimulatedInput
    {
        internal sealed class Device
        {
            private readonly Dictionary<string, int> _ids = new Dictionary<string, int>(); // button -> element
            private readonly Dictionary<int, string> _does = new Dictionary<int, string>(); // the game's action -> button
            private readonly HashSet<string> _down = new HashSet<string>();
            private readonly string _name;
            private int _source = -1;
            private int _across = -1, _along = -1;
            private Vector2 _stick;

            internal CustomController? Controller { get; private set; }
            internal bool PluggedIn => Controller != null;

            internal Device(string name) { _name = name; }

            /// <summary>One element for each that the game's map uses, and the same map for them.</summary>
            internal void Build(UserData data, IEnumerable<ActionElementMap> game, Func<ActionElementMap, string> nameOf)
            {
                data.AddCustomController();
                var all = (List<CustomController_Editor>)AccessTools.Field(typeof(UserData), "customControllers").GetValue(data);
                var kind = all[all.Count - 1];
                _source = kind.id;
                kind.AddAxis();
                kind.AddAxis();
                _across = kind.axes[0].elementIdentifierId;
                _along = kind.axes[1].elementIdentifierId;

                data.CreateCustomControllerMap(0, _source, 0);
                var map = data.GetCustomControllerMap(0, _source, 0) ?? throw new InvalidOperationException("no map for " + _name);
                foreach (var original in game)
                {
                    string name = nameOf(original);
                    int element;
                    if (name == "across") element = _across;
                    else if (name == "along") element = _along;
                    else if (!_ids.TryGetValue(name, out element))
                    {
                        kind.AddButton();
                        element = kind.buttons[kind.buttons.Count - 1].elementIdentifierId;
                        _ids.Add(name, element);
                    }
                    if (!_does.ContainsKey(original.actionId)) _does.Add(original.actionId, name);
                    var copy = new ActionElementMap(original);
                    Element.SetValue(copy, element);
                    Key.SetValue(copy, KeyboardKeyCode.None);
                    map.actionElementMaps.Add(copy);
                }
            }

            private static readonly FieldInfo Element = AccessTools.Field(typeof(ActionElementMap), "_elementIdentifierId");
            private static readonly FieldInfo Key = AccessTools.Field(typeof(ActionElementMap), "_keyboardKeyCode");

            /// <summary>Which button the game gives to an action, "Interact" for instance.</summary>
            internal string ButtonOf(string action) => _does.TryGetValue(ReInput.mapping.GetActionId(action), out string button) ? button
                : throw new ArgumentException($"{_name} has no button for {action}, only {Buttons}");

            internal string Buttons => string.Join(",", new List<string>(_ids.Keys).ToArray());

            internal void PlugIn()
            {
                Controller = ReInput.controllers.CreateCustomController(_source, _name)
                    ?? throw new InvalidOperationException("Rewired made no " + _name);
                InputController.SysPlayer.controllers.AddController(Controller, true); // where the game puts a new one
                Tell("OnControllerConnected");
            }

            /// <summary>Rewired reports only real ones, so the game's own handlers are called here.</summary>
            internal void Unplug()
            {
                _down.Clear();
                _stick = Vector2.zero;
                Tell("OnControllerDisconnected");
                ReInput.controllers.DestroyCustomController(Controller);
                Controller = null;
            }

            private void Tell(string handler)
            {
                var news = Activator.CreateInstance(typeof(ControllerStatusChangedEventArgs), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new object[] { _name, Controller!.id, Controller.type }, null);
                foreach (var game in Resources.FindObjectsOfTypeAll<InputController>())
                    AccessTools.Method(typeof(InputController), handler).Invoke(game, new[] { news });
            }

            internal void Set(string button, bool down)
            {
                if (!_ids.ContainsKey(button)) throw new ArgumentException($"{_name} has no {button}, only {Buttons}");
                if (down) _down.Add(button); else _down.Remove(button);
            }

            internal void Push(Vector2 stick) => _stick = stick;

            internal void LetGo()
            {
                _down.Clear();
                _stick = Vector2.zero;
            }

            internal void Tick()
            {
                if (Controller == null) return;
                foreach (var player in ReInput.players.AllPlayers)
                    if (player.controllers.ContainsController(Controller) && player.controllers.maps.GetMaps(Controller).Count == 0)
                        player.controllers.maps.LoadMap(ControllerType.Custom, Controller.id, 0, 0, true);
                foreach (var button in _ids) Controller.SetButtonValueById(button.Value, _down.Contains(button.Key));
                Controller.SetAxisValueById(_across, _stick.x);
                Controller.SetAxisValueById(_along, _stick.y);
            }
        }

        private static readonly Guid GamepadTemplate = new Guid("83b427e4-086f-47f3-bb06-be266abd1ca5");
        private static readonly Dictionary<int, string> PadNames = new Dictionary<int, string>
        {
            { 0, "across" }, { 1, "along" }, { 4, "A" }, { 5, "B" }, { 7, "X" }, { 8, "Y" }, { 10, "LB" }, { 11, "Back" }, { 12, "RB" },
            { 15, "Start" }, { 19, "Up" }, { 20, "Right" }, { 21, "Down" }, { 22, "Left" },
        };

        internal static readonly Device Pad = new Device("test controller");
        /// <summary>Buttons are named as in Unity's KeyCode: Return, Space, Escape, DownArrow, S, ...</summary>
        internal static readonly Device Keys = new Device("test keyboard");

        /// <summary>TestWindow leaves these alone; it switches off all others.</summary>
        internal static bool Owns(Controller controller) => controller == Pad.Controller || controller == Keys.Controller;

        internal static void Start()
        {
            var data = (UserData)AccessTools.PropertyGetter(typeof(ReInput), "UserData").Invoke(null, null);
            Pad.Build(data, data.GetJoystickMap(0, GamepadTemplate, 0) ?.actionElementMaps ?? throw new InvalidOperationException("the game has no gamepad map"),
                map => PadNames.TryGetValue(map.elementIdentifierId, out string name) ? name : "element" + map.elementIdentifierId);
            var keys = data.GetKeyboardMap(0, 0)?.actionElementMaps ?? throw new InvalidOperationException("the game has no keyboard map");
            var mouse = data.GetMouseMap(0, 0)?.actionElementMaps ?? new List<ActionElementMap>(); // ButtonOf says so if one is missing
            Keys.Build(data, keys.Concat(mouse.Where(map => map.elementType == ControllerElementType.Button)),
                map => map.keyCode != KeyCode.None ? map.keyCode.ToString() : "Mouse" + map.elementIdentifierId);
            ReInput.configuration.ignoreInputWhenAppNotInFocus = false; // test windows stay in the background

            // The game knows a keyboard by its type.
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(ChaosInputDevice), "SetPrimaryController"),
                prefix: new HarmonyMethod(typeof(SimulatedInput), nameof(AsKeyboard)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(InputInjector), "FollowLastUsed"),
                prefix: new HarmonyMethod(typeof(SimulatedInput), nameof(FollowKeys)));
            // It counts joysticks and the keyboard only, and gives a wizard to a player who has one.
            F4Patches.Harmony.Patch(AccessTools.PropertyGetter(typeof(ChaosInputDevice), "controllerCount"),
                postfix: new HarmonyMethod(typeof(SimulatedInput), nameof(CountOurs)));
            Keys.PlugIn();
            Pad.PlugIn();
        }

        private static void CountOurs(ChaosInputDevice __instance, ref int __result)
        {
            if (__instance.rewiredPlayer == null) return;
            foreach (var device in new[] { Pad, Keys })
                if (device.Controller != null && __instance.rewiredPlayer.controllers.ContainsController(device.Controller)) __result++;
        }

        private static void AsKeyboard(ref Controller __0)
        {
            if (__0 != null && __0 == Keys.Controller) __0 = ReInput.controllers.Keyboard;
        }

        private static bool FollowKeys(ChaosInputDevice __0)
        {
            if (Keys.Controller == null || ReInput.controllers.GetLastActiveController() != Keys.Controller) return true;
            if (__0.inputScheme != ChaosInputDevice.InputScheme.Keyboard) __0.SetPrimaryController(ReInput.controllers.Keyboard);
            return false;
        }

        internal static void Tick()
        {
            Pad.Tick();
            Keys.Tick();
            SimulatedMouse.Tick();
        }
    }

    internal static class SimulatedMouse
    {
        private static readonly List<GameObject> _over = new List<GameObject>(); // the object under the pointer and all it is part of
        private static readonly List<RaycastResult> _hits = new List<RaycastResult>();
        private static readonly Vector3 Outside = new Vector3(-50f, -50f, 0f);
        private static GameObject? _hit;

        internal static Vector3 Place { get; private set; } = Outside;

        internal static float Wheel { get; private set; }

        internal static void MoveTo(Vector2 screen) => Place = screen;
        internal static void MoveAway() => Place = Outside;

        /// <summary>The middle of something on the screen, a little to the side if wanted.</summary>
        internal static Vector2 On(Component line, float right = 0f, float up = 0f)
        {
            var rect = (RectTransform)line.transform;
            var canvas = line.GetComponentInParent<Canvas>().rootCanvas;
            Vector2 middle = RectTransformUtility.WorldToScreenPoint(
                canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, rect.TransformPoint(rect.rect.center));
            return middle + new Vector2(right, up);
        }

        // Every frame, as Unity does: also a line that comes to a resting pointer hears of it.
        internal static void Tick()
        {
            var system = System();
            if (system == null) return;
            var data = Data(system);
            _hits.Clear();
            system.RaycastAll(data, _hits);
            _hit = _hits.Count > 0 ? _hits[0].gameObject : null;
            var now = new List<GameObject>();
            for (var at = _hit != null ? _hit.transform : null; at != null; at = at.parent) now.Add(at.gameObject);
            foreach (var left in _over)
                if (left != null && !now.Contains(left)) ExecuteEvents.Execute(left, data, ExecuteEvents.pointerExitHandler);
            foreach (var entered in now)
                if (!_over.Contains(entered)) ExecuteEvents.Execute(entered, data, ExecuteEvents.pointerEnterHandler);
            _over.Clear();
            _over.AddRange(now);
        }

        /// <summary>One notch, seen by one frame. Up is positive.</summary>
        internal static System.Collections.IEnumerator Turn(float notch)
        {
            Wheel = notch;
            yield return null;
            Wheel = 0f;
            yield return null;
        }

        internal static void Click(PointerEventData.InputButton button = PointerEventData.InputButton.Left)
        {
            var system = System();
            var target = _hit != null ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(_hit) : null;
            if (system == null || target == null) return;
            var data = Data(system);
            data.button = button;
            if (_hits.Count > 0) data.pointerPressRaycast = data.pointerCurrentRaycast = _hits[0]; // for pressEventCamera
            ExecuteEvents.Execute(target, data, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(target, data, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(target, data, ExecuteEvents.pointerClickHandler);
        }

        // Switched off in tests (TestWindow), so it is not "current".
        // Kept: to look for it in every frame took 0.2 s of each second (by-hand 2026-12-28_06-13-49).
        private static EventSystem? _system;
        private static EventSystem? System() => _system != null && _system.gameObject.activeInHierarchy ? _system
            : _system = SceneThings.One<EventSystem>();
        private static PointerEventData Data(EventSystem system) => new PointerEventData(system) { position = Place };
    }
}
#endif

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    /// <summary>
    /// Injects an "Online" item into the TitleScreen menu and drives a
    /// native sub-panel. The panel is MODULAR: it renders a declarative list of
    /// <see cref="NetMenuItem"/>s (label / confirm-action / selectable), so adding
    /// future options is just appending to <c>_items</c>. Matches the game's menu
    /// style by cloning real menu Text objects and reusing its colors/fonts/sounds.
    /// </summary>
    [HarmonyPatch(typeof(TitleScreen))]
    internal static class TitleScreenPatch
    {
        // ── Modular menu item ────────────────────────────────────────────────
        internal sealed class NetMenuItem
        {
            public readonly Func<string> Label;      // text to display (state-dependent)
            public readonly Action OnConfirm;        // invoked on confirm/click
            public readonly Func<bool> Selectable;   // can be focused/confirmed right now
            public NetMenuItem(Func<string> label, Action onConfirm, Func<bool> selectable)
            {
                Label = label; OnConfirm = onConfirm; Selectable = selectable;
            }
        }

        static bool        _netPanelActive;
        static int         _netIndex;
        static List<NetMenuItem> _items = null!;
        static Text[]      _itemTexts = null!;
        static GameObject  _netPanel = null!;
        static TitleScreen _ts       = null!;
        static int         _enabledFontSize;
        static int         _disabledFontSize;

        /// <summary>Place of "Online" in the title menu: below Versus, above Options.</summary>
        internal const int OnlineAt = 3;

        /// <summary>"Online" is open.</summary>
        internal static bool InPanel => _netPanelActive;

        static Vector3     _firstPlace, _step; // of the panel's lines
        static Text[]      _menuLines = new Text[0]; // of the title menu, ours among them
        static Vector3     _menuStep;                // as the game has it
        static float       _lineHeight;              // of the field of a line that hears the mouse, as the game has it

        /// <summary>The title screen exists.</summary>
        internal static bool IsOpen => _ts != null;

        /// <summary>
        /// Lines other features add to the panel, below "Join Game", while there is no session. Add
        /// them from Init. An invisible one leaves its place empty.
        /// </summary>
        internal static readonly List<MenuEntry> Extras = new List<MenuEntry>();

        /// <summary>At the title screen, and nothing else is loading.</summary>
        internal static bool IsQuiet => IsOpen && NothingLoads();
        // Apart, because compiling it initializes the game's types.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool NothingLoads() => !LoadingScreen.loading && PumpStages.CanLoadLevel();

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool IsLevelLoading() => LoadingScreen.loading;

        internal static bool InOptions => IsOpen && _ts.currentState == TitleScreen.TitleScreenState.Options;

        // IP edit mode
        static bool   _editingIp;
        /// <summary>The player has chosen to join and is typing the address.</summary>
        internal static bool IsTyping => _editingIp;
        static bool   _byController; // the last Confirm
        static string _ipBuffer = "";
        const  int    MaxIpLen = 40;
        const  byte   HostIpSetting = 4;

        static string HostIP => Settings.GetString(HostIpSetting);
        static bool   Idle   => NetManager.State == ConnectionState.Idle;

        // ── Awake postfix: inject menu item + build sub-panel ────────────────

        [HarmonyPatch("Awake")]
        [HarmonyPostfix]
        static void AwakePostfix(TitleScreen __instance)
        {
            _ts             = __instance;
            NetManager.GameVersion = (AccessTools.Field(typeof(TitleScreen), "extraVersion")?.GetValue(__instance) as Text)?.text ?? "";
            _netPanelActive = false;
            _editingIp      = false;
            _enabledFontSize  = __instance.enabledFontSize;
            _disabledFontSize = __instance.disabledFontSize;

            Transform titleMenu = __instance.transform.Find("TitleMenu");
            Transform optionsT  = titleMenu.Find("Options");
            Transform creditsT  = titleMenu.Find("Credits");
            Transform exitT     = titleMenu.Find("Exit");

            Vector3 step = new Vector3(0f, exitT.localPosition.y - creditsT.localPosition.y, 0f);

            // Clone Exit → "Online", in the place of Options. Options and all below it go one line down.
            GameObject onlineGO = UnityEngine.Object.Instantiate(exitT.gameObject, titleMenu);
            onlineGO.name = "OnlineMultiplayer";
            onlineGO.GetComponent<Text>().text = "Online";
            onlineGO.transform.SetSiblingIndex(optionsT.GetSiblingIndex());
            onlineGO.transform.localPosition = optionsT.localPosition;

            var field  = AccessTools.Field(typeof(TitleScreen), "menuTextOpts");
            var lines  = new List<Text>((Text[])field.GetValue(__instance));
            for (int i = OnlineAt; i < lines.Count; i++) lines[i].transform.localPosition += step;
            lines.Insert(OnlineAt, onlineGO.GetComponent<Text>());
            _menuLines = lines.ToArray();
            _menuStep = step;
            _lineHeight = ((RectTransform)optionsT).rect.height;
            field.SetValue(__instance, _menuLines);
            // The mouse handlers carry a fixed number, which is wrong from the new line on.
            for (int i = OnlineAt; i < lines.Count; i++) Rewire(lines[i].gameObject, __instance, i);

            BuildItems();
            _netPanel = BuildNetPanel(__instance.transform, titleMenu);
            _netPanel.SetActive(false);
        }

        // ── Declarative menu definition (append here to add options) ─────────

        static void BuildItems()
        {
            _items = new List<NetMenuItem>
            {
                // Once a session starts, LobbyScreen takes over from this panel.
                new NetMenuItem(
                    () => "Host Game",
                    () => { if (Idle) NetManager.StartHost(); },
                    () => Idle),

                new NetMenuItem(
                    () => _editingIp ? $"Join: {JoinTarget.Shown(_ipBuffer)}_"   // prompt for IP after clicking
                        : "Join Game",
                    () => { if (Idle) BeginIpEdit(); },          // click Join → enter IP → connect
                    () => Idle),

                new NetMenuItem(
                    () => SettingsMenu.Title,
                    OpenSettings,
                    () => true),

                new NetMenuItem(
                    () => Idle ? "Back" : "Cancel",
                    () => { if (Idle) CloseNetPanel(_ts); else NetManager.Disconnect(); },
                    () => true),
            };
            for (int i = 0; i < Extras.Count; i++)
            {
                MenuEntry extra = Extras[i];
                _items.Insert(2 + i, new NetMenuItem(
                    () => extra.Visible() ? extra.Label() : "",
                    () => { SoundManager.PlayConfirmAudio(); extra.OnConfirm(); },
                    () => Idle && extra.Visible() && extra.Enabled()));
            }
        }

        static void Rewire(GameObject line, TitleScreen ts, int index)
        {
            EventTrigger et = line.GetComponent<EventTrigger>();
            if (et == null) return;
            // Every handler of the game's on the line: a second one confirmed whatever was lit, beside ours.
            foreach (var trigger in line.GetComponentsInChildren<EventTrigger>(true)) trigger.triggers.Clear();
            foreach (var button in line.GetComponentsInChildren<Button>(true)) button.onClick = new Button.ButtonClickedEvent();

            var hoverEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            hoverEntry.callback.AddListener((_) => ts.SelectMenuIndex(index));
            et.triggers.Add(hoverEntry);

            var clickEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
            clickEntry.callback.AddListener(data =>
            {
                if (((PointerEventData)data).button != PointerEventData.InputButton.Left) return;
                if (ts.currentMenuIndex != index) ts.SelectMenuIndex(index, true); // the hover does nothing while the pointer is hidden
                ts.ConfirmMenuOption();
            });
            et.triggers.Add(clickEntry);
        }

        // Build one Text row per item, cloning a real menu item for exact style and
        // laying them out vertically using the menu's own item spacing.
        static GameObject BuildNetPanel(Transform root, Transform titleMenu)
        {
            GameObject panel = new GameObject("NetPanel", typeof(RectTransform));
#if DEBUG
            AutoTest.LayoutWatch.Built(panel, "netpanel");
#endif
            panel.transform.SetParent(root, worldPositionStays: false);
            // Exactly over the title menu, also after a change of the resolution.
            var menuRT = (RectTransform)titleMenu;
            RectTransform panelRT = panel.GetComponent<RectTransform>();
            panelRT.anchorMin = menuRT.anchorMin;
            panelRT.anchorMax = menuRT.anchorMax;
            panelRT.pivot = menuRT.pivot;
            panelRT.sizeDelta = menuRT.sizeDelta;
            panelRT.anchoredPosition = menuRT.anchoredPosition;
            panelRT.localScale = menuRT.localScale;

            Transform styleRef = titleMenu.Find("SinglePlayer"); // style + first position
            Transform stepRef  = titleMenu.Find("TwoPlayers");   // second position → row step
            Vector3 step    = stepRef.localPosition - styleRef.localPosition;

            _firstPlace = styleRef.localPosition;
            _step = step;
            _itemTexts = new Text[_items.Count];
            for (int i = 0; i < _items.Count; i++)
            {
                GameObject go = UnityEngine.Object.Instantiate(styleRef.gameObject, panel.transform, worldPositionStays: false);
                go.name = "NetItem" + i;
                go.transform.localPosition = styleRef.localPosition + step * i;

                EventTrigger existing = go.GetComponent<EventTrigger>();
                if (existing != null) UnityEngine.Object.DestroyImmediate(existing);

                Text t = go.GetComponent<Text>();
                t.text = "";
                t.raycastTarget = true;
                AddMouseEvents(go, i);
                _itemTexts[i] = t;
            }
            return panel;
        }

        static void AddMouseEvents(GameObject go, int itemIndex)
        {
            EventTrigger trigger = go.AddComponent<EventTrigger>();

            HoverLine.Add(go, () =>
            {
                if (_editingIp || !_items[itemIndex].Selectable() || _netIndex == itemIndex) return;
                _netIndex = itemIndex;
                SoundManager.PlayAudio("MenuMove");
                RefreshNetPanel();
            });

            var clickEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
            clickEntry.callback.AddListener(data =>
            {
                if (((PointerEventData)data).button != PointerEventData.InputButton.Left) return;
                if (_editingIp || !_items[itemIndex].Selectable()) return;
                _netIndex = itemIndex;
                _byController = false;
                Confirm();
            });
            trigger.triggers.Add(clickEntry);
        }

        // ── ConfirmMenuOption : Online, and the lines below it ──────

        [HarmonyPatch("AllowMultiplayer")]
        [HarmonyPostfix]
        static void AllowMultiplayerPostfix(ref bool __result)
        {
            if (!__result && NetManager.IsConnected) __result = true;
        }

        [HarmonyPatch("ConfirmMenuOption")]
        [HarmonyPrefix]
        static bool ConfirmMenuOptionPrefix(TitleScreen __instance, ref int __state)
        {
            if (__instance.currentState != TitleScreen.TitleScreenState.Menu) return true;
            int idx = __instance.currentMenuIndex;
            if (idx == OnlineAt) { SoundManager.PlayConfirmAudio(); OpenNetPanel(__instance); return false; }
            // The game decides by the number, and does not know of the new line.
            if (idx > OnlineAt)
            {
                __state = idx;
                __instance.currentMenuIndex = idx - 1;
            }
            // Vanilla starts the level first and sets coopOn after, but the mode relay goes
            // out as the level starts. TitleScreen.Start clears the flag again.
            if ((idx == 1 || idx == 2) && NetManager.IsConnected && NetManager.IsHost)
                GameController.coopOn = true;
            return true;
        }

        [HarmonyPatch("ConfirmMenuOption")]
        [HarmonyPostfix]
        static void ConfirmMenuOptionPostfix(TitleScreen __instance, int __state)
        {
            if (__state > 0) __instance.currentMenuIndex = __state;
        }

        // ── For LobbyScreen ──────────────────────────────────────────────────

        [HarmonyPatch("HandleMenuStates")]
        [HarmonyPrefix]
        static bool HandleMenuStatesPrefix()
        {
            FitLines();
            return !LobbyScreen.IsOpen && !(SettingsMenu.IsOpen && !_netPanelActive);
        }

        // In a very wide window the title menu reaches the lower edge, and our line would push others off the screen.
        // Only there the lines stand closer together.
        static void FitLines()
        {
            if (_menuLines.Length == 0 || _menuLines[0] == null) return;
            Transform menu = _menuLines[0].transform.parent;
            Canvas canvas = _menuLines[0].canvas;
            if (canvas == null || menu.lossyScale.y <= 0f) return;
            var screen = (RectTransform)canvas.rootCanvas.transform;
            float bottom = menu.InverseTransformPoint(screen.TransformPoint(new Vector3(0f, screen.rect.yMin, 0f))).y;
            Vector3 first = _menuLines[0].transform.localPosition;
            float room = bottom - _menuStep.y * 0.35f - first.y; // downwards, as the step
            Vector3 step = new Vector3(0f, Mathf.Max(_menuStep.y, room / (_menuLines.Length - 1)), 0f);
            if (step.y >= 0f || Mathf.Abs(_menuLines[1].transform.localPosition.y - first.y - step.y) < 0.01f) return;
            // The fields that hear the mouse get lower with it, or each would cover the edge of the one above.
            float height = _lineHeight * step.y / _menuStep.y;
            for (int i = 0; i < _menuLines.Length; i++)
            {
                _menuLines[i].rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
                _menuLines[i].transform.localPosition = first + step * i;
            }
            foreach (Text line in _itemTexts) line.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            _step = step; // the panel stands over it, line for line
        }

        /// <summary>Makes room for a window: menu and panel fade out and stop taking clicks.</summary>
        internal static void HideMenu()
        {
            if (_ts.currentState == TitleScreen.TitleScreenState.Standby)
            {
                // What the game does on "press any button".
                ((Animator)AccessTools.Field(typeof(TitleScreen), "anim").GetValue(_ts)).Play("Menu", -1, 0f);
                _ts.currentState = TitleScreen.TitleScreenState.Menu;
                AccessTools.Method(typeof(TitleScreen), "FadeLogoAndExtra").Invoke(_ts, new object[] { false });
            }
            _netPanelActive = false;
            _editingIp = false;
            _netPanel.SetActive(false);
            FadeOutMenu(_ts);
        }

        /// <summary>Back to the title menu, with "Online" selected.</summary>
        internal static void ShowMenu() => CloseNetPanel(_ts, disconnect: false);

        /// <summary>Starts a game for everybody, by the title menu's own "Two Players" or "Versus".</summary>
        internal static void Start(bool versus)
        {
            _ts.currentMenuIndex = versus ? 2 : 1;
            _ts.ConfirmMenuOption();
        }

        // ── HandleNavigation prefix: drive the panel while open ──────────────

        [HarmonyPatch("HandleNavigation")]
        [HarmonyPrefix]
        static bool HandleNavigationPrefix(TitleScreen __instance)
        {
            if (!_netPanelActive) return true;
            if (SettingsMenu.IsOpen) return false; // it reads the input itself

            if (_editingIp) { HandleIpEditing(); RefreshNetPanel(); return false; }

            RefreshNetPanel();

            if (InputController.GetAnyDeviceDirection(InputDirection.Down)) MoveSelection(+1);
            else if (InputController.GetAnyDeviceDirection(InputDirection.Up)) MoveSelection(-1);

            var confirming = InputController.GetAnyDeviceButtonDown("Confirm");
            if (confirming != null)
            {
                _byController = SettingsMenu.IsController(confirming);
                Confirm();
            }
            else if (InputController.GetAnyDeviceButtonDown("Cancel") != null)
            {
                if (Idle) CloseNetPanel(__instance);
                else      NetManager.Disconnect();
            }
            return false;
        }

        // ── IP edit mode ─────────────────────────────────────────────────────

        static void BeginIpEdit()
        {
            if (!Idle) return;
            _editingIp = true;
            _ipBuffer  = HostIP;
            SoundManager.PlayConfirmAudio();
            if (_byController)
                OnScreenKeyboard.Open(GameController.gameUI.transform, "Join Game", address: true, secret: false, MaxIpLen, IsIpChar, _ipBuffer);
            else GameUI.BroadcastNoticeMessage("Type the address on a keyboard (Steam Deck: Steam+X).");
        }

        static void HandleIpEditing()
        {
            switch (SettingsMenu.ReadTyping(ref _ipBuffer, MaxIpLen, IsIpChar))
            {
                case SettingsMenu.TypingResult.Done:
                    CommitIp();
                    break;
                case SettingsMenu.TypingResult.Cancelled:
                    _editingIp = false; // discard
                    SoundManager.PlayAudio("MenuMove");
                    break;
            }
            if (!_editingIp) OnScreenKeyboard.Close();
        }

        // What an address and a port behind it are made of.
        static bool IsIpChar(char c) => (c >= '0' && c <= '9') || c == '.' || c == ':';

        static void CommitIp()
        {
            if (_ipBuffer.Trim().Length == 0) { _editingIp = false; return; } // empty -> treat as cancel, stay in menu
            string? v = JoinTarget.ReadAddress(_ipBuffer, NetManager.Port, out string why);
            if (v == null)
            {
                // Keep editing, so a typo can be fixed without starting over.
                SoundManager.PlayAudio("MenuError");
                GameUI.BroadcastNoticeMessage(why);
                return;
            }
            _editingIp = false;
            Settings.Set(HostIpSetting, v);     // remembered for next time
            SoundManager.PlayConfirmAudio();
            NetManager.StartClient(v);          // connect to the entered host
            _netIndex = _items.Count - 1;       // focus Cancel while connecting
        }

        // ── Multiplayer settings ─────────────────────────────────────────────

        // Shown on the game's UI canvas, where its own Options window lives.
        static void OpenSettings()
        {
            SoundManager.PlayConfirmAudio();
            _netPanel.SetActive(false);
            SettingsMenu.Open(GameController.gameUI.transform, () =>
            {
                // Null once the title screen itself is gone (the host started while it was open).
                if (_netPanel != null && _netPanelActive) _netPanel.SetActive(true);
            });
        }

        // ── Navigation / confirm over the item list ──────────────────────────

        static void MoveSelection(int dir)
        {
            int n = _items.Count;
            for (int s = 1; s <= n; s++)
            {
                int idx = ((_netIndex + dir * s) % n + n) % n;
                if (_items[idx].Selectable()) { _netIndex = idx; SoundManager.PlayAudio("MenuMove"); return; }
            }
        }

        static void Confirm()
        {
            if (_netIndex < 0 || _netIndex >= _items.Count) return;
            var item = _items[_netIndex];
            if (!item.Selectable()) return;
            item.OnConfirm();
            // Snap focus to the always-available last item (Back/Cancel) when the
            // action (host/join) made its own item unavailable.
            if (!item.Selectable()) _netIndex = _items.Count - 1;
            RefreshNetPanel();
        }

        // ── Open / close / render ────────────────────────────────────────────

        static void OpenNetPanel(TitleScreen ts)
        {
            _netPanelActive = true;
            _editingIp = false;
            _netIndex = 0;

            FadeOutMenu(ts);

            _netPanel.SetActive(true);
            RefreshNetPanel();
        }

        static void FadeOutMenu(TitleScreen ts)
        {
            var logoImage = (Image)AccessTools.Field(typeof(TitleScreen), "logoImage").GetValue(ts);
            var menuTexts = (Text[])AccessTools.Field(typeof(TitleScreen), "menuTextOpts").GetValue(ts);
            logoImage.CrossFadeAlpha(0f, 0.3f, ignoreTimeScale: false);
            foreach (Text t in menuTexts) t.CrossFadeAlpha(0f, 0.3f, ignoreTimeScale: false);
            SetMenuRaycastable(menuTexts, false);
        }

        static void CloseNetPanel(TitleScreen ts, bool disconnect = true)
        {
            if (disconnect) NetManager.Disconnect();
            _netPanelActive = false;
            _editingIp = false;
            _netPanel.SetActive(false);

            var menuTexts = (Text[])AccessTools.Field(typeof(TitleScreen), "menuTextOpts").GetValue(ts);
            SetMenuRaycastable(menuTexts, true);
            ts.Show();
            ts.SelectMenuIndex(OnlineAt, true);
        }

        static void SetMenuRaycastable(Text[] texts, bool on)
        {
            foreach (Text t in texts) t.raycastTarget = on;
        }

        static void RefreshNetPanel()
        {
            // Keep focus on a selectable item.
            if (_netIndex >= _items.Count || !_items[_netIndex].Selectable())
            {
                for (int i = 0; i < _items.Count; i++)
                    if (_items[i].Selectable()) { _netIndex = i; break; }
            }

            int place = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                _itemTexts[i].text = _items[i].Label();
                // A line that is not there leaves no gap.
                _itemTexts[i].transform.localPosition = _firstPlace + _step * place;
                _itemTexts[i].raycastTarget = _itemTexts[i].text.Length > 0;
                if (_itemTexts[i].raycastTarget) place++;
                bool selected = i == _netIndex && _items[i].Selectable();
                _itemTexts[i].color = selected ? Globals.uiSelectedColor : Globals.uiNotSelectedColor;
                _itemTexts[i].fontSize = TextManager.GetAdjustedFontSize(
                    selected ? _enabledFontSize : _disabledFontSize);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // One line the player can choose.
    internal sealed class MenuEntry
    {
        public readonly Func<string> Label;
        public readonly Action OnConfirm;
        public readonly Func<bool> Visible;
        public readonly Func<bool> Enabled; // greyed and skipped when false
        public readonly Func<string>? State; // the label is a name, and this stands behind it

        public MenuEntry(Func<string> label, Action onConfirm, Func<bool>? visible = null, Func<bool>? enabled = null,
                         Func<string>? state = null)
        {
            State = state;
            Label = label;
            OnConfirm = onConfirm;
            Visible = visible ?? (() => true);
            Enabled = enabled ?? (() => true);
        }
    }

    /// <summary>
    /// The window on the title screen for everything that has to do with a session: connecting, the
    /// lobby (who is in, latency, ready), the friends to invite, the line for Steam, reconnecting, and why a session ended. It opens and closes
    /// by itself: <see cref="Wanted"/> reads the connection every frame, so it is also right when
    /// a session starts or ends somewhere else. Like SettingsMenu it is made of copies of the game's
    /// Options window.
    /// </summary>
    [ModFeature]
    internal static class LobbyScreen
    {
        internal enum View { None, Connecting, Lobby, Friends, Invites, SteamStart, Reconnecting, Message }

        /// <summary>
        /// Lines other features add to the lobby, between the start lines and the settings. Add them
        /// from Init; Visible decides per frame who sees them (NetManager.IsHost). Room for three.
        /// </summary>
        internal static readonly List<MenuEntry> Extras = new List<MenuEntry>();

        // In the units of the game's Options window (its canvas is 480 x 270).
        private const float Width = 300f;
        private const float LineHeight = 11.5f;
        private const float Top = 22f;
        private const float StatusHeight = 28f;
        private const float StepsHeight = 66f; // of SteamStart
        private const int MaxEntries = 8;  // of the lobby
        private const int MaxLines = InviteList.PageSize + 2; // friends, More Friends, Back
        private const float FriendWidth = Width - 40f;
        private const float SettleSec = 0.4f; // a line that has just become a friend's takes no click yet
        private const float RefreshSec = 0.25f; // at once after a press

        private static readonly Color DisabledColor = new Color(0.72f, 0.75f, 0.76f, 0.25f); // as in SettingsMenu

        private const float NameWidth = 150f;

        private sealed class PlayerRow
        {
            public Text Name = null!, State = null!, Latency = null!;
            public string Whole = ""; // the name before it was fitted
            public int Size;          // of the letters, as the game has them
            public float FittedAt;    // letters are a little wider or narrower at another scale
        }

        private static GameObject? _panel;
        private static Text _status = null!;
        private static GameObject _divider = null!;
        private static readonly List<PlayerRow> _players = new List<PlayerRow>();
        private static readonly List<Text> _lines = new List<Text>();
        private static int _lineSize; // of the letters, as the game has them
        private static readonly MenuEntry?[] _onLine = new MenuEntry?[MaxLines];
        private static readonly float[] _onLineSince = new float[MaxLines];
        private static readonly string?[] _fitted = new string?[MaxLines]; // name and state before they were fitted
        private static readonly float[] _fittedAt = new float[MaxLines];
        private static readonly Dictionary<InviteList.Row, MenuEntry> _friendEntries = new Dictionary<InviteList.Row, MenuEntry>();
        private static readonly Dictionary<ReceivedInvites.Invite, MenuEntry> _inviteEntries = new Dictionary<ReceivedInvites.Invite, MenuEntry>();
        private static float _viewSince;
        private static MenuEntry? _cameFrom; // the line of the lobby that led to the friends
        private static readonly List<MenuEntry> _entries = new List<MenuEntry>(); // the visible ones, top to bottom
        private static MenuEntry? _focus;
        private static View _view;
        private static int _layout = -1;
        private static int _guests;
        private static int _openedFrame = -1, _closedFrame = -1;
        private static bool _failed;
        private static float _nextRefresh;
        private static string? _message;

        // Greyed until somebody has joined.
        private static readonly MenuEntry StartAdventure =
            new MenuEntry(() => "Start Adventure", () => TitleScreenPatch.Start(versus: false), enabled: () => NetManager.IsConnected);
        private static readonly MenuEntry StartVersus =
            new MenuEntry(() => "Start Versus", () => TitleScreenPatch.Start(versus: true), enabled: () => NetManager.IsConnected);
        private static readonly MenuEntry ToggleReady =
            new MenuEntry(() => Lobby.OwnReady ? "Cancel Ready" : "Ready", () => Lobby.SetReady(!Lobby.OwnReady));
        private static readonly MenuEntry OpenSettings = new MenuEntry(() => SettingsMenu.Title, ShowSettings);
        private static readonly MenuEntry LeaveSession =
            new MenuEntry(() => NetManager.IsHost ? "Close Lobby" : "Leave", HostLeftNotice.Leave);
        private static readonly MenuEntry CancelConnecting = new MenuEntry(() => "Cancel", NetManager.Disconnect);
        private static readonly MenuEntry StopReconnecting = new MenuEntry(() => "Stop Trying", ReconnectFlow.Stop);
        private static readonly MenuEntry MoreFriends =
            new MenuEntry(() => $"More Friends ({SteamInvites.OpenList?.Page} of {SteamInvites.OpenList?.Pages})", () => SteamInvites.OpenList?.NextPage());
        private static readonly MenuEntry NotNow = new MenuEntry(() => "Not Now", () => SteamInvites.Received?.Close());
        private static readonly MenuEntry CloseFriends = new MenuEntry(() => "Back", () => SteamInvites.OpenList?.Close());
        private static readonly MenuEntry CopyLine = new MenuEntry(() => SteamStart.CopyLabel, SteamStart.Copy);
        private static readonly MenuEntry CloseSteamStart = new MenuEntry(() => "Back", SteamStart.Close);
        private static readonly MenuEntry CloseMessage = new MenuEntry(() => "Back", ClearMessage);

        /// <summary>True while the window has the title screen's input, and for the rest of the frame it closes in.</summary>
        internal static bool IsOpen => _panel != null || Time.frameCount == _closedFrame;

        /// <summary>What is on display.</summary>
        internal static View Current => _panel != null ? _view : View.None;
#if DEBUG
        internal static bool SaidGettingReady; // for PatchStopCheck
#endif
        internal static string StatusText => _panel != null ? _status.text : "";

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(746, "lobby screen", () => Follow());

        /// <summary>Shown at the title screen, now or once it is back, until the player closes it.</summary>
        internal static void ShowMessage(string text) => _message = text;
        internal static void ClearMessage() => _message = null;

        private static View Wanted()
        {
            if (!TitleScreenPatch.IsQuiet || TitleScreenPatch.InOptions || PumpStages.GoingToTitle) return View.None;
            if (_panel == null && SettingsMenu.IsOpen) return View.None; // opened from the title menu; it has the input
            if (ReconnectFlow.Active) return View.Reconnecting;
            if (NetManager.State == ConnectionState.Idle) return _message != null ? View.Message : SteamInvites.Received != null ? View.Invites
                : SteamStart.IsOpen ? View.SteamStart : View.None;
            if (SteamInvites.OpenList != null) return View.Friends;
            return NetManager.IsHost || NetManager.IsConnected ? View.Lobby : View.Connecting;
        }

        /// <summary>The player is at the title menu itself: nothing is open that a window would take the input from.</summary>
        internal static bool MayOpenByItself =>
            TitleScreenPatch.IsQuiet && !TitleScreenPatch.InOptions && !TitleScreenPatch.InPanel && !PumpStages.GoingToTitle
            && !IsOpen && !SettingsMenu.IsOpen && !ReconnectFlow.Active && NetManager.State == ConnectionState.Idle;

        private static void Follow()
        {
            View wanted = Wanted();
            if (wanted == View.None)
            {
                _failed = false;
                if (_panel != null) Close();
                else _view = View.None;
                return;
            }
            if (_panel == null && (_failed || !Open())) return;
            if (wanted != _view)
            {
                if (wanted == View.Friends) _cameFrom = _focus;
                _focus = _view == View.Friends && wanted == View.Lobby ? _cameFrom : null;
                _friendEntries.Clear();
                _inviteEntries.Clear();
                _viewSince = Time.unscaledTime;
                _view = wanted;
                _nextRefresh = 0f;
                _guests = Lobby.Players().Count;
            }
            if (Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + RefreshSec;
            Refresh();
        }

        private static bool Open()
        {
            try { Build(); }
            catch (Exception e)
            {
                // The title menu stays usable; its panel offers Cancel.
                _failed = true;
                Plugin.Log.LogError($"[Lobby] could not build the window: {e}");
                if (_panel != null) UnityEngine.Object.Destroy(_panel);
                _panel = null;
                return false;
            }
            _view = View.None;
            _openedFrame = Time.frameCount;
            OwnAddresses.Look();
            TitleScreenPatch.HideMenu();
            return true;
        }

        private static void Close()
        {
            // Another level is loading: the player has moved on.
            if (!TitleScreenPatch.IsQuiet && _view == View.Message) ClearMessage();
            SteamInvites.OpenList?.Close(); // not still open when the title screen comes back
            SteamStart.Close();
            _friendEntries.Clear();
            _closedFrame = Time.frameCount;
            UnityEngine.Object.Destroy(_panel);
            _panel = null;
            _view = View.None;
            if (TitleScreenPatch.IsQuiet) TitleScreenPatch.ShowMenu();
        }

        // ── Building from the game's Options window ──────────────────────────

        private static void Build()
        {
            Transform options = GameController.optionsMenu.transform;
            Transform parent = GameController.gameUI.transform;

            _players.Clear();
            _lines.Clear();
            _layout = -1;
            _panel = new GameObject("MultiplayerLobby", typeof(RectTransform));
#if DEBUG
            AutoTest.LayoutWatch.Built(_panel, "lobby");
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
            title.GetComponent<Text>().text = "Online";
            Place(title, 0f, 2f, Width, 16f);

            for (int i = 0; i < NetManager.MaxSlots; i++)
                _players.Add(new PlayerRow
                {
                    Name = Label(options, root, TextAnchor.MiddleLeft),
                    State = Label(options, root, TextAnchor.MiddleLeft),
                    Latency = Label(options, root, TextAnchor.MiddleRight),
                });
            _status = Label(options, root, TextAnchor.MiddleCenter);
            _status.horizontalOverflow = HorizontalWrapMode.Wrap;
            _divider = Copy(options, "Title/Border", root);
            for (int i = 0; i < MaxLines; i++)
            {
                _lines.Add(Line(options, root, i));
                _onLine[i] = null;
                _fitted[i] = null;
            }
            _lineSize = _lines[0].fontSize;

            // Same place and size on screen as the Options window.
            var rect = (RectTransform)root;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            float parentScale = parent.lossyScale.x;
            rect.localScale = Vector3.one * (parentScale > 0f ? options.lossyScale.x / parentScale : 1f);
            rect.position = options.position;

            _panel.AddComponent<Driver>();
            _panel.SetActive(true);
        }

        private static Text Label(Transform options, Transform root, TextAnchor alignment)
        {
            var text = Copy(options, "BackText", root).GetComponent<Text>();
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.supportRichText = false; // names are shown as typed
            text.raycastTarget = false;
            text.color = Globals.uiNotSelectedColor;
            text.text = "";
            return text;
        }

        private static Text Line(Transform options, Transform root, int index)
        {
            var text = Copy(options, "BackText", root).GetComponent<Text>();
            text.raycastTarget = true;
            text.supportRichText = false; // friends' names are shown as typed
            var trigger = text.gameObject.AddComponent<EventTrigger>();
            HoverLine.Add(text.gameObject, () => Focus(index));
            var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
            click.callback.AddListener(data =>
            {
                if (((PointerEventData)data).button != PointerEventData.InputButton.Left) return;
                if ((_view == View.Friends || _view == View.Invites) && Time.unscaledTime - _onLineSince[index] < SettleSec) return;
                Focus(index);
                if (index < _entries.Count && _entries[index] == _focus) Confirm();
            });
            trigger.triggers.Add(click);
            return text;
        }

        private static GameObject Copy(Transform options, string path, Transform parent)
        {
            var source = options.Find(path);
            if (source == null) throw new InvalidOperationException($"the game's Options window has no '{path}'");
            var go = UnityEngine.Object.Instantiate(source.gameObject, parent, false);
            // The copies still point at the Options window.
            foreach (var trigger in go.GetComponentsInChildren<EventTrigger>(true)) UnityEngine.Object.DestroyImmediate(trigger);
            foreach (var button in go.GetComponentsInChildren<Selectable>(true)) UnityEngine.Object.DestroyImmediate(button);
            go.SetActive(true);
            return go;
        }

        // Position from the window's top left corner.
        private static void Place(GameObject go, float x, float y, float width, float height)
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
        }

        private static void Tick()
        {
            if (_panel == null || _entries.Count == 0 || Time.frameCount == _openedFrame) return;
            if (SettingsMenu.IsOpen || !TitleScreenPatch.IsQuiet) return;

            // It opened by itself: a press that was meant for the title menu must not answer it.
            if (_view == View.Invites && Time.unscaledTime - _viewSince < SettleSec) return;

            if (InputController.GetAnyDeviceDirection(InputDirection.Down, true)) MoveFocus(+1);
            else if (InputController.GetAnyDeviceDirection(InputDirection.Up, true)) MoveFocus(-1);

            if (InputController.GetAnyDeviceButtonDown("Confirm") != null) Confirm();
            else if (InputController.GetAnyDeviceButtonDown("Cancel") != null) Cancel();
        }

        private static void MoveFocus(int direction)
        {
            int at = _entries.IndexOf(_focus!);
            for (int step = 1; step <= _entries.Count; step++)
            {
                int index = ((at + direction * step) % _entries.Count + _entries.Count) % _entries.Count;
                if (!_entries[index].Enabled()) continue;
                Focus(index);
                return;
            }
        }

        private static void Focus(int index)
        {
            if (index >= _entries.Count || _entries[index] == _focus || !_entries[index].Enabled()) return;
            _focus = _entries[index];
            _nextRefresh = 0f;
            SoundManager.PlayAudio("MenuMove", 1f, true);
        }

        // The last line always leads out. In the lobby that ends the game for this player or for
        // everybody, so there Cancel only goes to it and a second press is needed.
        private static void Cancel()
        {
            int last = _entries.Count - 1;
            if (_view == View.Lobby && _entries[last] != _focus) Focus(last);
            else
            {
                _focus = _entries[last];
                Confirm();
            }
        }

        // ── Actions (also driven by the lobby tests) ─────────────────────────

        /// <summary>Chooses the line with this label. False if it is not there or greyed.</summary>
        internal static bool Choose(string label)
        {
            if (_panel == null) return false;
            foreach (var entry in _entries)
            {
                if (entry.Label() != label || !entry.Enabled()) continue;
                _focus = entry;
                Confirm();
                return true;
            }
            return false;
        }

        private static void Confirm()
        {
            _nextRefresh = 0f;
            if (_focus == null || !_focus.Enabled())
            {
                SoundManager.PlayAudio("MenuError");
                return;
            }
            // Starting makes the title menu's own sound.
            if (_focus != StartAdventure && _focus != StartVersus) SoundManager.PlayConfirmAudio();
            _focus.OnConfirm();
        }

        private static void ShowSettings()
        {
            GameObject panel = _panel!;
            panel.SetActive(false);
            SettingsMenu.Open(GameController.gameUI.transform, () => { if (panel != null) panel.SetActive(true); });
        }

        // ── Drawing ──────────────────────────────────────────────────────────

        private static void CollectEntries()
        {
            _entries.Clear();
            switch (_view)
            {
                case View.Connecting: _entries.Add(CancelConnecting); return;
                case View.Reconnecting: _entries.Add(StopReconnecting); return;
                case View.Message: _entries.Add(CloseMessage); return;
                case View.Friends: CollectFriends(); return;
                case View.Invites: CollectInvites(); return;
                case View.SteamStart: _entries.Add(CopyLine); _entries.Add(CloseSteamStart); return;
            }
            if (NetManager.IsHost)
            {
                _entries.Add(StartAdventure);
                _entries.Add(StartVersus);
            }
            else if (!Lobby.HostPlaying) _entries.Add(ToggleReady);
            foreach (var extra in Extras)
                if (extra.Visible() && _entries.Count < MaxEntries - 2) _entries.Add(extra);
            _entries.Add(OpenSettings);
            _entries.Add(LeaveSession);
        }

        // The same line for an invite as long as it is there, so the focus stays on it when another one comes.
        private static void CollectInvites()
        {
            var received = SteamInvites.Received;
            if (received != null)
                foreach (var one in received.All)
                {
                    var invite = one;
                    if (!_inviteEntries.TryGetValue(invite, out var entry))
                        _inviteEntries[invite] = entry = new MenuEntry(() => received.LabelOf(invite), () => SteamInvites.Accept(invite), state: () => "");
                    _entries.Add(entry);
                }
            _entries.Add(NotNow);
        }

        private static void CollectFriends()
        {
            var list = SteamInvites.OpenList;
            if (list != null)
            {
                list.Refresh();
                foreach (var one in list.Shown())
                {
                    var row = one;
                    if (!_friendEntries.TryGetValue(row, out var entry))
                        _friendEntries[row] = entry = new MenuEntry(() => row.Name, () => SteamInvites.OpenList?.Invite(row),
                            state: () => SteamInvites.OpenList?.StateOf(row) ?? "");
                    _entries.Add(entry);
                }
                if (list.Pages > 1) _entries.Add(MoreFriends);
            }
            _entries.Add(CloseFriends);
        }

        private static void Refresh()
        {
            CollectEntries();
            if (_focus == null || !_entries.Contains(_focus) || !_focus.Enabled())
                _focus = _entries.Find(entry => entry.Enabled());

            var players = _view == View.Lobby ? Lobby.Players() : new List<LobbyPlayer>();
            if (_view == View.Lobby && players.Count > _guests) SoundManager.PlayAudio("MenuMove");
            _guests = players.Count;

            Arrange(players.Count);
            for (int i = 0; i < players.Count; i++) Draw(_players[i], players[i]);
            _status.text = Status(players);
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_onLine[i] != _entries[i])
                {
                    _onLine[i] = _entries[i];
                    _onLineSince[i] = Time.unscaledTime;
                }
                Write(i, _entries[i]);
                _lines[i].color = !_entries[i].Enabled() ? DisabledColor
                    : _entries[i] == _focus ? Globals.uiSelectedColor : Globals.uiNotSelectedColor;
            }
        }

        // A friend's name may be wider than the window; what stands behind it is always there whole.
        private static void Write(int at, MenuEntry entry)
        {
            Text line = _lines[at];
            string state = entry.State?.Invoke() ?? "", label = entry.Label();
            if (state.Length > 0) state = " - " + state;
            if (entry.State == null)
            {
                line.fontSize = _lineSize;
                line.text = label;
                _fitted[at] = null;
                return;
            }
            string whole = label + state;
            if (_fitted[at] == whole && _fittedAt[at] == line.pixelsPerUnit) return;
            _fitted[at] = whole;
            _fittedAt[at] = line.pixelsPerUnit;
            string name = NameFit.Fit(label, _lineSize, _lineSize * 2 / 3, FriendWidth,
                (text, size) => LineWidth.Of(line, text + state, size), out int fitted);
            line.fontSize = fitted;
            line.text = name + state;
        }

        // Only when the number of lines or the kind of window has changed.
        private static void Arrange(int players)
        {
            bool steps = _view == View.SteamStart;
            int layout = (steps ? 1000 : 0) + players * 100 + _entries.Count;
            if (layout == _layout) return;
            _layout = layout;

            float y = Top;
            for (int i = 0; i < _players.Count; i++)
            {
                bool used = i < players;
                PlayerRow row = _players[i];
                row.Name.gameObject.SetActive(used);
                row.State.gameObject.SetActive(used);
                row.Latency.gameObject.SetActive(used);
                if (!used) continue;
                Place(row.Name.gameObject, 20f, y, NameWidth, LineHeight);
                Place(row.State.gameObject, 175f, y, 60f, LineHeight);
                Place(row.Latency.gameObject, 235f, y, 45f, LineHeight);
                y += LineHeight;
            }
            y += 2f;
            float height = steps ? StepsHeight : StatusHeight;
            Place(_status.gameObject, 10f, y, Width - 20f, height);
            y += height + 2f;
            Place(_divider, 15f, y, Width - 30f, 0.8f);
            y += 5f;
            for (int i = 0; i < _lines.Count; i++)
            {
                bool used = i < _entries.Count;
                _lines[i].gameObject.SetActive(used);
                if (!used) continue;
                Place(_lines[i].gameObject, 0f, y, Width, LineHeight);
                y += LineHeight;
            }
            ((RectTransform)_panel!.transform).sizeDelta = new Vector2(Width, y + 5f);
        }

        // A name may have 32 wide letters: they lay on "Host", "Not Ready" and the latency.
        private static void FitName(PlayerRow row, string name)
        {
            if (row.Whole == name && row.FittedAt == row.Name.pixelsPerUnit) return;
            if (row.Size == 0) row.Size = row.Name.fontSize;
            row.Whole = name;
            row.FittedAt = row.Name.pixelsPerUnit;
            row.Name.text = NameFit.Fit(name, row.Size, row.Size * 2 / 3, NameWidth, (text, size) => LineWidth.Of(row.Name, text, size), out int fitted);
            row.Name.fontSize = fitted;
        }

#if DEBUG
        /// <summary>For names-wide: how many players are listed, and the names that are wider than their place.</summary>
        internal static int Listed(out string tooWide)
        {
            tooWide = "";
            int rows = 0;
            if (_panel == null || _view != View.Lobby) return 0;
            foreach (var row in _players)
            {
                if (!row.Name.gameObject.activeInHierarchy || row.Name.text.Length == 0) continue;
                rows++;
                float width = LineWidth.Of(row.Name, row.Name.text, row.Name.fontSize);
                if (width > NameWidth + 1f) tooWide += $"\"{row.Name.text}\" {width:F0} of {NameWidth:F0}; ";
            }
            return rows;
        }
#endif

        private static void Draw(PlayerRow row, LobbyPlayer player)
        {
            bool own = player.Slot == (NetManager.IsHost ? 0 : NetManager.OwnSlot);
            FitName(row, PlayerNames.Of(player.Slot));
            row.State.text = player.Slot == 0 ? "Host" : player.Away ? "Away" : player.Ready ? "Ready" : "Not Ready";
            row.Latency.text = player.RttMs >= 0 ? player.RttMs + " ms" : "";
            row.Name.color = own ? Globals.uiSelectedColor : Globals.uiNotSelectedColor;
            row.State.color = player.Ready ? Globals.uiSelectedColor : Globals.uiNotSelectedColor;
        }

        internal static string WaitingText(bool canInvite, string addresses, string? trouble = null) =>
            (trouble != null ? trouble : canInvite ? "Invite friends, or give them your address." : "Waiting for friends. They need your address.") + "\n"
            + (addresses.Length > 0 ? addresses : $"The README says how to find it. Port: {NetManager.Port}.");

        private static string Seconds(int count) => count == 1 ? "1 second" : count + " seconds";

        private static string Status(List<LobbyPlayer> players)
        {
            switch (_view)
            {
                case View.Connecting:
                    if (!NetManager.WaitsToDial) return "Connecting to the host...";
#if DEBUG
                    SaidGettingReady = true;
#endif
                    return $"Getting the game ready... {Plugin.ReadyPercent} %";
                case View.Reconnecting: return $"Connection lost. Reconnecting...\n{Seconds(ReconnectFlow.SecondsLeft)} left";
                case View.Message: return _message ?? "";
                case View.Friends: return SteamInvites.OpenList?.Status ?? "";
                case View.Invites: return SteamInvites.Received?.Status ?? "";
                case View.SteamStart: return SteamStart.Status;
            }
            if (!NetManager.IsHost)
            {
                if (Lobby.HostPlaying) return "The host is already playing.\nYou will join in the next level at the latest.";
                return Lobby.OwnReady ? "Waiting for the host to start." : "Choose Ready when you want to start.";
            }
            if (!NetManager.IsConnected)
                return WaitingText(SteamInvites.CanInvite, OwnAddresses.Text, SteamInvites.Trouble);
            foreach (var player in players)
                if (player.Slot != 0 && !player.Ready && !player.Away) return "Not everyone is ready yet. You can start anyway.";
            return "Everyone is ready.";
        }
    }
}

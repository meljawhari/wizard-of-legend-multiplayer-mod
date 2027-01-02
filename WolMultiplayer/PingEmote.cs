using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Rewired;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    /// <summary>
    /// A wordless "look here" mark and four expressions for the other players.
    /// Middle mouse button, T or a click of the left stick: released quickly it marks the spot,
    /// held it opens a small wheel. The keys 1 to 4 send an expression directly. An input the
    /// game has bound to anything is left to the game.
    /// </summary>
    [ModFeature]
    internal static class PingEmote
    {
        private const byte SettingId = 16;
        private const KeyCode MarkKey = KeyCode.T;
        private const int MiddleButton = 2;
        private const float WheelAfterSec = 0.3f;
        private const float MarkerSec = 4f;
        private const float EmoteSec = 2.5f;
        private const float StickDeadZone = 0.5f;
        private const float StickReach = 5f; // world units from the wizard, right stick pushed
        private const float AimReach = 4f;   // otherwise: this far ahead

        private static readonly RateLimit _sendLimit = new RateLimit(3, 1.2f);
        // The host's own guard against a changed guest. A little wider than the sender's, so that
        // messages bunched up by the network are not lost.
        private static readonly RateLimit[] _hostLimit = new RateLimit[NetManager.MaxSlots];

        internal struct Shown
        {
            public float Until;   // unscaled time; 0 = nothing
            public byte Kind;
            public Vector2 At;    // markers only
        }

        internal static readonly Shown[] Markers = new Shown[NetManager.MaxSlots];
        internal static readonly Shown[] Emotes = new Shown[NetManager.MaxSlots];

        private enum Source { None, Key, Mouse, Pad }
        private static Source _source;
        private static Joystick? _pad;
        private static float _pressedAt;
        private static Vector2 _pressedScreen;

        internal static bool WheelOpen { get; private set; }
        internal static bool WheelAtWizard { get; private set; } // a controller has no cursor
        internal static Vector2 WheelCenter { get; private set; }
        internal static int WheelChoice { get; private set; }    // 0 = none, else the kind

        private static PingEmoteHud? _hud;

        private static void Init(ConfigFile cfg)
        {
            Settings.Register(new SettingDef
            {
                Id = SettingId, Section = "Social", Key = "PingAndEmotes", Owner = SettingOwner.Personal,
                Kind = SettingKind.Bool, Default = true,
                Label = "Pings and Emotes",
                Help = "Middle click, T or left stick click marks a spot; hold it or press 1-4 to emote.",
            });
            ResetHostLimits();
            NetManager.Handle(MsgType.PingEmote, OnMessage);
            Pump.Add(115, "pings and emotes", () => Tick());
        }

        private static void OnSessionEnd()
        {
            Clear();
            ResetHostLimits();
        }

        private static void OnSceneLoaded(string scene) => Clear();

        private static void OnPeerLeft(int slot)
        {
            Markers[slot].Until = 0f;
            Emotes[slot].Until = 0f;
        }

        private static void ResetHostLimits()
        {
            for (int i = 0; i < _hostLimit.Length; i++) _hostLimit[i] = new RateLimit(4, 1f);
        }

        private static void Clear()
        {
            Array.Clear(Markers, 0, Markers.Length);
            Array.Clear(Emotes, 0, Emotes.Length);
            CloseWheel();
        }

        private static bool Enabled => Settings.GetBool(SettingId);

        /// <summary>True while a menu, summary or cutscene is up: the same rule as for the arrows.</summary>
        internal static bool Hidden => OffscreenIndicators.Covered(OwnWizard());

        private static Player? OwnWizard()
        {
            var players = GameController.playerScripts;
            int own = InputCapture.LocalSlot;
            return players != null && own >= 0 && own < players.Length ? players[own] : null;
        }

        // ── Input ────────────────────────────────────────────────────────────

        private static void Tick()
        {
            if (_hud != null) _hud.enabled = NetManager.IsConnected;
            if (!NetManager.IsConnected || LoadingScreen.loading || SettingsMenu.IsOpen
                || InputCapture.OwnPlayerInMenu() || !ReInput.isReady || !Enabled)
            {
                CloseWheel();
                return;
            }
            var own = OwnWizard();
            if (own == null)
            {
                CloseWheel();
                return;
            }

            if (_source == Source.None)
            {
                byte emote = EmoteKey(Input.GetKeyDown, Input.GetKey);
                if (emote != 0 && !GameUses(KeyCode.Alpha1 + emote - 1)) Send(emote, Vector2.zero);
                BeginPress();
            }
            else ContinuePress(own);
        }

        /// <summary>The expression whose number key went down this frame, or 0.</summary>
        internal static byte EmoteKey(Func<KeyCode, bool> down, Func<KeyCode, bool> held)
        {
            // Right Ctrl and a digit are the game's own emotes, read past its key bindings.
            if (held(KeyCode.RightControl)) return 0;
            for (int i = 0; i < PingEmoteCodec.EmoteCount; i++)
                if (down(KeyCode.Alpha1 + i)) return (byte)(i + 1);
            return 0;
        }

        private static void BeginPress()
        {
            if (Input.GetKeyDown(MarkKey) && !GameUses(MarkKey)) _source = Source.Key;
            else if (Input.GetMouseButtonDown(MiddleButton) && !GameUsesMiddleButton()) _source = Source.Mouse;
            else
            {
                foreach (var joystick in ReInput.controllers.Joysticks)
                {
                    var click = joystick.GetTemplate<IGamepadTemplate>()?.leftStick.press;
                    if (click == null || !click.justPressed || GameUses(joystick, click)) continue;
                    _source = Source.Pad;
                    _pad = joystick;
                    break;
                }
                if (_source == Source.None) return;
            }
            _pressedAt = Time.unscaledTime;
            _pressedScreen = Input.mousePosition;
        }

        private static void ContinuePress(Player own)
        {
            IGamepadTemplate? pad = _source == Source.Pad && _pad != null && _pad.isConnected ? _pad.GetTemplate<IGamepadTemplate>() : null;
            if (_source == Source.Pad && pad == null)
            {
                CloseWheel(); // unplugged while held
                return;
            }
            bool held = pad != null ? pad.leftStick.press.value
                      : _source == Source.Key ? Input.GetKey(MarkKey)
                      : Input.GetMouseButton(MiddleButton);

            if (!WheelOpen && held && Time.unscaledTime - _pressedAt >= WheelAfterSec)
            {
                WheelOpen = true;
                WheelAtWizard = pad != null;
                WheelCenter = _pressedScreen;
            }
            if (WheelOpen)
            {
                Vector2 push = pad != null
                    ? RightStick(pad)
                    : ((Vector2)Input.mousePosition - _pressedScreen) / (Screen.height * 0.04f);
                if (push.magnitude >= StickDeadZone) WheelChoice = Quarter(push);
                else if (pad == null) WheelChoice = 0; // the mouse came back to the middle: cancel
                // A stick springs back when let go, so its last choice stays. Cancel gets out of that.
            }
            bool cancel = WheelOpen && InputController.GetAnyDeviceButtonDown("Cancel") != null;
            var end = EndOfPress(held, WheelOpen, WheelChoice, cancel);
            if (end == PressEnd.Going) return;
            if (end == PressEnd.Emote) Send((byte)WheelChoice, Vector2.zero);
            else if (end == PressEnd.Mark) Mark(own, pad);
            CloseWheel();
        }

        internal enum PressEnd { Going, Nothing, Mark, Emote }

        /// <summary>What a mark button that is down or was just let go amounts to.</summary>
        internal static PressEnd EndOfPress(bool held, bool wheelOpen, int choice, bool cancel)
        {
            if (wheelOpen && cancel) return PressEnd.Nothing;
            if (held) return PressEnd.Going;
            if (!wheelOpen) return PressEnd.Mark;
            return choice != 0 ? PressEnd.Emote : PressEnd.Nothing;
        }

        // 1 up, 2 right, 3 down, 4 left
        private static int Quarter(Vector2 push)
        {
            if (Mathf.Abs(push.y) >= Mathf.Abs(push.x)) return push.y > 0f ? 1 : 3;
            return push.x > 0f ? 2 : 4;
        }

        private static Vector2 RightStick(IGamepadTemplate pad) =>
            new Vector2(pad.rightStick.horizontal.value, pad.rightStick.vertical.value);

        private static void Mark(Player own, IGamepadTemplate? pad)
        {
            if (pad == null)
            {
                var camera = Camera.main;
                if (camera != null) Send(PingEmoteCodec.Marker, camera.ScreenToWorldPoint(Input.mousePosition));
                return;
            }
            Vector2 stick = RightStick(pad);
            Vector2 offset = stick.magnitude >= StickDeadZone ? stick.normalized * StickReach
                : own.inputDevice != null ? own.inputDevice.GetAimVector() * AimReach
                : Vector2.zero;
            Send(PingEmoteCodec.Marker, (Vector2)PlaceOf(own) + offset);
        }

        /// <summary>Where this player is: at the ghost while the wizard lies dead. The own camera is there too, and the body may be far off.</summary>
        internal static Vector3 PlaceOf(Player wizard)
        {
            var ghost = wizard.IsDead ? Spectate.GhostOf(wizard.playerID) : null;
            return ghost != null ? ghost.transform.position : wizard.transform.position;
        }

        private static void CloseWheel()
        {
            _source = Source.None;
            _pad = null;
            WheelOpen = false;
            WheelChoice = 0;
        }

        // The game lets every key and button be changed, so ask it before reacting to one.
        private static bool GameUses(KeyCode key) =>
            Bound(ControllerType.Keyboard, -1, map => map.keyCode == key);

        private static bool GameUsesMiddleButton()
        {
            var buttons = ReInput.controllers.Mouse.ButtonElementIdentifiers;
            if (buttons.Count <= MiddleButton) return false;
            int id = buttons[MiddleButton].id;
            return Bound(ControllerType.Mouse, -1, map => map.elementIdentifierId == id);
        }

        private static bool GameUses(Joystick joystick, IControllerTemplateButton button)
        {
            var target = button.source?.target;
            if (target == null) return true;
            int id = target.elementIdentifierId;
            return Bound(ControllerType.Joystick, joystick.id, map => map.elementIdentifierId == id);
        }

        private static bool Bound(ControllerType type, int controllerId, Func<ActionElementMap, bool> matches)
        {
            foreach (var player in ReInput.players.AllPlayers)
                foreach (var map in player.controllers.maps.GetAllMaps(type))
                {
                    if (controllerId >= 0 && map.controllerId != controllerId) continue;
                    foreach (var element in map.AllMaps)
                        if (matches(element)) return true;
                }
            return false;
        }

        // ── Sending and receiving ────────────────────────────────────────────

        private static bool Send(byte kind, Vector2 at)
        {
            if (!Enabled || !_sendLimit.TryTake(Time.unscaledTime)) return false;
            int own = InputCapture.LocalSlot;
            NetManager.SendMsg(MsgType.PingEmote, PingEmoteCodec.Encode((byte)own, kind, at.x, at.y));
            Show(own, kind, at);
            return true;
        }

        // The gate has already written the sender's slot into the message on the host.
        private static void OnMessage(int senderSlot, byte[] data)
        {
            if (!PingEmoteCodec.TryDecode(data, out byte slot, out byte kind, out float x, out float y)
                || slot >= NetManager.MaxSlots)
                return;
            if (NetManager.IsHost)
            {
                if (!_hostLimit[senderSlot].TryTake(Time.unscaledTime)) return;
                // Passed on here and not by HostForwards, so that a flood stops at the host.
                // Also when the host has the option off: that hides them for the host only.
                NetManager.SendToAllExcept(NetManager.ConnIdOfSlot(senderSlot), MsgType.PingEmote, data);
            }
            if (!Enabled || LoadingScreen.loading) return;
            Show(slot, kind, new Vector2(x, y));
#if DEBUG
            if (kind == PingEmoteCodec.Marker) DebugMarksFrom[slot]++;
            else DebugEmotesFrom[slot]++;
#endif
        }

        private static void Show(int slot, byte kind, Vector2 at)
        {
            bool marker = kind == PingEmoteCodec.Marker;
            var shown = new Shown { Until = Time.unscaledTime + (marker ? MarkerSec : EmoteSec), Kind = kind, At = at };
            if (marker) Markers[slot] = shown;
            else Emotes[slot] = shown;
            SoundManager.PlayAudio(marker ? "ItemReady" : "BubblePop", 1f, false, -1f, -1f);
            EnsureHud();
        }

        private static void EnsureHud()
        {
            if (_hud != null) return;
            var holder = new GameObject("WolPingEmoteHud");
            UnityEngine.Object.DontDestroyOnLoad(holder);
            _hud = holder.AddComponent<PingEmoteHud>();
        }

#if DEBUG
        internal static readonly int[] DebugMarksFrom = new int[NetManager.MaxSlots];
        internal static readonly int[] DebugEmotesFrom = new int[NetManager.MaxSlots];
        internal static int DebugDrawnFrames;

        internal static bool DebugSend(byte kind, Vector2 at) => Send(kind, at);

        // What a changed guest could do: no limit on the sending side.
        internal static void DebugFlood(int count)
        {
            var data = PingEmoteCodec.Encode((byte)InputCapture.LocalSlot, 1, 0f, 0f);
            Show(InputCapture.LocalSlot, 1, Vector2.zero);
            for (int i = 0; i < count; i++) NetManager.SendMsg(MsgType.PingEmote, data);
        }
#endif
    }

    // Draws the marks, the expressions and the wheel as small pixel pictures, like the game's own.
    internal sealed class PingEmoteHud : MonoBehaviour
    {
        private const float EmoteHeight = 3.5f; // above the "Paused" label and names
        private const float FadeSec = 0.5f;
        private const float WheelReach = 22f; // from its middle to the middle of an expression

        // Index = kind: the mark, then the expressions "!", "?", heart, smile.
        private static readonly string[][] Art =
        {
            new[] { "..###..", "..###..", "..###..", "#######", ".#####.", "..###..", "...#..." },
            new[] { "..###..", "..###..", "..###..", "..###..", ".......", "..###..", "..###.." },
            new[] { ".#####.", "##...##", "....##.", "...##..", ".......", "...##..", "...##.." },
            new[] { ".##.##.", "#######", "#######", "#######", ".#####.", "..###..", "...#..." },
            new[] { ".##.##.", ".##.##.", ".......", "#.....#", "#.....#", ".#...#.", "..###.." },
        };

        private static readonly Color Cream = new Color(0.96f, 0.93f, 0.84f);
        private static readonly Color[] SlotColors =
        {
            new Color(0.45f, 0.75f, 1f), new Color(1f, 0.45f, 0.4f),
            new Color(0.55f, 0.9f, 0.45f), new Color(1f, 0.85f, 0.35f),
        };

        private Texture2D[]? _pictures;
        private readonly TagStack _clear = new TagStack(NetManager.MaxSlots); // names, then expressions

#if DEBUG
        private static readonly List<Rect> _expressions = new List<Rect>(), _usual = new List<Rect>(); // of this frame: where they are, and where they are without a name
        internal static int ExpressionsOnTags; // must stay 0
        internal static int ExpressionsInTheWay; // would have been on a name at their usual place
        internal static readonly Vector3?[] DebugOver = new Vector3?[NetManager.MaxSlots]; // where the player was over whom one was drawn last

        private static readonly List<ScreenBox> _namesFirst = new List<ScreenBox>(); // of this frame, drawn before its expressions
        private static int _placedIn = -1, _namesIn = -1; // the frame of the expressions, and of the names in that list
        internal static int NamesCameFirst; // so many frames

        // Names may be drawn before the expressions of their frame, whatever GUI.depth says: so it was in 1861 pictures of ping-emote 2026-12-31_16-52-21. Their places are the same either way
        // (OffscreenIndicators.PlaceAll, once a frame), so a name that comes first waits here for them. It was compared with the expressions of the frame before, and one that had just moved lay on such a one.
        internal static void DebugCompare(ScreenBox tag)
        {
            if (_placedIn != Time.frameCount)
            {
                if (_namesIn != Time.frameCount) _namesFirst.Clear();
                _namesIn = Time.frameCount;
                _namesFirst.Add(tag);
                return;
            }
            Compare(tag);
        }

        private static void CompareNamesThatCameFirst()
        {
            if (_namesIn != Time.frameCount) return;
            NamesCameFirst++;
            foreach (ScreenBox tag in _namesFirst) Compare(tag);
        }

        private static void Compare(ScreenBox tag)
        {
            foreach (Rect one in _expressions)
                if (IsOn(one, tag)) ExpressionsOnTags++;
            foreach (Rect one in _usual)
                if (IsOn(one, tag)) ExpressionsInTheWay++;
        }

        private static bool IsOn(Rect one, ScreenBox tag)
        {
            const float Seen = 2f;
            return Mathf.Min(one.xMax, tag.Right) - Mathf.Max(one.xMin, tag.Left) > Seen
                && Mathf.Min(one.yMax, tag.Bottom) - Mathf.Max(one.yMin, tag.Top) > Seen;
        }
#endif

        private void Awake() => useGUILayout = false;

        private void OnGUI()
        {
            GUI.depth = 1; // meant to be behind the names; nothing may rely on it (DebugCompare)
            if (Event.current.type != EventType.Repaint || PingEmote.Hidden) return;
            var camera = Camera.main;
            var players = GameController.playerScripts;
            if (camera == null || players == null) return;
            _pictures ??= BuildPictures();
            _clear.Clear();
            var tags = OffscreenIndicators.TagsOf(camera);
            OffscreenIndicators.ReserveScreen(camera, _clear, 10 * (int)Pixel);
            for (int i = 0; tags != null && i < tags.Count; i++) _clear.Reserve(tags[i]);
#if DEBUG
            _expressions.Clear();
            _usual.Clear();
            _placedIn = Time.frameCount;
#endif

            float pixel = Pixel;
            float now = Time.unscaledTime;
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
            {
                var mark = PingEmote.Markers[slot];
                if (mark.Until > now)
                {
                    PlacedMark placed = PlaceMark(camera, slot, mark.At);
                    Vector2 at = placed.Middle + placed.Hop * Mathf.Round(Mathf.Abs(Mathf.Sin(now * 5f)) * MarkHops) * pixel;
                    if (!Hidden(0, at, pixel * 2f))
                    {
                        Matrix4x4 upright = GUI.matrix;
                        if (placed.Turn != 0f) GUIUtility.RotateAroundPivot(placed.Turn, at);
                        Draw(0, at, pixel * 2f, SlotColors[slot], (mark.Until - now) / FadeSec);
#if DEBUG
                        AutoTest.PointingWatch.Mark(slot, mark.At, at, GUI.matrix, 9f * pixel);
                        if (placed.Turn == 0f) Watch("mark", slot, 0, at, pixel * 2f);
                        else AutoTest.LayoutWatch.Drew("mark", slot, new Rect(at.x - TurnedReach * pixel, at.y - TurnedReach * pixel, 2f * TurnedReach * pixel, 2f * TurnedReach * pixel));
#endif
                        GUI.matrix = upright;
                    }
                }
                var emote = PingEmote.Emotes[slot];
                if (emote.Until > now && slot < players.Length && players[slot] != null)
                {
                    float halfWide = _pictures[emote.Kind].width * pixel, halfHigh = _pictures[emote.Kind].height * pixel;
                    // All of it stays on the screen, as names do. One of a friend out of sight is at the edge.
                    Vector2 at = Inside(ToGui(camera, PingEmote.PlaceOf(players[slot]) + Vector3.up * EmoteHeight), halfWide, halfHigh, halfHigh);
#if DEBUG
                    var usual = new Rect(at.x - halfWide, at.y - halfHigh, 2f * halfWide, 2f * halfHigh);
#endif
                    // A name that made room for another one may be up there.
                    at.y -= _clear.Place(slot, at.x - halfWide, at.x + halfWide, at.y - halfHigh, at.y + halfHigh, 2f * pixel);
                    if (Hidden(emote.Kind, at, pixel * 2f)) continue;
#if DEBUG
                    _usual.Add(usual);
                    _expressions.Add(new Rect(at.x - halfWide, at.y - halfHigh, 2f * halfWide, 2f * halfHigh));
#endif
                    Draw(emote.Kind, at, pixel * 2f, Cream, (emote.Until - now) / FadeSec);
#if DEBUG
                    DebugOver[slot] = PingEmote.PlaceOf(players[slot]);
                    Watch("emote", slot, emote.Kind, at, pixel * 2f);
#endif
                }
            }
            if (PingEmote.WheelOpen) DrawWheel(camera, players, pixel);
#if DEBUG
            PingEmote.DebugDrawnFrames++;
            CompareNamesThatCameFirst();
#endif
        }

        private const float MarkAbove = 6f, MarkHops = 3f; // over its spot, and how much further up it goes

        private static float Pixel => Mathf.Max(2, Mathf.RoundToInt(Screen.height / 360f));

        private const float MarkReach = 9f;     // from its middle to the end of its picture
        private const float TurnedReach = 10.5f; // the same with the picture turned
        private static readonly bool[] _turned = new bool[NetManager.MaxSlots]; // in the picture before

        private struct PlacedMark { public Vector2 Middle, Hop; public float Turn; }

        // Over its spot the picture, an arrow, points down at it. At the edge of the screen, or beside something that is in its way, it is turned to where the spot
        // really is: pointing down there it showed a place at which nobody had pointed.
        private static PlacedMark PlaceMark(Camera camera, int slot, Vector2 spot)
        {
            Vector2 middle = MarkedSpot(camera, spot) + new Vector2(0f, -MarkAbove * Pixel), shows = ToGui(camera, spot);
            float turn = PointsTo.Mark(middle.x, middle.y, shows.x, shows.y, MarkReach * Pixel, ref _turned[slot]);
            return new PlacedMark { Middle = middle, Turn = turn, Hop = _turned[slot] ? (middle - shows).normalized : new Vector2(0f, -1f) };
        }

        // A spot outside the view stays at the screen's edge. The mark is above it and hops.
        // One under the score of versus or the connection display is shown beside it, one under a line of words below that.
        private static Vector2 MarkedSpot(Camera camera, Vector2 spot)
        {
            Vector2 at = Inside(ToGui(camera, spot), 11f * Pixel, (MarkAbove + MarkHops + 10f) * Pixel, 10f * Pixel);
            var mark = new ScreenBox(at.x - 11f * Pixel, at.y - (MarkAbove + MarkHops + 10f) * Pixel, at.x + 11f * Pixel, at.y + 10f * Pixel);
            float left = mark.Left, top = mark.Top;
            ScreenEdge.Beside(ref mark, ConnectionHud.Box, Screen.width);
            ScreenEdge.BesideAll(ref mark, VersusScreen.Scores, Screen.width);
            ScreenEdge.Under(ref mark, OffscreenIndicators.Notice());
            ScreenEdge.Under(ref mark, VersusScreen.Prompt);
            ScreenEdge.BesideAll(ref mark, VersusScreen.Scores, Screen.width); // further down is another row
            return at + new Vector2(mark.Left - left, mark.Top - top);
        }

        private static Vector2 Inside(Vector2 at, float side, float above, float below) =>
            new Vector2(ScreenEdge.Inside(Screen.width, at.x, side), ScreenEdge.Inside(Screen.height, at.y, above, below));

        /// <summary>A mark has to stay at its spot, so names, arrows and expressions go around it, and around all of its hop.</summary>
        internal static void AddMarks(Camera camera, List<ScreenBox> boxes)
        {
            for (int slot = 0; slot < PingEmote.Markers.Length; slot++)
            {
                var mark = PingEmote.Markers[slot];
                if (mark.Until <= Time.unscaledTime) continue;
                PlacedMark placed = PlaceMark(camera, slot, mark.At);
                Vector2 low = placed.Middle, high = placed.Middle + placed.Hop * MarkHops * Pixel;
                float half = (placed.Turn == 0f ? MarkReach : TurnedReach) * Pixel;
                boxes.Add(new ScreenBox(Mathf.Min(low.x, high.x) - half, Mathf.Min(low.y, high.y) - half, Mathf.Max(low.x, high.x) + half, Mathf.Max(low.y, high.y) + half));
            }
        }

        private void DrawWheel(Camera camera, Player[] players, float pixel)
        {
            Vector2 center;
            if (PingEmote.WheelAtWizard)
            {
                int own = InputCapture.LocalSlot;
                if (own < 0 || own >= players.Length || players[own] == null) return;
                center = ToGui(camera, PingEmote.PlaceOf(players[own]) + Vector3.up);
            }
            else center = new Vector2(PingEmote.WheelCenter.x, Screen.height - PingEmote.WheelCenter.y);
            float room = (WheelReach + 14f) * pixel; // the picked one is larger
            center = Inside(center, room, room, room);

            for (int kind = 1; kind <= PingEmoteCodec.EmoteCount; kind++)
            {
                Vector2 toward = kind == 1 ? new Vector2(0f, -1f) : kind == 2 ? new Vector2(1f, 0f)
                               : kind == 3 ? new Vector2(0f, 1f) : new Vector2(-1f, 0f);
                bool picked = kind == PingEmote.WheelChoice;
                Draw(kind, center + toward * WheelReach * pixel, pixel * (picked ? 3f : 2f),
                     picked ? SlotColors[3] : Cream, picked ? 1f : 0.75f);
#if DEBUG
                Watch("wheel", kind, kind, center + toward * WheelReach * pixel, pixel * (picked ? 3f : 2f));
#endif
            }
        }

        // Under the own open equipment.
        private bool Hidden(int picture, Vector2 center, float pixel)
        {
            float halfWide = _pictures![picture].width * pixel / 2f, halfHigh = _pictures[picture].height * pixel / 2f;
            return EquipmentPanel.Hides(new ScreenBox(center.x - halfWide, center.y - halfHigh, center.x + halfWide, center.y + halfHigh));
        }

        private static Vector2 ToGui(Camera camera, Vector3 world)
        {
            Vector3 screen = camera.WorldToScreenPoint(world);
            return new Vector2(screen.x, Screen.height - screen.y);
        }

#if DEBUG
        // The wheel is numbered by what it offers, not by player.
        private void Watch(string kind, int slot, int picture, Vector2 center, float pixel)
        {
            var texture = _pictures![picture];
            float width = texture.width * pixel, height = texture.height * pixel;
            AutoTest.LayoutWatch.Drew(kind, kind == "wheel" ? -1 - slot : slot, new Rect(center.x - width / 2f, center.y - height / 2f, width, height));
        }
#endif

        private void Draw(int picture, Vector2 center, float pixel, Color color, float alpha)
        {
            var texture = _pictures![picture];
            float width = texture.width * pixel, height = texture.height * pixel;
            color.a = Mathf.Clamp01(alpha);
            var before = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(Mathf.Round(center.x - width / 2f), Mathf.Round(center.y - height / 2f), width, height),
                            texture);
            GUI.color = before;
        }

        // White shapes with a black rim: tinting colours the shape and leaves the rim black.
        private static Texture2D[] BuildPictures()
        {
            var pictures = new Texture2D[Art.Length];
            for (int i = 0; i < Art.Length; i++)
            {
                var rows = Art[i];
                int width = rows[0].Length + 2, height = rows.Length + 2;
                var texture = new Texture2D(width, height, TextureFormat.ARGB32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                };
                for (int x = 0; x < width; x++)
                    for (int y = 0; y < height; y++)
                    {
                        Color pixel = Color.clear;
                        if (Filled(rows, x - 1, y - 1)) pixel = Color.white;
                        else
                            for (int dx = -1; dx <= 1; dx++)
                                for (int dy = -1; dy <= 1; dy++)
                                    if (Filled(rows, x - 1 + dx, y - 1 + dy)) pixel = Color.black;
                        texture.SetPixel(x, height - 1 - y, pixel); // textures count rows from the bottom
                    }
                texture.Apply();
                pictures[i] = texture;
            }
            return pictures;
        }

        private static bool Filled(string[] rows, int x, int y) =>
            y >= 0 && y < rows.Length && x >= 0 && x < rows[y].Length && rows[y][x] == '#';
    }
}

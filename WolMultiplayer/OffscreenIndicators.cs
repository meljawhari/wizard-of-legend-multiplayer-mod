using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Names and health of the other wizards: above each one that is on screen, and as an arrow at
    // the screen edge for each one that is not. Nothing is drawn while a menu or cutscene is up.
    [ModFeature]
    internal sealed class OffscreenIndicators : MonoBehaviour
    {
        private const byte ArrowSetting = 12;
        private const byte HealthSetting = 13;

        private const float BodyHeight = 0.75f;   // the point that has to be on screen
        private const float TagHeight = 2.4f;
        private const float PausedHeight = 2.75f; // PauseHud's "Paused" sits here, as the game's own prompts do
        private const float PausedLine = 1.2f;    // its height, in font sizes
        private const float FallenHeight = 1f;    // just above a body on the floor
        private const float NameRefreshSec = 0.5f;
        private static readonly bool[] FallenFirst = { true, false };

        // In art pixels; one art pixel is as large as one of the name font's.
        private const int ArrowSize = 7;
        private const int BarWidth = 24;
        private const int BarHeight = 4;
        private const int Gap = 1;
        internal const int Room = 4;      // a raised tag comes down again with this much to spare
        private const int PausedWidth = 32;
        private const int EdgeMargin = 6;
        private const float NameRoom = 0.17f; // of the screen's width: as wide as the own health bar

        private static readonly Color TextColor = new Color(0.96f, 0.93f, 0.84f);
        private static readonly Color HealthColor = new Color(0.86f, 0.24f, 0.22f);
        private static readonly Color BarBack = new Color(0.16f, 0.12f, 0.12f);
        private static readonly FieldInfo DeathBackground = AccessTools.Field(typeof(DeathSummaryUI), "bgImage");

#if DEBUG
        internal static bool DrawsTags => _hud != null && _hud._any && Time.frameCount - _hud._placedFrame <= 1;
        internal static int DrawnTags;   // names drawn above wizards
        internal static int DrawnArrows;
        internal static int RaisedTags;  // tags that gave way
        internal static int CoveredTags; // must stay 0
        internal static readonly Dictionary<int, ScreenBox> TagOf = new Dictionary<int, ScreenBox>(); // slot -> its name, as last drawn
        internal static int HeldInTags; // that the side of the screen would have cut
        internal static int CutTags; // by the side of the screen, must stay 0
        internal static int ArrowsOnMoney; // must stay 0
        internal static int ArrowsAboveMoney; // right above it: only the space kept for the bars holds them off
        internal static int ArrowsOnMap;   // must stay 0
        internal static int ArrowsOffMap;  // that would have been on it
        internal static int ArrowsOffRelics; // the same for the own relics
        internal static int ArrowsOffBossBar; // that would have been on the boss's bar, whether or not it gave way

        private static Rect OnScreen(UnityEngine.UI.Graphic part)
        {
            var corners = new Vector3[4];
            part.rectTransform.GetWorldCorners(corners);
            var canvas = part.canvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Vector2 low = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
            Vector2 high = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
            return Rect.MinMaxRect(low.x, Screen.height - high.y, high.x, Screen.height - low.y);
        }
#endif

        private readonly string[] _names = new string[NetManager.MaxSlots]; // as they fit
        private readonly int[] _nameSizes = new int[NetManager.MaxSlots];
        private readonly bool[] _away = new bool[NetManager.MaxSlots];
        private readonly TagStack _stack = new TagStack(NetManager.MaxSlots);
        private readonly List<ScreenBox> _placed = new List<ScreenBox>(NetManager.MaxSlots); // tags, then arrows
        private readonly List<ScreenBox> _taken = new List<ScreenBox>(NetManager.MaxSlots * 2 + 3); // the same and the game's bars, for the arrows
        private readonly GUIContent _content = new GUIContent();
        private static OffscreenIndicators? _hud;
        private struct Sign { public Player Wizard; public int Slot; public ScreenBox Box; public bool Arrow; public Vector2 Way; }
        private readonly List<Sign> _signs = new List<Sign>(NetManager.MaxSlots); // of this frame, names first
        private int _placedFrame = -1;
        private bool _any, _health;
        private float _namesDue;
        private GUIStyle? _style;
        private Texture2D? _arrow;
        private float _pixel;
        private int _fontSize, _fittedFor;

        private static void Init(ConfigFile cfg)
        {
            Settings.Register(new SettingDef
            {
                Id = ArrowSetting, Section = "Players", Key = "OffscreenArrows", Owner = SettingOwner.Personal,
                Kind = SettingKind.Bool, Default = true,
                Label = "Friend Arrows", Help = "An arrow at the screen edge points to anyone who is out of sight.",
            });
            Settings.Register(new SettingDef
            {
                Id = HealthSetting, Section = "Players", Key = "FriendHealth", Owner = SettingOwner.Personal,
                Kind = SettingKind.Bool, Default = true,
                Label = "Friend Health", Help = "A small health bar under the name of each of the others.",
            });
            // Enabled only in a session, like PauseHud, and for a host who is alone while the wizard of a friend waits: OnGUI reads gameplay types, which must not be
            // compiled before the game has loaded its data.
            var hud = BepInEx.Bootstrap.Chainloader.ManagerObject.AddComponent<OffscreenIndicators>();
            hud.enabled = false;
            Pump.Add(745, "friend indicators", () => hud.enabled = NetManager.IsConnected || Departures.AnyWaiting);
        }

        /// <summary>
        /// The names and arrows of this frame, for the expressions above them. Null = none are drawn. Only within OnGUI. The expressions are drawn first, and went
        /// around the names of the frame before: with every jump of a name one of them lay on it for a frame (ping-emote-3p 2026-12-29_17-19-05).
        /// </summary>
        internal static List<ScreenBox>? TagsOf(Camera camera) => _hud != null && _hud.isActiveAndEnabled && _hud.PlaceAll(camera) ? _hud._placed : null;

        private void Awake()
        {
            useGUILayout = false;
            _hud = this;
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            var camera = Camera.main;
            if (camera == null || !PlaceAll(camera)) return;
            foreach (Sign sign in _signs)
                if (sign.Arrow) DrawArrow(sign);
                else DrawTag(sign);
            GUI.color = Color.white;
        }

        // Once a frame, by whoever asks first: a second time would raise a name that lies between two places another way.
        private bool PlaceAll(Camera camera)
        {
            if (_placedFrame == Time.frameCount) return _any;
            _placedFrame = Time.frameCount;
            _any = false;
            var players = GameController.playerScripts;
            if (players == null) return false;
            int own = SessionLoadout.OwnSlot;
            if (own >= players.Length || Covered(players[own])) return false;

            _any = true;
            Prepare();
            bool arrows = Settings.GetBool(ArrowSetting);
            _health = Settings.GetBool(HealthSetting);
            _signs.Clear();
            _placed.Clear();
            _taken.Clear();
            _stack.Clear();
            // All of this and the words "Paused" are placed first, so tags and arrows have to go around them.
            ReserveScreen(camera, _stack, Room * _pixel);
            PlacePaused(camera, _fontSize);
            ReservePaused(_stack);
            ScreenBox? notice = Notice();
            for (int slot = 0; slot < NetManager.MaxSlots && slot < players.Length; slot++)
            {
                var wizard = players[slot];
                bool shown = slot != own && wizard != null && wizard.gameObject.activeInHierarchy;
                _away[slot] = shown && !IsOnScreen(camera, wizard!);
            }
#if DEBUG
            TagOf.Clear();
#endif
            // The fallen first: their names lie low, and the higher ones give way to them. The other way round a body's name stood on top of
            // the name of the friend beside it, far from the body (spectate-3p 2026-12-27_22-05-33).
            foreach (bool fallen in FallenFirst)
                for (int slot = 0; slot < NetManager.MaxSlots && slot < players.Length; slot++)
                    if (slot != own && players[slot] != null && players[slot].gameObject.activeInHierarchy && !_away[slot] && players[slot].IsDead == fallen)
                        PlaceTag(camera, players[slot], slot);
            _taken.AddRange(_placed);
            _taken.AddRange(_fixed);
            _taken.AddRange(_words);
            PingEmoteHud.AddMarks(camera, _taken);
            ScreenBox? map = null, boss = null, relics = null;
            for (int slot = 0; arrows && slot < NetManager.MaxSlots && slot < players.Length; slot++)
            {
                if (!_away[slot]) continue;
                map ??= SmallMap();
                // Only arrows go around it: names, words and expressions stay with their wizard. In a wide, low window the game's bars
                // reach further down than ScreenEdge.TopBars (attack-meets 2026-12-28_05-09-56: to 14 % of 1398x586).
                if (boss == null && (boss = NoticePlace.BossBar()) is ScreenBox bar) _taken.Add(bar);
                // The own relics lie under the health bar, below ScreenEdge.TopBars too (playthrough-air 2026-12-28_13-56-11: to 19 % of 1280x720).
                if (relics == null && (relics = OwnStatusBar.Relics) is ScreenBox row) _taken.Add(row);
                PlaceArrow(players[slot], slot, ToGui(BodyOf(camera, players[slot])), map, notice, relics);
            }
            return true;
        }

        // -- What is on the screen already. Whatever is drawn for a wizard goes around all of it: names, "Paused", arrows and,
        // through ReserveScreen, expressions. A new thing on the screen belongs in LookAround, and nowhere else.

        private static ScreenBox? _bar, _friends; // with room to stay beside them while a name is raised
        private static readonly List<ScreenBox> _scores = new List<ScreenBox>(NetManager.MaxSlots); // of versus, with room
        private static readonly List<ScreenBox> _fixed = new List<ScreenBox>(NetManager.MaxSlots + 4); // all of them as they are
        private static readonly List<ScreenBox> _words = new List<ScreenBox>(NetManager.MaxSlots); // "Paused"
        private static int _lookedFrame = -1;

        // Once a frame.
        private static void LookAround(float room)
        {
            if (_lookedFrame == Time.frameCount) return;
            _lookedFrame = Time.frameCount;
            _fixed.Clear();
            _scores.Clear();
            _bar = Around(OwnStatusBar.Box, room);
            _friends = Around(FriendBars.Box, room);
            Around(ConnectionHud.Box, room);
            foreach (ScreenBox score in VersusScreen.Scores) _scores.Add(Around(score, room)!.Value);
            Around(VersusScreen.Prompt, room); // in the middle of the screen: a name goes above it, not beside it
        }

        private static ScreenBox? Around(ScreenBox? thing, float room)
        {
            if (!(thing is ScreenBox box)) return null;
            _fixed.Add(box);
            return new ScreenBox(box.Left - room - 1f, box.Top, box.Right + room + 1f, box.Bottom);
        }

        /// <summary>The marks, the game's notice, the bars, the connection display and the scores.</summary>
        internal static void ReserveScreen(Camera camera, TagStack stack, float room)
        {
            LookAround(room);
            PingEmoteHud.ReserveMarks(camera, stack);
            if (Notice() is ScreenBox line) stack.Reserve(line);
            foreach (ScreenBox thing in _fixed) stack.Reserve(thing);
        }

        internal static void ReservePaused(TagStack stack)
        {
            foreach (ScreenBox word in _words) stack.Reserve(word);
        }

        // Beside the bars and scores, then on top of what else is in the way. x: the middle. Returns how far up it went.
        private static float Clear(ref float x, ref float bottom, float half, float height, TagStack stack, int slot, float room)
        {
            ScreenBox? ping = ConnectionHud.Box; // at the top right
            x = ScreenEdge.LeftOf(x, half, bottom - height, bottom, ping);
            var box = new ScreenBox(x - half, bottom - height, x + half, bottom);
            ScreenEdge.Beside(ref box, _bar, Screen.width);
            ScreenEdge.Beside(ref box, _friends, Screen.width);
            ScreenEdge.BesideAll(ref box, _scores, Screen.width);
            x = Mathf.Round(box.Left + half);
            float up = stack.Place(slot, x - half, x + half, bottom - height, bottom, room);
            bottom -= up;
            x = Mathf.Round(ScreenEdge.LeftOf(x, half, bottom - height, bottom, ping)); // raised into it
            return up;
        }

        private static Vector3 BodyOf(Camera camera, Player wizard) =>
            camera.WorldToViewportPoint(wizard.transform.position + Vector3.up * BodyHeight);

        internal static bool IsOnScreen(Camera camera, Player wizard)
        {
            Vector3 body = BodyOf(camera, wizard);
            return body.x >= 0f && body.x <= 1f && body.y >= 0f && body.y <= 1f;
        }

        private static readonly TagStack _pausedStack = new TagStack(NetManager.MaxSlots);
        private static readonly Vector2?[] _paused = new Vector2?[NetManager.MaxSlots];
        private static int _pausedFrame = -1;

        /// <summary>
        /// Where the word "Paused" stands above a wizard: the bottom middle of it. All of it stays on the screen, and it goes around
        /// what a name goes around, and on top of the one of a wizard beside it. Null: there is none.
        /// </summary>
        internal static Vector2? PausedPlace(Camera camera, int slot, int fontSize)
        {
            PlacePaused(camera, fontSize);
            return _paused[slot];
        }

        // Once a frame, for the word and for the name above it.
        internal static void PlacePaused(Camera camera, int fontSize)
        {
            if (_pausedFrame == Time.frameCount) return;
            _pausedFrame = Time.frameCount;
            _pausedStack.Clear();
            _words.Clear();
            var players = GameController.playerScripts;
            float half = PausedWidth * fontSize / 20f, height = fontSize * PausedLine, room = Room * fontSize / 10f;
            ReserveScreen(camera, _pausedStack, room);
            for (int slot = 0; slot < _paused.Length; slot++)
            {
                _paused[slot] = null;
                if (slot == SessionLoadout.OwnSlot || slot >= players.Length || players[slot] == null || !players[slot].gameObject.activeInHierarchy) continue;
                if (!PauseSync.IsMenuOpen(slot) || !IsOnScreen(camera, players[slot])) continue;
                Vector2 at = TagPlace(camera, players[slot], PausedHeight);
                float x = Mathf.Round(ScreenEdge.Inside(Screen.width, at.x, half)), bottom = Mathf.Max(at.y, height);
                Clear(ref x, ref bottom, half, height, _pausedStack, slot, room);
                _paused[slot] = new Vector2(x, bottom);
                _words.Add(new ScreenBox(x - half, bottom - height, x + half, bottom));
            }
        }

        private static Vector2 TagPlace(Camera camera, Player wizard, float height)
        {
            Vector2 at = ToGui(camera.WorldToViewportPoint(wizard.transform.position + Vector3.up * height));
            return new Vector2(Mathf.Round(at.x), Mathf.Round(at.y));
        }

        // OnGUI paints over the game's own screens, so it has to stay out of their way.
        internal static bool Covered(Player? own) =>
            LoadingScreen.loading || GameController.hideUI || SettingsMenu.IsOpen
            || (own != null && own.fsm != null && own.fsm.defaultStateName == "Paused") // cutscene, dialogue, summary
            || (GameUI.pauseMenu != null && GameUI.pauseMenu.paused)
            || (GameUI.dialogManager != null && GameUI.dialogManager.IsActive)
            || (GameController.levelSummary != null && GameController.levelSummary.activated)
            || (GameController.minimapFullscreen != null && GameController.minimapFullscreen.IsActive)
            || DeathSummaryShown();

        // The death summary stays active and only switches its images off.
        private static bool DeathSummaryShown()
        {
            if (GameUI.deathSummary == null) return false;
            var background = DeathBackground.GetValue(GameUI.deathSummary) as UnityEngine.UI.Image;
            return background != null && background.enabled;
        }

        // The game's small map with its texts is a camera of its own. Its size is an option of the game.
        internal static ScreenBox? SmallMap()
        {
            var map = GameController.minimap;
            if (map == null || !map.isActiveAndEnabled) return null;
            var camera = map.GetComponent<Camera>();
            if (camera == null || !camera.enabled) return null;
            Rect shown = camera.pixelRect; // y up
            return new ScreenBox(shown.xMin, Screen.height - shown.yMax, shown.xMax, Screen.height - shown.yMin);
        }

        // Where the letters of the game's line of notices are (top middle), while one is shown.
        internal static ScreenBox? Notice()
        {
            if (GameUI.Instance == null) return null;
            _noticeField ??= AccessTools.Field(typeof(GameUI), "notice");
            var text = _noticeField.GetValue(GameUI.Instance) as UnityEngine.UI.Text;
            if (text == null || !text.isActiveAndEnabled || string.IsNullOrEmpty(text.text) || text.canvas == null || !text.canvas.enabled
                || text.color.a * text.canvasRenderer.GetAlpha() < 0.05f) return null;
            var letters = text.cachedTextGenerator.verts;
            var low = new Vector2(float.MaxValue, float.MaxValue);
            var high = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i + 3 < letters.Count; i += 4)
            {
                Vector3 a = letters[i].position, c = letters[i + 2].position;
                if (Mathf.Approximately(a.x, c.x) || Mathf.Approximately(a.y, c.y)) continue; // a space
                low = Vector2.Min(low, Vector2.Min(a, c));
                high = Vector2.Max(high, Vector2.Max(a, c));
            }
            if (low.x > high.x) return null;
            float unit = 1f / text.pixelsPerUnit;
            var root = text.canvas.rootCanvas;
            var camera = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
            Vector2 one = RectTransformUtility.WorldToScreenPoint(camera, text.rectTransform.TransformPoint(low * unit));
            Vector2 other = RectTransformUtility.WorldToScreenPoint(camera, text.rectTransform.TransformPoint(high * unit));
            return new ScreenBox(Mathf.Min(one.x, other.x), Screen.height - Mathf.Max(one.y, other.y),
                Mathf.Max(one.x, other.x), Screen.height - Mathf.Min(one.y, other.y));
        }
        private static FieldInfo? _noticeField;

        private static Vector2 ToGui(Vector3 viewport) =>
            new Vector2(viewport.x * Screen.width, (1f - viewport.y) * Screen.height);

        private void Prepare()
        {
            _style ??= new GUIStyle
            {
                font = ChaosBundle.Get<Font>("Assets/Fonts/MunroSmall.ttf"),
                alignment = TextAnchor.MiddleCenter,
                richText = false,
            };
            _fontSize = 10 * Mathf.Max(2, Mathf.RoundToInt(Screen.height / 360f)); // as PauseHud
            _pixel = _fontSize / 10f;
            _style.fontSize = _fontSize;
            if (_arrow == null) _arrow = MakeArrow();

            int shape = Screen.width * 1000 + _fontSize;
            if (Time.unscaledTime < _namesDue && shape == _fittedFor) return;
            _namesDue = Time.unscaledTime + NameRefreshSec;
            _fittedFor = shape;
            for (int slot = 0; slot < _names.Length; slot++)
                _names[slot] = NameFit.Fit(PlayerNames.Of(slot), _fontSize, _fontSize * 2 / 3, Screen.width * NameRoom, NameWidth, out _nameSizes[slot]);
        }

        private void PlaceTag(Camera camera, Player wizard, int slot)
        {
            Vector2? word = PausedPlace(camera, slot, _fontSize);
            Vector2 at = word ?? TagPlace(camera, wizard, wizard.IsDead ? FallenHeight : TagHeight);
            float bottom = at.y - (word != null ? _fontSize * PausedLine : 0f);
            float barSpace = _health ? (BarHeight + Gap) * _pixel : 0f;
            float height = barSpace + _fontSize;
            float half = Mathf.Ceil(WidthOf(slot) * 0.5f);
#if DEBUG
            float middle = at.x;
#endif
            at.x = Mathf.Round(ScreenEdge.Inside(Screen.width, at.x, half));
            bottom = Mathf.Max(bottom, height);
            float up = Clear(ref at.x, ref bottom, half, height, _stack, slot, Room * _pixel);
            var box = new ScreenBox(at.x - half, bottom - height, at.x + half, bottom);
            if (EquipmentPanel.Hides(box)) return; // so is the wizard
#if DEBUG
            TagOf[slot] = box;
            if (Mathf.Abs(ScreenEdge.Inside(Screen.width, middle, half) - middle) > 1f) HeldInTags++;
            if (up != 0f) RaisedTags++;
            foreach (ScreenBox other in _placed)
                if (box.Left < other.Right && box.Right > other.Left && box.Top < other.Bottom - 0.5f && box.Bottom - 0.5f > other.Top) CoveredTags++;
            if (box.Left < -1f || box.Right > Screen.width + 1f) CutTags++;
#endif
            _placed.Add(box);
            _signs.Add(new Sign { Wizard = wizard, Slot = slot, Box = box });
        }

        private void DrawTag(Sign tag)
        {
            float middle = (tag.Box.Left + tag.Box.Right) * 0.5f;
            DrawName(tag.Slot, middle, tag.Box.Top);
            if (_health) DrawHealth(tag.Wizard, middle, tag.Box.Bottom - BarHeight * _pixel);
#if DEBUG
            DrawnTags++;
            PingEmoteHud.DebugCompare(tag.Box);
            AutoTest.LayoutWatch.Drew("tag", tag.Slot, new Rect(tag.Box.Left, tag.Box.Top, tag.Box.Width, tag.Box.Height));
#endif
        }

        private float WidthOf(int slot)
        {
            return Mathf.Max(NameWidth(_names[slot], _nameSizes[slot]), BarWidth * _pixel);
        }

        private float NameWidth(string name, int size)
        {
            _content.text = name;
            _style!.fontSize = size;
            return _style.CalcSize(_content).x;
        }

        // One column at the screen edge: arrow, name, health.
        private void PlaceArrow(Player wizard, int slot, Vector2 target, ScreenBox? map, ScreenBox? notice, ScreenBox? relics)
        {
            float width = WidthOf(slot);
            float arrow = ArrowSize * _pixel;
            float height = arrow + Gap * _pixel + _fontSize + (_health ? (Gap + BarHeight) * _pixel : 0f);

            var middle = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            Vector2 way = target - middle;
            ScreenEdge.Place(Screen.width, Screen.height, way.x, way.y, width, height, EdgeMargin * _pixel, map,
                out float centreX, out float centreY);
            float left = Mathf.Round(centreX - width * 0.5f), top = Mathf.Round(centreY - height * 0.5f);
            var box = new ScreenBox(left, top, left + width, top + height);
#if DEBUG
            ScreenEdge.Place(Screen.width, Screen.height, way.x, way.y, width, height, EdgeMargin * _pixel, out float outX, out float outY);
            if (Mathf.Abs(outX - centreX) + Mathf.Abs(outY - centreY) > 1f) ArrowsOffMap++;
#endif

#if DEBUG
            if (relics is ScreenBox own && box.Overlaps(own)) ArrowsOffRelics++;
#endif
            ScreenEdge.Beside(ref box, relics, Screen.width);
            ScreenEdge.Beside(ref box, EquipmentPanel.Box, Screen.width);
#if DEBUG
            if (NoticePlace.BossBar() is ScreenBox under && box.Overlaps(under)) ArrowsOffBossBar++;
#endif
            ScreenEdge.Stack(ref box, _taken, map, Screen.width, Screen.height, notice);
            _placed.Add(box);
            _taken.Add(box);
            _signs.Add(new Sign { Wizard = wizard, Slot = slot, Box = box, Arrow = true, Way = way });
#if DEBUG
            Rect icons = OnScreen(GameUI.goldIcon);
            if (GameUI.goldIcon.isActiveAndEnabled && box.Overlaps(new ScreenBox(icons.xMin, icons.yMin, icons.xMax, icons.yMax))) ArrowsOnMoney++;
            if (GameUI.goldIcon.isActiveAndEnabled && way.y > 0f && box.Left < icons.xMax && box.Right > icons.xMin) ArrowsAboveMoney++;
            if (map is ScreenBox shown && box.Overlaps(shown)) ArrowsOnMap++;
#endif
        }

        private void DrawArrow(Sign sign)
        {
            Player wizard = sign.Wizard;
            int slot = sign.Slot;
            ScreenBox box = sign.Box;
            Vector2 way = sign.Way;
            float arrow = ArrowSize * _pixel;
            float x = Mathf.Round((box.Left + box.Right) * 0.5f);
            var icon = new Rect(x - arrow * 0.5f, box.Top, arrow, arrow);
            Matrix4x4 upright = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg, icon.center);
            Color tint = Color.Lerp(wizard.capeColor, Color.white, 0.35f);
            tint.a = 1f;
            GUI.color = tint;
            GUI.DrawTexture(icon, _arrow!);
            GUI.matrix = upright;

            float nameTop = icon.yMax + Gap * _pixel;
            DrawName(slot, x, nameTop);
            if (_health) DrawHealth(wizard, x, nameTop + _fontSize + Gap * _pixel);
#if DEBUG
            DrawnArrows++;
            AutoTest.LayoutWatch.Drew("arrow", slot, new Rect(box.Left, box.Top, box.Width, box.Height));
#endif
        }

        private void DrawName(int slot, float centreX, float top)
        {
            string name = _names[slot];
            _style!.fontSize = _nameSizes[slot];
            GUI.color = Color.white;
            var rect = new Rect(centreX - 200f * _pixel, top, 400f * _pixel, _fontSize);
            _style!.normal.textColor = Color.black;
            GUI.Label(new Rect(rect.x + _pixel, rect.y + _pixel, rect.width, rect.height), name, _style);
            _style.normal.textColor = TextColor;
            GUI.Label(rect, name, _style);
        }

        private void DrawHealth(Player wizard, float centreX, float top)
        {
            if (wizard.health == null) return;
            float left = Mathf.Round(centreX - BarWidth * _pixel * 0.5f);
            Fill(new Rect(left, top, BarWidth * _pixel, BarHeight * _pixel), Color.black);
            var inner = new Rect(left + _pixel, top + _pixel, (BarWidth - 2) * _pixel, (BarHeight - 2) * _pixel);
            Fill(inner, BarBack);
            inner.width = Mathf.Ceil(inner.width * Mathf.Clamp01(wizard.health.HealthPercentage));
            Fill(inner, HealthColor);
        }

        private static void Fill(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
        }

        // A white arrow head with a black rim, pointing right; the rim stays black when tinted.
        private static Texture2D MakeArrow()
        {
            string[] rows =
            {
                "##.....",
                "#oo#...",
                "#oooo#.",
                "#oooooo",
                "#oooo#.",
                "#oo#...",
                "##.....",
            };
            var texture = new Texture2D(ArrowSize, ArrowSize, TextureFormat.ARGB32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            for (int y = 0; y < ArrowSize; y++)
                for (int x = 0; x < ArrowSize; x++)
                    texture.SetPixel(x, y, rows[y][x] == '#' ? Color.black : rows[y][x] == 'o' ? Color.white : Color.clear);
            texture.Apply();
            return texture;
        }
    }
}

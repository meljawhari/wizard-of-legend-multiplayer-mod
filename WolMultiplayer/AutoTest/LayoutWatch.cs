#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using WolMultiplayer.Network;
using Object = UnityEngine.Object;

namespace WolMultiplayer.AutoTest
{
    // Looks a few times a second, in every scenario, at where the things on this screen are: those that the mod
    // draws or changes and the game's own bars. What covers something, goes past an edge, is cut, is there twice
    // or stays without its reason for longer than a fade is logged as "[Layout] ..." and fails the run at its end.
    [ModFeature]
    internal static class LayoutWatch
    {
        private const float EverySec = 0.4f;
        private const float LastingSec = 1f;

        internal static bool Watching;
        internal static readonly List<string> Findings = new List<string>();
        /// <summary>A scenario sets it to see that an overlap is found: a box is claimed over this one.</summary>
        internal static bool Plant;
        internal static bool PlantSeen;

        private const string Planted = "planted";

        private static readonly LayoutLasting _lasting = new LayoutLasting(LastingSec);
        // What OnGUI has drawn, by the frame in which it did.
        private static readonly Dictionary<string, KeyValuePair<int, LayoutItem>> _drawn = new Dictionary<string, KeyValuePair<int, LayoutItem>>();
        private static readonly HashSet<string> _drawnTwice = new HashSet<string>();
        // The mod's own windows. Whoever builds one says so, instead of a search through everything on all canvases for their names.
        private static readonly List<KeyValuePair<RectTransform, string>> _windows = new List<KeyValuePair<RectTransform, string>>();
        private static float _next;
        private static int _looks;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(997, "layout watch", Tick);

        /// <summary>From OnGUI, in its coordinates. needs: how wide the words are, where the box limits them.</summary>
        internal static void Drew(string kind, int slot, Rect box, float needs = 0f)
        {
            if (!Watching) return;
            string id = slot == -1 ? "" : slot.ToString(); // below -1: a part of a thing without a player
            string key = kind + " " + id;
            if (_drawn.TryGetValue(key, out var before) && before.Key == Time.frameCount) _drawnTwice.Add(key);
            _drawn[key] = new KeyValuePair<int, LayoutItem>(Time.frameCount, new LayoutItem
            {
                Kind = kind, Id = id, Ours = true, Drawn = true, Cut = needs > box.width + 1f,
                Left = box.xMin, Top = box.yMin, Right = box.xMax, Bottom = box.yMax,
                Stale = slot >= 0 && kind != "mark" && !Present(slot) ? "its player has left" : null,
            });
        }

        /// <summary>One of the mod's windows has been built.</summary>
        internal static void Built(GameObject window, string kind) =>
            _windows.Add(new KeyValuePair<RectTransform, string>(window.GetComponent<RectTransform>(), kind));

        private static bool Present(int slot)
        {
            if (GameController.activePlayers == null) return false;
            foreach (var wizard in GameController.activePlayers)
                if (wizard != null && wizard.playerID == slot) return true;
            return false;
        }

        private static void Tick()
        {
            if (!Watching || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + EverySec;
            List<LayoutFinding> wrong;
            try
            {
                var items = LoadingScreen.loading ? Loading() : Collect();
                wrong = LayoutRules.Check(items, Screen.width, Screen.height);
                foreach (string twice in _drawnTwice) wrong.Add(new LayoutFinding { Key = "twice " + twice, Text = twice + " is drawn twice" });
                _looks++;
            }
            catch (Exception e)
            {
                // A watch that sees nothing must not look healthy.
                wrong = new List<LayoutFinding> { new LayoutFinding { Key = "broken", Text = "the watch failed: " + e.Message + " " + e.StackTrace } };
            }
            foreach (var finding in _lasting.Due(wrong, Time.unscaledTime))
            {
                if (finding.Key.Contains(Planted)) { PlantSeen = true; continue; }
                string text = $"{finding.Text} (scene {SceneManager.GetActiveScene().name}, window {Screen.width}x{Screen.height}, {TextManager.currentLanguage})";
                Findings.Add(text);
                Plugin.Log.LogError("[Layout] " + text);
                if (Findings.Count <= 8) Plugin.Log.LogInfo("[AUTOTEST-CAPTURE] label=layout-" + Findings.Count);
            }
        }

        /// <summary>What is on the screen now.</summary>
        internal static List<LayoutItem> Now() => Collect();

        internal static string Summary => $"{_looks} looks, {Findings.Count} findings";

        // -- What is on the screen -----------------------------------------------------------------------

        private static List<LayoutItem> Collect()
        {
            var items = new List<LayoutItem>();
            var old = new List<string>();
            foreach (var one in _drawn)
                if (one.Value.Key >= Time.frameCount - 1) items.Add(one.Value.Value);
                else old.Add(one.Key);
            foreach (string key in old) { _drawn.Remove(key); _drawnTwice.Remove(key); }

            Multiplayer(items);
            Bars(items);
            Talk(items);
            Summaries(items);
            VersusScore(items);
            if (Plant)
            {
                var ping = items.Find(i => i.Kind == "ping");
                if (ping != null)
                    items.Add(new LayoutItem { Kind = Planted, Ours = true, Drawn = true, Left = ping.Left, Top = ping.Top, Right = ping.Right, Bottom = ping.Bottom });
            }
            return items;
        }

        // While a level loads only its own screen is up: a piece for everybody on the map.
        private static List<LayoutItem> Loading()
        {
            _drawn.Clear();
            var items = new List<LayoutItem>();
            if (_board == null || !_board.gameObject.activeInHierarchy) _board = SceneThings.One<GameProgressBoard>();
            var board = _board;
            if (board == null) return items;
            int n = 0;
            foreach (var picture in board.GetComponentsInChildren<Image>())
            {
                if (picture.name != "PlayerImage" || !Seen(picture)) continue;
                var item = Item("map.piece", (n++).ToString(), BoxOf(picture.rectTransform, picture.canvas), ours: true);
                item.Window = "map";
                item.Picture = true;
                items.Add(item);
            }
            int players = GameController.activePlayers?.Length ?? 0;
            if (n > 0 && n < players)
            {
                TellHidden(board);
                items.Add(new LayoutItem { Kind = "map", Ours = true, Stale = $"{n} pieces for {players} players" });
            }
            return items;
        }

        // Why a piece is not seen. Once a run.
        private static void TellHidden(GameProgressBoard board)
        {
            if (_toldHidden) return;
            _toldHidden = true;
            foreach (var picture in board.GetComponentsInChildren<Image>(true))
                if (picture.name == "PlayerImage")
                    Plugin.Log.LogInfo($"[Layout] piece {picture.transform.parent.parent.name}: active {picture.gameObject.activeInHierarchy}, "
                        + $"enabled {picture.enabled}, alpha {picture.color.a}/{picture.canvasRenderer.GetAlpha()}, "
                        + $"scale {picture.transform.lossyScale}, at {picture.transform.position}");
        }
        private static bool _toldHidden;
        private static GameProgressBoard? _board;

        // Who has won how many rounds: a row for every player.
        private static void VersusScore(List<LayoutItem> items)
        {
            var match = PvpMatchEnd.Controller;
            if (match == null) return;
            var buttons = MenuDriver.Get<GameObject>(match, "buttonPrompts");
            if (buttons != null && buttons.activeInHierarchy && Union(buttons.transform, out Rect asked)
                && asked.width * asked.height < 0.3f * Screen.width * Screen.height)
                items.Add(Item("versus.prompt", "", asked, ours: false));
            var scores = ScoreBoxes();
            for (int i = 0; i < scores.Length; i++)
                if (scores[i] is Rect box) items.Add(Item("versus.score", i.ToString(), box, ours: true));
        }

        /// <summary>The row of rounds won of every player, by slot; null where nothing is in it.</summary>
        internal static Rect?[] ScoreBoxes()
        {
            var found = new Rect?[NetManager.MaxSlots];
            var match = PvpMatchEnd.Controller;
            if (match == null) return found;
            var rows = new List<Transform>(MenuDriver.Get<Transform[]>(match, "winCountTransform"));
            rows.AddRange(PvpWinTokenWidenPatch.ExtraContainers);
            // The two rows of the game first, then those of the third and fourth wizard, at their slot.
            for (int i = 0; i < rows.Count; i++)
                if (rows[i] != null && Union(rows[i], out Rect box))
                    found[i < 2 ? i : i - 2] = box;
            return found;
        }

        // The mod's own windows, and whether there is one of each.
        private static void Multiplayer(List<LayoutItem> items)
        {
            string scene = SceneManager.GetActiveScene().name;
            Transform? settings = null;
            _windows.RemoveAll(w => w.Key == null);
            foreach (var built in _windows)
            {
                RectTransform one = built.Key;
                string window = built.Value;
                if (!one.gameObject.activeInHierarchy) continue;
                var frame = one.GetComponent<Image>();
                if (frame != null && Seen(frame))
                {
                    var box = Item(window, "", BoxOf(one, frame.canvas), ours: true);
                    box.Window = window;
                    box.Frame = true;
                    if (window == "settings" && frame.color.a > 0.9f) settings = one;
                    if (window != "settings" && scene != "TitleScreen" && scene != "InitialLoad") box.Stale = "the title screen is gone";
                    items.Add(box);
                }
                Words(items, one, window, ours: true);
            }
            // The settings take the place of the pause menu and are drawn over it.
            var pause = GameUI.pauseMenu;
            if (pause != null && pause.paused && !(settings != null && InFront(settings, pause.transform))) Words(items, pause.transform, "pause", ours: true);
            if (GameController.gameUI != null && OwnHud.AsksInVain())
                items.Add(new LayoutItem { Kind = "join-panel", Ours = true, Stale = "nobody can join there" });
        }

        private static void Bars(List<LayoutItem> items)
        {
            // In a session the left bars are the own wizard's, the right ones are not there, and the others are in the list.
            var bars = GameController.playerStatusBars;
            for (int i = 0; bars != null && i < bars.Length; i++)
            {
                if (bars[i] == null) continue;
                if (Union(new[] { bars[i].transform.Find("HealthBar") }, null, out Rect box))
                {
                    var item = Item("hud.health", i.ToString(), box, ours: NetManager.SessionActive);
                    var holder = OwnStatusBar.HolderOf(bars[i]);
                    if (NetManager.SessionActive && i == 1) item.Stale = "in a session there is only the own one";
                    else if (NetManager.SessionActive && holder != null && holder.playerID != InputCapture.LocalSlot) item.Stale = "it shows slot " + holder.playerID;
                    items.Add(item);
                    if (i == 0) Friends(items);
                }
                if (Union(bars[i].itemStatusBar.transform, out Rect relics)) items.Add(Item("hud.relics", i.ToString(), relics, ours: false));
            }
            var lower = new[] { GameUI.P1Hud, GameUI.P2Hud };
            for (int i = 0; i < lower.Length; i++)
            {
                if (lower[i] == null) continue;
                var root = MenuDriver.Get<GameObject>(lower[i], "hudObj");
                if (root == null || !root.activeInHierarchy) continue;
                // Open, the equipment is a window of the game that lies over the bars, also over the health.
                var parts = new[] { "equipMenu", "inventoryMenu", "outfitMenu" }.Select(f => MenuDriver.Get<Component>(lower[i], f).transform)
                    .Concat(new[] { MenuDriver.Get<GameObject>(lower[i], "infoWindow").transform }).ToArray();
                if (MenuDriver.Get<bool>(lower[i], "equipMenuActive") && Union(parts, null, out Rect open))
                {
                    var panel = Item("equipment", i.ToString(), open, ours: false);
                    panel.Window = "equipment";
                    panel.Frame = true;
                    items.Add(panel);
                }
                if (!Union(new[] { root.transform }, parts, out Rect box)) continue;
                var item = Item("hud.arcana", i.ToString(), box, ours: false);
                var holder = lower[i].player;
                if (NetManager.SessionActive && i == 1) item.Stale = "in a session there is only the own one";
                else if (NetManager.SessionActive && holder != null && holder.playerID != InputCapture.LocalSlot) item.Stale = "it shows slot " + holder.playerID;
                items.Add(item);
            }
            Single(items, "hud.gold", GameUI.goldIcon, GameUI.goldText, false);
            Single(items, "hud.platinum", GameUI.platinumText, null, false);
            if (GameUI.Instance != null)
                Single(items, "notice", MenuDriver.Get<Text>(GameUI.Instance, "notice"), null, NetManager.SessionActive);
            var map = GameController.minimap;
            if (map != null)
            {
                var camera = MenuDriver.Get<Camera>(map, "minimapCamera");
                if (camera != null && camera.isActiveAndEnabled)
                {
                    Rect at = camera.pixelRect;
                    items.Add(Item("hud.minimap", "", new Rect(at.x, Screen.height - at.yMax, at.width, at.height), ours: false));
                }
            }
            int boss = 0;
            foreach (var bar in SceneThings.All<EnemyHealthBar>())
                if (Union(bar.transform, out Rect box)) items.Add(Item("hud.boss", (boss++).ToString(), box, ours: false));
        }

        // The list of the other players: exactly those who are there, by slot, also after somebody came or went.
        private static void Friends(List<LayoutItem> items)
        {
            string shown = "", there = "";
            foreach (var row in FriendBars.Shown)
            {
                shown += row.Slot + " ";
                if (!Union(new[] { row.Place.transform }, new[] { row.Name.transform }, out Rect box)) continue;
                var item = Item("hud.friend", row.Slot.ToString(), box, ours: true);
                if (row.Whole.Length > 0 && (!Seen(row.Name) || !Glyphs(row.Name, out Rect name))) item.Stale = "without its name";
                else if (Glyphs(row.Name, out name))
                {
                    item.Cut = name.xMin < box.xMin - 2f || name.xMax > box.xMax + 2f;
                    item.Left = Mathf.Min(box.xMin, name.xMin);
                    item.Top = Mathf.Min(box.yMin, name.yMin);
                    item.Right = Mathf.Max(box.xMax, name.xMax);
                }
                items.Add(item);
            }
            // Without a connection nobody may be listed, although the others stand there until the title screen (FriendBars).
            if (NetManager.SessionActive && NetManager.State != ConnectionState.Idle && GameController.activePlayers != null)
                foreach (var wizard in GameController.activePlayers.Where(w => w != null && w.playerID != InputCapture.LocalSlot && w.gameObject.activeInHierarchy).OrderBy(w => w.playerID))
                    there += wizard.playerID + " ";
            if (shown != there) items.Add(new LayoutItem { Kind = "hud.friends", Ours = true, Stale = $"it lists {shown}and there are {there}" });
        }

        // Dialogues, the descriptions of wares and the button prompts.
        private static void Talk(List<LayoutItem> items)
        {
            var dialog = GameUI.dialogManager;
            if (dialog != null && dialog.IsActive)
            {
                var back = MenuDriver.Get<Image>(dialog, "dialogBoxBGImage");
                if (back != null && Seen(back))
                {
                    var box = Item("dialog", "", BoxOf(back.rectTransform, back.canvas), ours: false);
                    box.Window = "dialog";
                    box.Frame = true;
                    items.Add(box);
                }
            }
            int n = 0;
            foreach (var shelf in SceneThings.All<StoreItem>())
            {
                var box = MenuDriver.Get<GameObject>(shelf, "infoBoxObj");
                if (box != null && box.activeInHierarchy && Union(box.transform, out Rect at))
                    items.Add(Item("description", (n++).ToString(), at, ours: false));
            }
            n = 0;
            foreach (var prompt in SceneThings.All<OverheadPrompt>())
                if (Union(prompt.transform, out Rect at)) items.Add(Item("prompt", (n++).ToString(), at, ours: false));
        }

        // The summary of a level and of a run list three and four players by the mod.
        private static void Summaries(List<LayoutItem> items)
        {
            var level = GameController.levelSummary;
            if (level != null && level.gameObject.activeInHierarchy && MenuDriver.Get<bool>(level, "activated"))
                Words(items, level.transform, "summary", ours: true);
            var run = GameUI.deathSummary;
            if (run == null) return;
            var back = MenuDriver.Get<Image>(run, "bgImage");
            if (back == null || !back.enabled) return;
            Words(items, run.transform, "results", ours: true);
            // The cards of the players: their pictures must be on the screen.
            int n = 0;
            float screen = Screen.width * (float)Screen.height;
            foreach (var picture in run.GetComponentsInChildren<Image>())
            {
                if (!Seen(picture)) continue;
                Rect at = BoxOf(picture.rectTransform, picture.canvas);
                if (at.width * at.height > screen * 0.3f) continue; // backgrounds
                var item = Item("results.picture", picture.name + " " + n++, at, ours: true);
                item.Window = "results";
                item.Picture = true;
                items.Add(item);
            }
        }

        // -- Helpers ------------------------------------------------------------------------------------

        private static LayoutItem Item(string kind, string id, Rect box, bool ours) => new LayoutItem
        {
            Kind = kind, Id = id, Ours = ours, Left = box.xMin, Top = box.yMin, Right = box.xMax, Bottom = box.yMax,
        };

        // Every line of words of a window, each by itself.
        private static void Words(List<LayoutItem> items, Transform root, string window, bool ours)
        {
            int n = 0;
            foreach (var text in root.GetComponentsInChildren<Text>())
            {
                n++;
                if (!Seen(text) || string.IsNullOrEmpty(text.text) || text.text.Trim().Length == 0 || !Glyphs(text, out Rect box)) continue;
                var item = Item(window + ".text", n + " \"" + Short(text.text) + "\"", box, ours);
                item.Window = window;
                item.Cut = text.verticalOverflow == VerticalWrapMode.Truncate
                    && text.cachedTextGenerator.characterCountVisible < text.text.TrimEnd().Length;
                items.Add(item);
            }
        }

        private static string Short(string text)
        {
            text = text.Replace('\n', ' ');
            return text.Length <= 24 ? text : text.Substring(0, 24);
        }

        private static void Single(List<LayoutItem> items, string kind, Graphic? first, Graphic? second, bool ours)
        {
            bool any = false;
            Rect all = new Rect();
            foreach (var graphic in new[] { first, second })
            {
                if (graphic == null || !Seen(graphic) || !DrawnBox(graphic, out Rect box)) continue;
                all = any ? Join(all, box) : box;
                any = true;
            }
            if (any) items.Add(Item(kind, "", all, ours));
        }

        private static Rect Join(Rect a, Rect b) =>
            Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));

        // Of two things on one canvas, what comes later in the tree is drawn later.
        private static bool InFront(Transform one, Transform other)
        {
            var above = new List<Transform>();
            for (var t = other; t != null; t = t.parent) above.Add(t);
            for (var t = one; t.parent != null; t = t.parent)
            {
                int at = above.IndexOf(t.parent);
                if (at > 0) return t.GetSiblingIndex() > above[at - 1].GetSiblingIndex();
                if (at == 0) return true; // a part of it
            }
            return false;
        }

        private static bool Union(Transform root, out Rect all) => Union(new[] { root }, null, out all);

        private static bool Union(Transform[] roots, Transform[]? without, out Rect all)
        {
            all = new Rect();
            bool any = false;
            foreach (var graphic in roots.SelectMany(r => r.GetComponentsInChildren<Graphic>()))
            {
                if (without != null && without.Any(w => graphic.transform.IsChildOf(w))) continue;
                if (!Seen(graphic) || !DrawnBox(graphic, out Rect box)) continue;
                all = any ? Join(all, box) : box;
                any = true;
            }
            return any;
        }

        private static bool Seen(Graphic graphic)
        {
            if (!graphic.isActiveAndEnabled || graphic.canvas == null || !graphic.canvas.enabled) return false;
            if (graphic.color.a * graphic.canvasRenderer.GetColor().a * graphic.canvasRenderer.GetAlpha() < 0.05f) return false;
            if (graphic.transform.lossyScale.x == 0f || graphic.transform.lossyScale.y == 0f) return false;
            if (_groupsFrame != Time.frameCount) _groups.Clear();
            _groupsFrame = Time.frameCount;
            return GroupsSeen(graphic.transform);
        }

        // Many things share the groups above them, so each is asked once a frame.
        private static readonly Dictionary<Transform, bool> _groups = new Dictionary<Transform, bool>();
        private static int _groupsFrame;

        private static bool GroupsSeen(Transform place)
        {
            if (_groups.TryGetValue(place, out bool seen)) return seen;
            var group = place.GetComponent<CanvasGroup>();
            seen = (group == null || group.alpha >= 0.05f) && (place.parent == null || GroupsSeen(place.parent));
            return _groups[place] = seen;
        }

        private static bool DrawnBox(Graphic graphic, out Rect box)
        {
            if (graphic is Text text) return Glyphs(text, out box);
            box = BoxOf(graphic.rectTransform, graphic.canvas);
            return box.width > 0f && box.height > 0f;
        }

        /// <summary>For names-wide: where a line's letters are, in pixels.</summary>
        internal static bool Letters(Text text, out Rect box) => Glyphs(text, out box);

        /// <summary>What is wrong with a text of several lines: letters cut off, or outside of its own place or of the screen. "": nothing.</summary>
        internal static string Unfit(Text text)
        {
            int seen = text.cachedTextGenerator.characterCountVisible;
            if (!Glyphs(text, out Rect box)) return "is not drawn";
            if (seen < text.text.Length) return $"shows {seen} of {text.text.Length} letters";
            Rect place = BoxOf(text.rectTransform, LineWidth.CanvasOf(text)!);
            bool inside = box.xMin >= place.xMin - 1f && box.xMax <= place.xMax + 1f && box.yMin >= place.yMin - 1f && box.yMax <= place.yMax + 1f;
            bool onScreen = box.xMin >= 0f && box.yMin >= 0f && box.xMax <= Screen.width && box.yMax <= Screen.height;
            return inside && onScreen ? "" : $"lies at {box}, its place is {place}";
        }

        // Where the letters are: a line's box is often much wider than its words.
        private static bool Glyphs(Text text, out Rect box)
        {
            box = new Rect();
            var letters = text.cachedTextGenerator.verts;
            float unit = 1f / text.pixelsPerUnit;
            var low = new Vector2(float.MaxValue, float.MaxValue);
            var high = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i + 3 < letters.Count; i += 4)
            {
                Vector3 a = letters[i].position, c = letters[i + 2].position;
                if (Mathf.Approximately(a.x, c.x) || Mathf.Approximately(a.y, c.y)) continue; // a space
                low = Vector2.Min(low, Vector2.Min(a, c));
                high = Vector2.Max(high, Vector2.Max(a, c));
            }
            if (low.x > high.x) return false;
            var at = text.rectTransform;
            var canvas = LineWidth.CanvasOf(text);
            if (canvas == null) return false;
            box = ToScreen(canvas, at.TransformPoint(low * unit), at.TransformPoint(high * unit));
            return true;
        }

        private static Rect BoxOf(RectTransform part, Canvas canvas)
        {
            var corners = new Vector3[4];
            part.GetWorldCorners(corners);
            return ToScreen(canvas, corners[0], corners[2]);
        }

        private static Rect ToScreen(Canvas canvas, Vector3 one, Vector3 other)
        {
            var root = canvas.rootCanvas;
            var camera = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
            Vector2 a = RectTransformUtility.WorldToScreenPoint(camera, one);
            Vector2 b = RectTransformUtility.WorldToScreenPoint(camera, other);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Screen.height - Mathf.Max(a.y, b.y), Mathf.Max(a.x, b.x), Screen.height - Mathf.Min(a.y, b.y));
        }
    }
}
#endif

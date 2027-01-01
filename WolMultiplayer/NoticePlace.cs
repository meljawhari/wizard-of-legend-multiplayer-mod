using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The game's line of notices lies right below a boss's health bar. The game writes only a few words of its own letters there. Our
    // notices have names in them, and Japanese, Chinese or Korean letters are higher: "... is back." covered the bar (boss-sync
    // 2026-12-27_17-24-41). In a session the line goes down for as long as it would touch the bar.
    // With a long name it is also wide enough to reach the rows of rounds won in versus, the health bars, the connection display
    // and the small map: it goes below those as well.
    [ModFeature]
    internal static class NoticePlace
    {
        private const float Gap = 0.004f;         // of the screen's height

        private static readonly AccessTools.FieldRef<GameUI, Text> Line = AccessTools.FieldRefAccess<GameUI, Text>("notice");
        private static readonly System.Collections.Generic.List<Image> _bars = new System.Collections.Generic.List<Image>();
        private static readonly System.Collections.Generic.List<ScreenBox> _things = new System.Collections.Generic.List<ScreenBox>();
        private static RectTransform? _box;
        private static Vector2 _home;
        private static int _size, _shownSize; // of the letters: the game's, and what was made of it
        private static string _fitted = "";
        private static float _fittedRoom;

        /// <summary>How far it is below its place, in units of its canvas.</summary>
        internal static float Down { get; private set; }

#if DEBUG
        /// <summary>For layout*: the letters where they are now, or null.</summary>
        internal static ScreenBox? LettersNow => OffscreenIndicators.Notice();
#endif

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(GameUI), "Update"), postfix: new HarmonyMethod(typeof(NoticePlace), nameof(AfterUpdate)));
            h.Patch(AccessTools.DeclaredMethod(typeof(EnemyHealthBar), "Awake"), postfix: new HarmonyMethod(typeof(NoticePlace), nameof(IsMade)));
        }

        // Noted as each is made. Before, the whole scene was searched for them four times a second, for as long as a friend was out of sight or a notice was up:
        // some milliseconds each time, in one picture, on floors that have no boss at all.
        private static void IsMade(EnemyHealthBar __instance) => _bars.AddRange(__instance.GetComponentsInChildren<Image>(true));

        private static void OnSceneLoaded(string scene) => _bars.RemoveAll(part => part == null);

        private static void AfterUpdate(GameUI __instance)
        {
            var line = Line(__instance);
            if (line == null) return;
            if (!NetManager.SessionActive || !line.gameObject.activeInHierarchy || line.canvas == null)
            {
                Put(line, 0f);
                if (line.fontSize == _shownSize && _size > 0) line.fontSize = _shownSize = _size;
                _fitted = "";
                return;
            }
            Fit(line);
            if (!(OffscreenIndicators.Notice() is ScreenBox letters)) return; // not drawn yet
            float pixels = line.canvas.rootCanvas.scaleFactor;
            if (pixels <= 0f) return;
            var home = new ScreenBox(letters.Left, letters.Top - Down * pixels, letters.Right, letters.Bottom - Down * pixels);
            _things.Clear();
            Add(BossBar());
            Add(OwnStatusBar.Box);
            Add(FriendBars.Box);
            Add(ConnectionHud.Box);
            Add(OffscreenIndicators.SmallMap());
            Add(VersusScreen.Prompt);
            _things.AddRange(VersusScreen.Scores);
            Put(line, ScreenEdge.BelowAll(home, _things, Gap * Screen.height) / pixels);
        }

        // With a name of 32 wide letters some lines are wider than the screen: they get smaller letters.
        private static void Fit(Text line)
        {
            float room = LineWidth.OfScreen(line);
            if (line.fontSize != _shownSize) _size = line.fontSize; // the game's own, also in another language
            else if (line.text == _fitted && room == _fittedRoom) return;
            _fitted = line.text;
            _fittedRoom = room;
            _shownSize = NameFit.Size(_fitted, _size, _size / 2, room, (text, size) => LineWidth.Of(line, text, size));
            if (line.fontSize != _shownSize) line.fontSize = _shownSize;
        }

        private static void Add(ScreenBox? thing)
        {
            if (thing is ScreenBox box) _things.Add(box);
        }

        private static void Put(Text line, float down)
        {
            var box = line.rectTransform.parent as RectTransform ?? line.rectTransform;
            if (!ReferenceEquals(box, _box))
            {
                _box = box;
                _home = box.anchoredPosition;
                Down = 0f;
            }
            if (down == Down) return;
            Down = down;
            box.anchoredPosition = _home + down * Vector2.down;
        }

        /// <summary>All bars of bosses that are shown, or null. Also for the arrows to friends.</summary>
        internal static ScreenBox? BossBar()
        {
            ScreenBox? all = null;
            foreach (var part in _bars)
            {
                if (part == null || !part.isActiveAndEnabled || part.canvas == null || !part.canvas.enabled
                    || part.color.a * part.canvasRenderer.GetAlpha() < 0.05f) continue;
                var box = OwnStatusBar.OnScreen(part.rectTransform, part.canvas);
                all = all is ScreenBox others ? new ScreenBox(Mathf.Min(others.Left, box.Left), Mathf.Min(others.Top, box.Top),
                    Mathf.Max(others.Right, box.Right), Mathf.Max(others.Bottom, box.Bottom)) : box;
            }
            return all;
        }
    }
}

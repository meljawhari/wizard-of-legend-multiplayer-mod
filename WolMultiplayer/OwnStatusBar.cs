using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using WolMultiplayer.Network;
using ItemWindow = ItemStatusBar.ItemWindow;

namespace WolMultiplayer
{
    // The game has two health bars, each with the relic icons under it: the left one for player 1, the right one for
    // player 2. In a session the left one is the own wizard's on every screen, whoever hosts. The right one stays away:
    // the others are in the list at that place (FriendBars), so everybody sees the same with 2, 3 and 4 players.
    [ModFeature]
    internal static class OwnStatusBar
    {
        private static readonly FieldInfo Holder = AccessTools.Field(typeof(PlayerStatusBar), "player");
        private static readonly FieldInfo Moved = AccessTools.Field(typeof(PlayerStatusBar), "initialized");
        private static readonly FieldInfo Frame = AccessTools.Field(typeof(PlayerStatusBar), "statusBarBG");
        private static readonly MethodInfo ClaimBar = AccessTools.Method(typeof(PlayerStatusBar), "Claim");
        private static readonly Vector3[] Corners = new Vector3[4];

        // Its relic icons were a session's, and have to go before the game alone uses it again.
        private static bool _used;

        internal static Player? HolderOf(PlayerStatusBar bar) => (Player?)Holder.GetValue(bar);

        /// <summary>In screen pixels, y down, with what is above it. Null = it is not shown.</summary>
        internal static ScreenBox? Box
        {
            get
            {
                var bars = GameController.playerStatusBars;
                if (bars == null || bars[0] == null) return null;
                var frame = (Image)Frame.GetValue(bars[0]);
                if (frame == null || !frame.isActiveAndEnabled || !frame.canvas.enabled) return null;
                ScreenBox box = OnScreen(frame.rectTransform, frame.canvas);
                return new ScreenBox(box.Left, 0f, box.Right, box.Bottom);
            }
        }

        private static readonly System.Collections.Generic.List<Graphic> Icons = new System.Collections.Generic.List<Graphic>();

        /// <summary>The relic icons under it, all together. Null = none are shown.</summary>
        internal static ScreenBox? Relics
        {
            get
            {
                var bars = GameController.playerStatusBars;
                if (bars == null || bars[0] == null || bars[0].itemStatusBar == null) return null;
                bars[0].itemStatusBar.GetComponentsInChildren(Icons); // of those that are shown
                ScreenBox? all = null;
                foreach (var icon in Icons)
                {
                    if (!icon.isActiveAndEnabled || icon.canvas == null || !icon.canvas.enabled || icon.color.a * icon.canvasRenderer.GetAlpha() < 0.05f) continue;
                    ScreenBox box = OnScreen(icon.rectTransform, icon.canvas);
                    all = all is ScreenBox so ? so.With(box) : box;
                }
                Icons.Clear(); // or the icons of a run that is over stay in memory
                return all;
            }
        }

        internal static ScreenBox OnScreen(RectTransform part, Canvas canvas)
        {
            part.GetWorldCorners(Corners);
            var root = canvas.rootCanvas;
            var camera = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
            Vector2 low = RectTransformUtility.WorldToScreenPoint(camera, Corners[0]);
            Vector2 high = RectTransformUtility.WorldToScreenPoint(camera, Corners[2]);
            return new ScreenBox(low.x, Screen.height - high.y, high.x, Screen.height - low.y);
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(OwnStatusBar), name);
            h.Patch(AccessTools.Method(typeof(PlayerStatusBar), "ClaimPlayerStatusBar"), prefix: Own(nameof(NewWizardPrefix)));
            h.Patch(AccessTools.Method(typeof(PlayerStatusBar), "ClaimWithoutInit"), prefix: Own(nameof(NewColorPrefix)));
            h.Patch(AccessTools.Method(typeof(Item), "UpdateItemBar"), prefix: Own(nameof(HasIcons)));
            h.Patch(AccessTools.Method(typeof(Item), "RemoveFromItemBar"), prefix: Own(nameof(HasIcons)));
        }

        private static bool NewWizardPrefix(Player newPlayer, ref PlayerStatusBar? __result)
        {
            var bar = GameController.playerStatusBars[0];
            if (!NetManager.SessionActive)
            {
                if (_used && newPlayer.playerID == 0) Empty(bar.itemStatusBar);
                _used &= newPlayer.playerID != 0;
                return true;
            }
            __result = null; // only kept by the wizard, never read
            if (newPlayer.playerID != InputCapture.LocalSlot) return false;
            _used = true;
            Take(bar, newPlayer);
            var icons = bar.itemStatusBar;
            Empty(icons);
            icons.playerID = icons.itemWindow.playerID = newPlayer.playerID;
            PlayerStatusBar.ItemWindows[newPlayer.playerID] = icons.itemWindow;
            __result = bar;
            return false;
        }

        // The portrait takes the color of the outfit.
        private static bool NewColorPrefix(Player __0)
        {
            if (!NetManager.SessionActive) return true;
            var bars = GameController.playerStatusBars;
            if (__0 != null && __0.playerID == InputCapture.LocalSlot && bars != null && bars[0] != null) Take(bars[0], __0);
            return false;
        }

        // The game moves a bar to the right for any but player 1, once.
        private static void Take(PlayerStatusBar bar, Player wizard)
        {
            Moved.SetValue(bar, true);
            ClaimBar.Invoke(bar, new object[] { wizard });
        }

        // For player 1 (the second) Initialize orders the icons from the right edge; here they begin at the left.
        private static void Empty(ItemStatusBar icons)
        {
            ItemWindow window = icons.itemWindow;
            window.playerID = 0;
            window.Initialize(icons.transform, icons);
        }

        // The game writes every wizard's relics to a bar; the others have none.
        // They are still there for a moment when the session is over, and the game does not ask whether they have one.
        private static bool HasIcons(Item __instance)
        {
            if (!__instance.SetParentAsPlayer()) return false;
            int slot = __instance.parentPlayer.playerID;
            return NetManager.SessionActive ? slot == InputCapture.LocalSlot : PlayerStatusBar.ItemWindows[slot] != null;
        }
    }
}

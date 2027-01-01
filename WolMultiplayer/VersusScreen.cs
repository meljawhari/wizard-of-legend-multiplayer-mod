using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // What the game shows on the screen in versus and what is drawn over its windows (names, arrows,
    // expressions, marks) has to stay off: the rows of rounds won, one for every player, and the buttons of
    // the end of a match. All in screen pixels, y down.
    internal static class VersusScreen
    {
        private static readonly AccessTools.FieldRef<PvpController, Transform[]> Rows =
            AccessTools.FieldRefAccess<PvpController, Transform[]>("winCountTransform");
        private static readonly AccessTools.FieldRef<PvpController, GameObject> Buttons =
            AccessTools.FieldRefAccess<PvpController, GameObject>("buttonPrompts");

        private static readonly List<ScreenBox> _scores = new List<ScreenBox>(NetManager.MaxSlots);
        private static readonly List<Graphic> _graphics = new List<Graphic>();
        private static ScreenBox? _prompt;
        private static int _frame = -1;

        /// <summary>One box for every player who has won a round. Empty outside versus.</summary>
        internal static List<ScreenBox> Scores
        {
            get { Look(); return _scores; }
        }

        /// <summary>The buttons at the end of a match. Null: they are not shown.</summary>
        internal static ScreenBox? Prompt
        {
            get { Look(); return _prompt; }
        }

        // Once a frame.
        private static void Look()
        {
            if (_frame == Time.frameCount) return;
            _frame = Time.frameCount;
            _scores.Clear();
            _prompt = null;
            PvpController? match = PvpMatchEnd.Controller;
            if (match == null) return;
            Transform[] rows = Rows(match);
            for (int i = 0; rows != null && i < rows.Length; i++) Add(rows[i]);
            foreach (Transform row in PvpWinTokenWidenPatch.ExtraContainers) Add(row);
            GameObject buttons = Buttons(match);
            if (buttons != null && buttons.activeInHierarchy) _prompt = Around(buttons.transform);
        }

        private static void Add(Transform row)
        {
            if (row != null && Around(row) is ScreenBox box) _scores.Add(box);
        }

        private static ScreenBox? Around(Transform root)
        {
            ScreenBox? all = null;
            root.GetComponentsInChildren(_graphics);
            foreach (Graphic graphic in _graphics)
            {
                if (!graphic.isActiveAndEnabled || graphic.canvas == null || !graphic.canvas.enabled
                    || graphic.color.a * graphic.canvasRenderer.GetAlpha() < 0.05f) continue;
                ScreenBox box = OwnStatusBar.OnScreen(graphic.rectTransform, graphic.canvas);
                // A backdrop or a flash over a large part of the screen: nothing could get out of its way.
                if (box.Width <= 0f || box.Width * box.Height > 0.3f * Screen.width * Screen.height) continue;
                all = all is ScreenBox sum
                    ? new ScreenBox(Mathf.Min(sum.Left, box.Left), Mathf.Min(sum.Top, box.Top),
                        Mathf.Max(sum.Right, box.Right), Mathf.Max(sum.Bottom, box.Bottom))
                    : box;
            }
            return all;
        }
    }
}

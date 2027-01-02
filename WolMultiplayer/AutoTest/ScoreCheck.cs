#if DEBUG
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Whose score somebody reads off this screen: the faces that stand in a row right beside a health bar count for the wizard of that bar.
    // It looks at the pictures only, not at which row of the game they hang in or where the mod wanted them.
    internal static class ScoreCheck
    {
        private const float Reach = 0.6f, Into = 0.3f; // widths of a face: so far may the next one be from the bar or from the one before, and so far on it
        private const float Level = 0.25f;             // heights of a face, from the middle of the bar. So a row that was put a little beside its place is none

        /// <summary>The wins that can be read beside each bar, by slot, and how many faces stand elsewhere.</summary>
        internal static int[] Read(out int elsewhere)
        {
            var read = new int[NetManager.MaxSlots];
            elsewhere = 0;
            var match = PvpMatchEnd.Controller;
            if (match == null) return read;
            var faces = new List<ScreenBox>();
            foreach (var face in match.GetComponentsInChildren<Image>())
            {
                if (face.name != "CapeColor" || !face.isActiveAndEnabled || !face.canvas.enabled) continue;
                ScreenBox box = CanvasPlace.Box(face.canvas, (RectTransform)face.transform.parent);
                if (box.Width > 0f) faces.Add(box);
            }
            if (Bar(GameController.playerStatusBars?[0]) is ScreenBox own) read[InputCapture.LocalSlot] = TakeBeside(own, faces);
            foreach (var row in FriendBars.Shown)
                if (row.Back.isActiveAndEnabled) read[row.Slot] = TakeBeside(OwnStatusBar.OnScreen(row.Back.rectTransform, row.Back.canvas), faces);
            elsewhere = faces.Count;
            return read;
        }

        /// <summary>What a player would read wrong; empty: nothing.</summary>
        internal static string Wrong(int[] wins)
        {
            int[] read = Read(out int elsewhere);
            bool same = elsewhere == 0;
            for (int slot = 0; slot < read.Length; slot++) same &= read[slot] == (slot < wins.Length ? wins[slot] : 0);
            return same ? "" : $"beside the bars by slot: {Join(read)}, elsewhere: {elsewhere}, won: {Join(wins)}";
        }

        internal static string Join(int[] numbers) => string.Join("-", numbers.Select(n => n.ToString()).ToArray());

        private static ScreenBox? Bar(PlayerStatusBar? bar)
        {
            if (bar == null) return null;
            var frame = (Image)AccessTools.Field(typeof(PlayerStatusBar), "statusBarBG").GetValue(bar);
            return frame != null && frame.isActiveAndEnabled ? OwnStatusBar.OnScreen(frame.rectTransform, frame.canvas) : (ScreenBox?)null;
        }

        private static int TakeBeside(ScreenBox bar, List<ScreenBox> faces)
        {
            int taken = 0;
            while (true)
            {
                int next = faces.FindIndex(face => Mathf.Abs(face.Top + face.Bottom - bar.Top - bar.Bottom) * 0.5f < Level * face.Height
                    && Mathf.Max(face.Left - bar.Right, bar.Left - face.Right) is float away && away < Reach * face.Width && away > -Into * face.Width);
                if (next < 0) return taken;
                bar = new ScreenBox(Mathf.Min(bar.Left, faces[next].Left), bar.Top, Mathf.Max(bar.Right, faces[next].Right), bar.Bottom);
                faces.RemoveAt(next);
                taken++;
            }
        }
    }
}
#endif

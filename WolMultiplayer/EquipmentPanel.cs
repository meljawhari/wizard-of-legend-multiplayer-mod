using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace WolMultiplayer
{
    // Where the own open equipment lies on the screen. The game goes on beside it, so names, arrows and
    // the like stay, but OnGUI paints over the game's windows: what would lie on this one has to give way.
    internal static class EquipmentPanel
    {
        private static readonly List<Image> Pictures = new List<Image>();
        private static int _frame = -1;
        private static ScreenBox? _box;

        /// <summary>In screen pixels, y down. Null = it is closed.</summary>
        internal static ScreenBox? Box
        {
            get
            {
                if (_frame == Time.frameCount) return _box;
                _frame = Time.frameCount;
                _box = null;
                var players = GameController.playerScripts;
                int own = SessionLoadout.OwnSlot;
                var hud = players != null && own < players.Length && players[own] != null ? players[own].lowerHUD : null;
                if (hud == null || !hud.equipMenuActive) return _box;
                AddAll(hud.equipMenu.gameObject);
                AddAll(hud.inventoryMenu.gameObject);
                AddAll(hud.outfitMenu.gameObject);
                AddAll(hud.infoWindow);
                return _box;
            }
        }

        private static void AddAll(GameObject part)
        {
            part.GetComponentsInChildren(Pictures); // empties the list first
            foreach (var picture in Pictures)
                if (picture.enabled && picture.color.a > 0.05f) Add(picture);
        }

        internal static bool Hides(ScreenBox box) => Box is ScreenBox panel && box.Overlaps(panel);

        private static void Add(Image picture)
        {
            ScreenBox box = CanvasPlace.Box(picture.canvas, picture.rectTransform);
            _box = _box is ScreenBox all
                ? new ScreenBox(Mathf.Min(all.Left, box.Left), Mathf.Min(all.Top, box.Top), Mathf.Max(all.Right, box.Right), Mathf.Max(all.Bottom, box.Bottom))
                : box;
        }
    }
}

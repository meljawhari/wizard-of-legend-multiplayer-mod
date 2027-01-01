#if DEBUG
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    /// <summary>What is drawn at a shop's shelf and where, as lines for RoomSweepPlan.Differences. Not here: how bright it is
    /// (the game fades goods while enemies are near).</summary>
    internal static class ShelfLook
    {
        /// <summary>Potions and cards float up and down, by 0.2 and 0.3, on each screen in its own time.</summary>
        internal const float Within = 0.4f;

        internal static void AddPictures(List<string> look, string name, StoreItem shelf)
        {
            foreach (var picture in shelf.GetComponentsInChildren<SpriteRenderer>())
            {
                if (!picture.enabled) continue;
                Vector3 at = picture.transform.position, scale = picture.transform.lossyScale;
                // The shadow of a potion grows and shrinks all the time.
                string size = picture.name == "ItemShadow" ? "" : string.Format(CultureInfo.InvariantCulture, " size {0:F1}x{1:F1}", scale.x, scale.y);
                look.Add(RoomSweepPlan.Line($"{name}: {shelf.GetType().Name} {picture.name} {NameOf(picture)}{size}", at.x, at.y));
            }
        }

        /// <summary>The price, or the "x" that a purchase leaves behind.</summary>
        internal static void AddTag(List<string> look, string name, PriceMarker tag)
        {
            var picture = tag.transform.Find("PriceMarkerSprite").GetComponent<SpriteRenderer>();
            string shown = picture.enabled && picture.gameObject.activeInHierarchy ? NameOf(picture) : "not drawn";
            Vector3 at = picture.transform.position;
            look.Add(RoomSweepPlan.Line($"{name}: tag '{tag.GetText()}' {shown}", at.x, at.y));
        }

        private static string NameOf(SpriteRenderer picture) => picture.sprite != null ? picture.sprite.name : "none";
    }
}
#endif

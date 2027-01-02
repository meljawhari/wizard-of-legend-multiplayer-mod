using UnityEngine;

namespace WolMultiplayer
{
    // The one way to ask where a part of a canvas is on the screen (the why: CanvasShare.cs). CanvasPlaceTests finds whoever asks the camera instead.
    internal static class CanvasPlace
    {
        private static readonly Vector3[] Corners = new Vector3[4];

        /// <summary>In screen pixels, y up, as the engine has them.</summary>
        internal static Vector2 Pixel(Canvas canvas, Vector3 world)
        {
            Canvas root = canvas.rootCanvas;
            // One that stands in the world like a wizard does not follow the camera at all.
            if (root.renderMode == RenderMode.WorldSpace) return RectTransformUtility.WorldToScreenPoint(root.worldCamera, world);
            var whole = (RectTransform)root.transform;
            Vector3 at = whole.InverseTransformPoint(world);
            Rect all = whole.rect;
            return new Vector2(CanvasShare.Pixel(at.x, all.xMin, all.width, Screen.width), CanvasShare.Pixel(at.y, all.yMin, all.height, Screen.height));
        }

        /// <summary>In screen pixels, y down.</summary>
        internal static ScreenBox Box(Canvas canvas, Vector3 one, Vector3 other)
        {
            Vector2 a = Pixel(canvas, one), b = Pixel(canvas, other);
            return new ScreenBox(Mathf.Min(a.x, b.x), Screen.height - Mathf.Max(a.y, b.y), Mathf.Max(a.x, b.x), Screen.height - Mathf.Min(a.y, b.y));
        }

        /// <summary>In screen pixels, y down.</summary>
        internal static ScreenBox Box(Canvas canvas, RectTransform part)
        {
            part.GetWorldCorners(Corners);
            return Box(canvas, Corners[0], Corners[2]);
        }
    }
}

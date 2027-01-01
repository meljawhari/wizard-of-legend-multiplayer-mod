using UnityEngine;
using UnityEngine.UI;

namespace WolMultiplayer
{
    // How wide a line would be, asked without changing what the text shows. For NameFit.
    internal static class LineWidth
    {
        /// <summary>In the text's own units.</summary>
        internal static float Of(Text text, string words, int size)
        {
            var how = text.GetGenerationSettings(Vector2.zero);
            how.fontSize = size;
            how.resizeTextForBestFit = false;
            return text.cachedTextGeneratorForLayout.GetPreferredWidth(words, how) / text.pixelsPerUnit;
        }

        /// <summary>The width of the screen in the text's own units, with a little free on both sides.</summary>
        internal static float OfScreen(Text text)
        {
            const float used = 0.96f;
            var canvas = CanvasOf(text);
            if (canvas == null) return float.MaxValue;
            var screen = (RectTransform)canvas.rootCanvas.transform;
            float scale = text.transform.lossyScale.x; // 0 while an animation has not begun
            return screen.rect.width * used * (scale > 0f ? screen.lossyScale.x / scale : 1f);
        }

        /// <summary>Text.canvas is null as long as the line is hidden, and the line about the winner is hidden until it is announced.</summary>
        internal static Canvas? CanvasOf(Text text)
        {
            if (text.canvas != null) return text.canvas;
            for (var at = text.transform; at != null; at = at.parent)
                if (at.GetComponent<Canvas>() is Canvas canvas && canvas != null) return canvas;
            return null;
        }
    }
}

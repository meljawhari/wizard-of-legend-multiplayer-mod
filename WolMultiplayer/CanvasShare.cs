namespace WolMultiplayer
{
    // Where something on a canvas is drawn on the screen, by its share of the canvas. Never by way of the camera: a canvas that hangs on the camera of the
    // world, as that of versus does, follows it only as the picture is drawn. Until then the camera stands at its new place and the canvas at its old one,
    // and each shake of the picture would throw the thing off by as much. No Unity types: the unit tests link this file.
    internal static class CanvasShare
    {
        /// <summary>In pixels from the left or the lower edge.</summary>
        /// <param name="at">On the canvas, in its own units.</param>
        /// <param name="begins">Where the canvas begins, in the same.</param>
        internal static float Pixel(float at, float begins, float size, float screen) => size == 0f ? 0f : (at - begins) / size * screen;
    }
}

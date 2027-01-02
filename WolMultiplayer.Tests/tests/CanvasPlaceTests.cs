// Where a part of a canvas is on the screen, also while the camera has moved on and the canvas has not followed yet.
using System;
using System.Collections.Generic;
using System.IO;
using WolMultiplayer;

namespace WolMultiplayer.Tests
{
    internal static class CanvasPlaceTests
    {
        private const float Width = 1024f, UnitsSeen = 30f;

        // By way of the camera, as until O1155: the world's place of the thing, seen from where the camera stands now.
        private static float ByTheCamera(float world, float camera) => (world - camera + UnitsSeen / 2f) / UnitsSeen * Width;

        // versus-match-chaos 2027-01-01_20-46-27: the score ended at 850 and was found at 869, on the bar that begins at 856.
        [Test]
        private static void AShakeOfTheCameraDoesNotMoveTheScore()
        {
            const float ends = 850f, bar = 856f, canvasAt = 12f;
            float onCanvas = ends / Width * UnitsSeen - UnitsSeen / 2f; // the canvas counts from its middle and stands where the camera was
            foreach (float shake in new[] { 0f, -0.55f, 0.55f })
            {
                float shown = CanvasShare.Pixel(onCanvas, -UnitsSeen / 2f, UnitsSeen, Width);
                T.Check(Math.Abs(shown - ends) < 0.01f && shown < bar, $"shake {shake}: {shown}");
            }
            T.Check(Math.Abs(ByTheCamera(canvasAt + onCanvas, canvasAt) - ends) < 0.01f, "at rest both ways say the same");
            T.Check(ByTheCamera(canvasAt + onCanvas, canvasAt - 0.55f) > bar + 10f, "in a shake the way by the camera finds it on the bar: the counter-example");
        }

        [Test]
        private static void EdgesAndMiddleOfACanvas()
        {
            T.Equal(0f, CanvasShare.Pixel(-240f, -240f, 480f, 1280f), "left edge");
            T.Equal(640f, CanvasShare.Pixel(0f, -240f, 480f, 1280f), "middle");
            T.Equal(1280f, CanvasShare.Pixel(240f, -240f, 480f, 1280f), "right edge");
            T.Equal(0f, CanvasShare.Pixel(5f, 0f, 0f, 1280f), "a canvas without a size yet");
        }

        private static bool AsksTheCamera(string code) => code.Contains("RectTransformUtility.WorldToScreenPoint") || code.Contains(".worldCamera");

        [Test]
        private static void OnlyCanvasPlaceAsksTheCameraOfACanvas()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            T.Check(AsksTheCamera("var camera = root.worldCamera;") && !AsksTheCamera("Camera.main.WorldToScreenPoint(wizard)"), "a wizard in the world is rightly asked for by the camera");
            var asking = new List<string>();
            foreach (string file in Directory.GetFiles(Path.Combine(root, "WolMultiplayer"), "*.cs", SearchOption.AllDirectories))
                if (AsksTheCamera(File.ReadAllText(file))) asking.Add(Path.GetFileName(file));
            T.Equal("CanvasPlace.cs", string.Join(", ", asking.ToArray()), "use CanvasPlace: a canvas follows the camera only as it is drawn");
        }
    }
}

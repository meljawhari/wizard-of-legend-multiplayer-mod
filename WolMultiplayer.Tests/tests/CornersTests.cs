using System;
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class CornersTests
    {
        private static List<string> Walk(float speed, float frameSec, params (float X, float Y)[] way)
        {
            var corners = new Corners();
            var found = new List<string>();
            float x = way[0].X, y = way[0].Y;
            for (int i = 1; i < way.Length; i++)
            {
                float length = (float)Math.Sqrt(Math.Pow(way[i].X - x, 2) + Math.Pow(way[i].Y - y, 2)), fromX = x, fromY = y;
                for (float gone = 0f; gone < length; gone += speed * frameSec)
                    See(fromX + (way[i].X - fromX) * gone / length, fromY + (way[i].Y - fromY) * gone / length);
                See(way[i].X, way[i].Y);
                See(way[i].X, way[i].Y); // a frame without a step of the physics
                (x, y) = way[i];
            }
            return found;

            void See(float atX, float atY)
            {
                if (corners.Turned(atX, atY, out float cornerX, out float cornerY)) found.Add(FormattableString.Invariant($"{cornerX:0.0} {cornerY:0.0}"));
            }
        }

        // boss-sync-last3 2026-12-30_06-42-33, 18.6 s: the host's samples were (10.26, 155.71) and (11.61, 152.61), the guest's between them (12.69, 154.16).
        [Test]
        private static void ACornerOfADashIsWrittenDown()
        {
            foreach (float frame in new[] { 1f / 144f, 1f / 60f, 1f / 30f })
            {
                T.Equal("13.3 153.8", string.Join(", ", Walk(42f, frame, (8.24f, 157f), (13.3f, 153.77f), (11.5f, 152.4f))), "two dashes");
                T.Equal(0, Walk(42f, frame, (8.24f, 157f), (13.3f, 153.77f)).Count, "one way has no corner");
                T.Equal(0, Walk(42f, frame, (0f, 0f), (5f, 0f), (10f, 1f)).Count, "nor has a slight bend");
                T.Equal(0, Walk(5f, frame, (0f, 0f), (5f, 0f), (5f, 5f)).Count, "one that walks has enough samples");
            }
        }

        [Test]
        private static void TheRecorderAsksInEveryFrame()
        {
            if (!(SuiteTests.Root() is string root)) return;
            string code = System.IO.File.ReadAllText(System.IO.Path.Combine(root, "WolMultiplayer", "Diagnostics", "SyncRecorder.cs"));
            int asks = code.IndexOf("foe.Way.Turned(", StringComparison.Ordinal);
            T.Check(asks > 0 && asks < code.IndexOf("if (sample && (fell || !foe.Fallen))", StringComparison.Ordinal), "before the sample of the same frame");
        }
    }
}

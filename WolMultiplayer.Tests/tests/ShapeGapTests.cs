// AutoTest/ShapeGap.cs
using System;
using UnityEngine;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class ShapeGapTests
    {
        private static Vector2[] Box(float x, float y, float halfWide, float halfHigh) => new[]
        {
            new Vector2(x - halfWide, y - halfHigh), new Vector2(x + halfWide, y - halfHigh),
            new Vector2(x + halfWide, y + halfHigh), new Vector2(x - halfWide, y + halfHigh)
        };

        private static void Is(float expected, float got, string what) => T.Check(Math.Abs(expected - got) < 0.001f, $"{what}: {got} instead of {expected}");

        [Test]
        private static void TheGapIsFromEdgeToEdge()
        {
            var wizard = Box(0f, 0f, 0.5f, 1f);
            foreach (var (other, gap, what) in new[]
            {
                (Box(3f, 0f, 1f, 1f), 1.5f, "beside"),
                (Box(3.5f, 5f, 0f, 0f), 5f, "3 and 4 units from a corner"),
                (Box(1f, 0f, 1f, 0.2f), 0f, "one reaches in"),
                (Box(0f, 0f, 5f, 5f), 0f, "all around it"),
                (Box(0f, 0f, 0.1f, 0.1f), 0f, "within it"),
                (Box(0f, 0f, 5f, 0.1f), 0f, "a beam across, no corner inside the other"),
            })
            {
                Is(gap, ShapeGap.Between(wizard, other), what);
                Is(gap, ShapeGap.Between(other, wizard), what + ", the other way round");
            }
        }

        [Test]
        private static void SidewaysCountsTheStartAndTheAngle()
        {
            Vector2 start = new Vector2(1f, 1f), right = new Vector2(1f, 0f);
            Is(0f, ShapeGap.Sideways(start, right, new Vector2(2f, 1f), right, 5f), "the same line, begun further on");
            Is(0.5f, ShapeGap.Sideways(start, right, new Vector2(1f, 1.5f), right, 5f), "beside it");
            Is(3f, ShapeGap.Sideways(start, right, start, new Vector2(0.8f, 0.6f), 5f), "turned");
        }
    }
}

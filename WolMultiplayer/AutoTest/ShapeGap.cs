#if DEBUG
using System;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // crossing: how far an attack is from a wizard's hurt box, both as corners. Without the game, for a unit test.
    internal static class ShapeGap
    {
        /// <summary>Units between two outlines, 0 if they touch or one is inside the other.</summary>
        internal static float Between(Vector2[] a, Vector2[] b)
        {
            if (Holds(a, b[0]) || Holds(b, a[0])) return 0f;
            float least = float.MaxValue;
            for (int i = 0; i < a.Length; i++)
                for (int k = 0; k < b.Length; k++)
                {
                    Vector2 a1 = a[i], a2 = a[(i + 1) % a.Length], b1 = b[k], b2 = b[(k + 1) % b.Length];
                    if (Side(a1, a2, b1) * Side(a1, a2, b2) < 0f && Side(b1, b2, a1) * Side(b1, b2, a2) < 0f) return 0f;
                    least = Math.Min(least, Math.Min(Far(b1, a1, a2), Far(a1, b1, b2)));
                }
            return least;
        }

        /// <summary>How far beside the first way the second one passes, at that distance from the first one's start. The ways have length 1.</summary>
        internal static float Sideways(Vector2 start, Vector2 way, Vector2 otherStart, Vector2 otherWay, float at)
        {
            float x = start.x + way.x * at - otherStart.x, y = start.y + way.y * at - otherStart.y;
            return Math.Abs(x * otherWay.y - y * otherWay.x);
        }

        // On which side of the line through a and b, 0 = on it.
        private static float Side(Vector2 a, Vector2 b, Vector2 p) => (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);

        private static bool Holds(Vector2[] shape, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, k = shape.Length - 1; i < shape.Length; k = i++)
                if (shape[i].y > p.y != shape[k].y > p.y
                    && p.x < (shape[k].x - shape[i].x) * (p.y - shape[i].y) / (shape[k].y - shape[i].y) + shape[i].x) inside = !inside;
            return inside;
        }

        private static float Far(Vector2 p, Vector2 a, Vector2 b)
        {
            float x = b.x - a.x, y = b.y - a.y, length = x * x + y * y;
            float share = length > 0f ? Math.Max(0f, Math.Min(1f, ((p.x - a.x) * x + (p.y - a.y) * y) / length)) : 0f;
            x = a.x + share * x - p.x;
            y = a.y + share * y - p.y;
            return (float)Math.Sqrt(x * x + y * y);
        }
    }
}
#endif

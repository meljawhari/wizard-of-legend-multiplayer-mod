using System;
using UnityEngine;

namespace WolMultiplayer.Network
{
    // Start places on a circle, so that nobody begins closer to an opponent than the others do.
    internal static class FairPlaces
    {
        private static readonly float[] Shares = { 1f, 0.8f, 0.6f, 0.4f };          // of the circle's radius
        private static readonly int[] Turns = { 0, 15, -15, 30, -30, 45, -45 };    // degrees

        /// <summary>The game's two places, or for more players a ring through them. When something
        /// stands in the way the whole ring turns or shrinks, so it stays even.</summary>
        internal static Vector2[] Around(Vector2 first, Vector2 second, int count, Func<Vector2, Vector2, bool> free)
        {
            if (count <= 2) return new[] { first, second };
            var middle = new Vector2((first.x + second.x) / 2f, (first.y + second.y) / 2f);
            foreach (float share in Shares)
                foreach (int turn in Turns)
                {
                    Vector2[] ring = Ring(middle, first - middle, count, share, turn);
                    if (Array.TrueForAll(ring, place => free(middle, place))) return ring;
                }
            // No room at all: the game's own places are always good.
            var shared = new Vector2[count];
            for (int i = 0; i < count; i++) shared[i] = i % 2 == 0 ? first : second;
            return shared;
        }

        /// <summary>Of these free places the one whose nearest wizard is furthest away, the first of equal ones. Null: there is none.</summary>
        internal static Vector2? Furthest(System.Collections.Generic.IEnumerable<Vector2> places, System.Collections.Generic.ICollection<Vector2> wizards)
        {
            const float AsFar = 0.01f;
            Vector2? best = null;
            float most = 0f;
            foreach (var place in places)
            {
                float nearest = float.MaxValue;
                foreach (var wizard in wizards)
                {
                    float x = place.x - wizard.x, y = place.y - wizard.y;
                    nearest = Math.Min(nearest, (float)Math.Sqrt(x * x + y * y));
                }
                if (best != null && nearest <= most + AsFar) continue;
                best = place;
                most = nearest;
            }
            return best;
        }

        private static Vector2[] Ring(Vector2 middle, Vector2 spoke, int count, float share, int turn)
        {
            var ring = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                // Of four, the first two stand opposite each other, as when they play alone.
                int step = count == 4 ? new[] { 0, 2, 1, 3 }[i] : i;
                double angle = (step * 360.0 / count + turn) * Math.PI / 180.0;
                float cos = (float)Math.Cos(angle) * share, sin = (float)Math.Sin(angle) * share;
                ring[i] = middle + new Vector2(spoke.x * cos - spoke.y * sin, spoke.x * sin + spoke.y * cos);
            }
            return ring;
        }
    }
}

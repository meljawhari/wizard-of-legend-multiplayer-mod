// Where the wizards begin a versus round.
using System;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class FairPlacesTests
    {
        private static readonly Vector2 Left = new Vector2(19f, -22f), Right = new Vector2(29f, -22f); // the game's arena

        private static float Distance(Vector2 a, Vector2 b) =>
            (float)Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y));

        private static float Nearest(Vector2[] places, int own)
        {
            float nearest = float.MaxValue;
            for (int i = 0; i < places.Length; i++)
                if (i != own) nearest = Math.Min(nearest, Distance(places[i], places[own]));
            return nearest;
        }

        private static void CheckEven(Vector2[] places, float atLeast, string what)
        {
            for (int i = 0; i < places.Length; i++)
            {
                float nearest = Nearest(places, i);
                T.Check(Math.Abs(nearest - Nearest(places, 0)) < 0.01f, $"{what}: place {i} is as near as place 0");
                T.Check(nearest >= atLeast, $"{what}: nearest opponent {nearest}");
            }
        }

        // SetDownBeside: who joins, and everybody as a level begins.
        [Test]
        private static void NobodyIsSetDownInsideAnother()
        {
            var first = new Vector2(5f, 3f);
            var around = new System.Collections.Generic.List<Vector2>();
            foreach (var (x, y) in new[] { (-1f, 0f), (1f, 0f), (0f, 1f), (0f, -1f), (-0.7f, -0.7f), (-0.7f, 0.7f), (0.7f, -0.7f), (0.7f, 0.7f) }) around.Add(new Vector2(first.x + x, first.y + y));
            var wizards = new System.Collections.Generic.List<Vector2> { first };
            for (int i = 1; i < 4; i++)
            {
                Vector2 place = FairPlaces.Furthest(around, wizards)!.Value;
                foreach (var wizard in wizards) T.Check(Distance(place, wizard) > 0.9f, $"wizard {i} at {place.x}, {place.y}, another at {wizard.x}, {wizard.y}");
                wizards.Add(place);
            }
            // A corridor: one wizard in the middle, one on the left.
            var narrow = new[] { new Vector2(4f, 3f), new Vector2(6f, 3f) };
            T.Check(Distance(FairPlaces.Furthest(narrow, new[] { first, new Vector2(4f, 3f) })!.Value, new Vector2(6f, 3f)) < 0.001f, "the free end");
            T.Check(FairPlaces.Furthest(new Vector2[0], new[] { first }) == null, "no room: the game's own way");
        }

        [Test]
        private static void TwoStandWhereTheGamePutsThem()
        {
            Vector2[] places = FairPlaces.Around(Left, Right, 2, (middle, place) => false);
            T.Check(Distance(places[0], Left) < 0.001f && Distance(places[1], Right) < 0.001f, "unchanged");
        }

        [Test]
        private static void ThreeAndFourAreSpreadEvenly()
        {
            Vector2[] three = FairPlaces.Around(Left, Right, 3, (middle, place) => true);
            CheckEven(three, 8.6f, "three");
            T.Check(Distance(three[0], Left) < 0.001f, "the first stays");
            Vector2[] four = FairPlaces.Around(Left, Right, 4, (middle, place) => true);
            CheckEven(four, 7f, "four");
            T.Check(Distance(four[0], Left) < 0.001f && Distance(four[1], Right) < 0.001f, "the first two stay");
        }

        [Test]
        private static void ARingInTheWayOfSomethingTurnsOrShrinksAsAWhole()
        {
            // A pillar where the third of four would stand, then a narrow arena.
            Vector2[] turned = FairPlaces.Around(Left, Right, 4, (middle, place) =>
                Distance(place, new Vector2(24f, -17f)) > 1f);
            CheckEven(turned, 7f, "turned");
            Vector2[] narrow = FairPlaces.Around(Left, Right, 4, (middle, place) => Math.Abs(place.y + 22f) < 3f);
            CheckEven(narrow, 4f, "narrow");
            foreach (Vector2 place in narrow) T.Check(Math.Abs(place.y + 22f) < 3f, "inside the narrow arena");
        }

        [Test]
        private static void WithoutAnyRoomTheGamesPlacesAreUsed()
        {
            foreach (Vector2 place in FairPlaces.Around(Left, Right, 4, (middle, at) => false))
                T.Check(Distance(place, Left) < 0.001f || Distance(place, Right) < 0.001f, "one of the two");
        }
    }
}

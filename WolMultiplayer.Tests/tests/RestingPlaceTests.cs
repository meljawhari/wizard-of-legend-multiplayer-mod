// Network/RestingPlace.cs: where an explosive barrel lies after blows have pushed it.
using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class RestingPlaceTests
    {
        private const float Frame = 1f / 60f;

        [Test]
        private static void TheHostTellsOnceWhereItCameToRest()
        {
            var place = new RestingPlace(270.5f, -232f, 0f);
            int told = 0;
            float x = 270.5f, at = -1f, stopped = -1f;
            for (int i = 1; i < 120; i++)
            {
                float now = i * Frame;
                if (i > 30 && i <= 50) x += 0.05f; // a blow pushes it for a third of a second
                if (i == 50) stopped = now;
                if (!place.ToTell(x, -232f, now)) continue;
                told++;
                at = now;
            }
            T.Equal(1, told, "times");
            T.Check(at - stopped >= RestingPlace.RestSec - 0.001f && at - stopped < RestingPlace.RestSec + 2 * Frame, $"told {at - stopped} s after it stopped");
            T.Check(Math.Abs(place.X - 271.5f) < 0.001f && place.Y == -232f, "where it lies");
        }

        [Test]
        private static void ALittleShakeIsNotTold()
        {
            var place = new RestingPlace(0f, 0f, 0f);
            for (int i = 1; i < 60; i++) T.Check(!place.ToTell(i % 2 * 0.05f, 0f, i * 0.2f), "it stays there");
        }

        // Runs until it lies at the host's place; how long that took.
        private static float Carried(RestingPlace place, float x, float y, float from, float limit = 3f)
        {
            float longest = 0f;
            for (int i = 1; i * Frame < limit; i++)
            {
                float wasX = x, wasY = y;
                place.Goes(ref x, ref y, from + i * Frame, Frame);
                longest = Math.Max(longest, (float)Math.Sqrt((x - wasX) * (x - wasX) + (y - wasY) * (y - wasY)));
                if (Math.Abs(x - place.X) > 0.001f || Math.Abs(y - place.Y) > 0.001f) continue;
                T.Check(longest < 1f, $"it glides: at most {longest} in a frame");
                return i * Frame;
            }
            return limit;
        }

        [Test]
        private static void AGuestsGoesThereAsSoonAsItLiesStill()
        {
            var place = new RestingPlace(0f, 0f, 0f);
            place.Told(4f, 1f);
            float took = Carried(place, 1f, 1f, 10f);
            T.Check(took > RestingPlace.CarrySec && took < RestingPlace.RestSec + RestingPlace.CarrySec + 4 * Frame, $"after {took} s");
        }

        [Test]
        private static void OneThatMovedOnlyHereGoesBackAfterAWhile()
        {
            var place = new RestingPlace(0f, 0f, 0f);
            float took = Carried(place, 2f, 0f, 10f);
            T.Check(took >= RestingPlace.GraceSec && took < RestingPlace.GraceSec + RestingPlace.CarrySec + 4 * Frame, $"after {took} s");
        }

        [Test]
        private static void ItIsLeftAloneWhileItSlidesAndWhereItBelongs()
        {
            var place = new RestingPlace(0f, 0f, 0f);
            place.Told(5f, 0f);
            float y = 0f;
            for (int i = 1; i < 60; i++)
            {
                float x = i * 0.1f;
                T.Check(!place.Goes(ref x, ref y, i * Frame, Frame), "it slides");
            }
            var home = new RestingPlace(0f, 0f, 0f);
            for (int i = 1; i < 200; i++)
            {
                float x = 0.05f;
                T.Check(!home.Goes(ref x, ref y, i * Frame, Frame), "near enough");
            }
        }

        // Another barrel lies there on this screen, and the engine pushes it out again.
        [Test]
        private static void OneThatCannotStayThereDoesNotTremble()
        {
            var place = new RestingPlace(0f, 0f, 0f);
            place.Told(1f, 0f);
            float x = 0f, y = 0f;
            int carries = 0;
            bool going = false;
            for (int i = 1; i < 600; i++)
            {
                bool goes = place.Goes(ref x, ref y, i * Frame, Frame);
                if (goes && !going) carries++;
                going = goes;
                if (!goes && x > 0.99f) x = 0.6f;
            }
            T.Check(carries >= 2 && carries <= 10, $"{carries} times in ten seconds");
        }
    }
}

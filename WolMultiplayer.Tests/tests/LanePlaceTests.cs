// AutoTest/LanePlace.cs
using System;
using System.Collections.Generic;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class LanePlaceTests
    {
        // Shaped like the first room of a run: only the two sides and the corridors are long enough. The nearest rooms are not in it.
        private static readonly string[] FirstRoom =
        {
            "  ................  ",
            "  ................  ",
            "...     ....     ...",
            "...     ....     ...",
            "...     ....     ...",
            "...     ....     ...",
            "...  ..........  ...",
            "...  ..........  ...",
            "...  ..........  ...",
            "....................",
            "....................",
            "...  ..........  ...",
            "...  ..........  ...",
            "...  ..........  ...",
            "...     ....     ...",
            "...     ....     ...",
            "...     ....     ...",
            "...     ....     ...",
            "  ................  ",
            "  ................  ",
        };

        // The rows go down, as in the game: row 0 is y -1 to 0.
        private static Func<int, int, bool> On(string[] map) =>
            (x, y) => -y - 1 >= 0 && -y - 1 < map.Length && x >= 0 && x < map[-y - 1].Length && map[-y - 1][x] == '.';

        private static List<KeyValuePair<float, float>> Things(params float[] at)
        {
            var things = new List<KeyValuePair<float, float>>();
            for (int i = 0; i < at.Length; i += 2) things.Add(new KeyValuePair<float, float>(at[i], at[i + 1]));
            return things;
        }

        [Test]
        private static void TheFirstRoomHasAPlaceForTheBarrel()
        {
            var chests = Things(13f, -10f, 7f, -10f, 10f, -7f, 10f, -13f); // as chest-sync drops them
            var free = On(FirstRoom);
            T.Check(LanePlace.Find(free, 10f, -8f, 26f, 6, chests, 4.5f, out var lane), "none found");
            for (int step = 0; step < 6; step++)
                for (int beside = -1; beside <= 1; beside++)
                    T.Check(free(lane.X + step * lane.WayX + beside * lane.WayY, lane.Y + step * lane.WayY + beside * lane.WayX),
                        $"not free {step} along, {beside} beside, from {lane.X}, {lane.Y} by {lane.WayX}, {lane.WayY}");
        }

        [Test]
        private static void ANarrowWayIsTakenOnlyIfThereIsNoWideOne()
        {
            string[] map = { "......  ......", "        ......", "        ......" };
            T.Check(LanePlace.Find(On(map), 0f, 0f, 20f, 6, Things(), 0f, out var lane) && lane.X >= 8 && lane.Y == -2, $"wide: {lane.X}, {lane.Y}");
            T.Check(LanePlace.Find(On(map), 0f, 0f, 5f, 6, Things(), 0f, out lane) && lane.X == 0 && lane.Y == -1 && lane.WayX == 1, $"narrow: {lane.X}, {lane.Y}");
        }

        [Test]
        private static void NothingIsFoundTooFarAwayTooShortOrTooCloseToAThing()
        {
            string[] map = { "......" };
            T.Check(!LanePlace.Find(On(map), 40f, 0f, 20f, 6, Things(), 0f, out _), "too far away");
            T.Check(!LanePlace.Find(On(map), 0f, 0f, 20f, 7, Things(), 0f, out _), "too short");
            T.Check(!LanePlace.Find(On(map), 0f, 0f, 20f, 6, Things(3f, -3f), 4.5f, out _), "a thing beside the way");
        }
    }
}

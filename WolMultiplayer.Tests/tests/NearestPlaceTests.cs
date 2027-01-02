// Names of the other wizards and arrows to those out of sight: where they go if something is there, and which way an arrow points then.
using System;
using System.Collections.Generic;
using WolMultiplayer;

namespace WolMultiplayer.Tests
{
    internal static class NearestPlaceTests
    {
        // 16:9, 4:3, 21:9 and a small, low one; with the size of one art pixel there.
        private static readonly float[][] Screens = { new[] { 1920f, 1080f, 3f }, new[] { 1024f, 768f, 2f }, new[] { 2560f, 1080f, 3f }, new[] { 1398f, 586f, 2f } };

        // What can be on a screen in a match or a run, as the game has it: own bar, its relics, list of friends, map, boss bar, notice, rows of the score, ping.
        private static Dictionary<string, ScreenBox> Things(float wide, float high)
        {
            float u = high / 1080f, right = wide - 1920f * u;
            return new Dictionary<string, ScreenBox>
            {
                { "bar", new ScreenBox(64f * u, 0f, 389f * u, 134f * u) }, { "relics", new ScreenBox(67f * u, 147f * u, 186f * u, 205f * u) },
                { "list", new ScreenBox(right + 1604f * u, 0f, right + 1851f * u, 252f * u) }, { "ping", new ScreenBox(wide - 80f * u, 0f, wide, 26f * u) },
                { "map", new ScreenBox(0.018f * wide, 0.212f * high, 0.208f * wide, 0.512f * high) }, { "boss", new ScreenBox(wide * 0.4f, 0.05f * high, wide * 0.6f, 0.14f * high) },
                { "notice", new ScreenBox(wide * 0.5f - 150f * u, 0.108f * high, wide * 0.5f + 150f * u, 0.14f * high) },
                { "score 0", new ScreenBox(479f * u, 32f * u, 554f * u, 107f * u) }, { "score 1", new ScreenBox(right + 1268f * u, 32f * u, right + 1343f * u, 107f * u) },
                { "score 2", new ScreenBox(right + 806f * u, 272f * u, right + 881f * u, 347f * u) },
            };
        }

        private struct Column { internal float Width, Height, ArrowDown, Margin, Room; }
        private static Column Of(float pixel, float letters) => new Column
            { Width = letters * pixel, Height = 23f * pixel, ArrowDown = 3.5f * pixel, Margin = 6f * pixel, Room = 4f * pixel };

        private static ScreenBox Edge(float[] screen, float wayX, float wayY, Column c) =>
            ScreenEdge.AtEdge(screen[0], screen[1], wayX, wayY, c.Width, c.Height, c.ArrowDown, c.Margin);

        [Test]
        private static void ArrowsTouchTheEdgeTheyPointTo()
        {
            foreach (float[] screen in Screens)
            {
                Column c = Of(screen[2], 40f);
                ScreenBox box = Edge(screen, 5000f, 0f, c);
                T.Check(Math.Abs(box.Right - (screen[0] - c.Margin)) <= 1f && Math.Abs(box.Top + c.ArrowDown - screen[1] / 2f) <= 1f, "right");
                box = Edge(screen, 0f, 5000f, c);
                T.Check(Math.Abs(box.Left + c.Width / 2f - screen[0] / 2f) <= 1f && Math.Abs(box.Bottom - (screen[1] * 0.85f - c.Margin)) <= 1.5f, "above the arcana and money");
                box = Edge(screen, 0f, -5000f, c);
                T.Check(Math.Abs(box.Top - (screen[1] * 0.1f + c.Margin)) <= 1.5f, "below the health bars");
            }
        }

        // Every direction, near and far, in every window, with nothing, each thing alone and all of them together, for three friends in the same direction: the arrows are
        // free and on the screen, and each points at its friend from where it is. By the way from the middle of the screen, as it was, the worst is far off.
        [Test]
        private static void EveryArrowPointsAtItsFriendFromWhereItIs()
        {
            float worstBefore = 0f;
            foreach (float[] screen in Screens)
            {
                float wide = screen[0], high = screen[1];
                Column c = Of(screen[2], 52f);
                var things = Things(wide, high);
                var sets = new List<KeyValuePair<string, List<ScreenBox>>> { new KeyValuePair<string, List<ScreenBox>>("nothing", new List<ScreenBox>()),
                    new KeyValuePair<string, List<ScreenBox>>("everything", new List<ScreenBox>(things.Values)) };
                foreach (var one in things) sets.Add(new KeyValuePair<string, List<ScreenBox>>(one.Key, new List<ScreenBox> { one.Value }));
                ScreenBox within = ScreenEdge.ForArrows(wide, high, c.Margin);
                foreach (var set in sets)
                    foreach (float far in new[] { 1.05f, 1.5f, 4f })
                        for (int degrees = 0; degrees < 360; degrees += 3)
                        {
                            double angle = degrees * Math.PI / 180.0;
                            float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
                            float edge = Math.Min(wide / 2f / Math.Max(Math.Abs(cos), 0.001f), high / 2f / Math.Max(Math.Abs(sin), 0.001f));
                            float wayX = cos * edge * far, wayY = sin * edge * far;
                            var taken = new List<ScreenBox>(set.Value);
                            var places = new NearestPlace(3);
                            for (int friend = 0; friend < 3; friend++)
                            {
                                string where = $"friend {friend} at {degrees}, {far} screens away, {wide}x{high}, {set.Key}";
                                ScreenBox right = Edge(screen, wayX, wayY, c), box = places.Find(friend, right, taken, within, c.Room);
                                T.Check(!taken.Exists(box.Overlaps), "on something: " + where);
                                T.Check(box.Left >= within.Left && box.Right <= within.Right && box.Top >= within.Top && box.Bottom <= within.Bottom, "past the edge: " + where);
                                T.Check(places.IsAside(friend) == (box.Left != right.Left || box.Top != right.Top) && (!places.IsAside(friend) || taken.Exists(right.Overlaps)), "moved without need: " + where);
                                float x = box.Left + c.Width / 2f, y = box.Top + c.ArrowDown;
                                float points = PointsTo.Degrees(x, y, wide / 2f + wayX, high / 2f + wayY);
                                // Going on that way from the arrow one comes past the friend at no distance.
                                double off = (wide / 2f + wayX - x) * Math.Sin(points * Math.PI / 180.0) - (high / 2f + wayY - y) * Math.Cos(points * Math.PI / 180.0);
                                T.Check(Math.Abs(off) < 0.1, "past its friend: " + where);
                                float before = PointsTo.Apart(points, degrees);
                                worstBefore = Math.Max(worstBefore, before);
                                if (friend == 0 && !places.IsAside(0)) T.Check(before < 4f, $"on its right place it is on the line from the middle, {before} degrees: {where}");
                                taken.Add(box);
                            }
                        }
            }
            T.Check(worstBefore > 45f, $"the way from the middle of the screen was off by up to {worstBefore} degrees");
        }

        // The owner's picture, 1920 x 1081, 2027-01-01: the name went to the side of the own bar and then of the face beside it.
        [Test]
        private static void ANameGoesBelowTheBarAndNotFarToTheSide()
        {
            var bar = new ScreenBox(64f, 0f, 389f, 134f);
            var score = new ScreenBox(479f, 32f, 554f, 107f);
            var body = new ScreenBox(316f, 204f, 374f, 319f);
            var name = new ScreenBox(309f, 101f, 381f, 146f);
            var old = name;
            ScreenEdge.Beside(ref old, new ScreenBox(51f, 0f, 402f, 134f), 1920f);
            ScreenEdge.BesideAll(ref old, new List<ScreenBox> { new ScreenBox(466f, 32f, 567f, 107f) }, 1920f);
            T.Check(old.Left - name.Left > 90f, $"as it was: {old.Left - name.Left} to the side");
            var box = new NearestPlace(4).Find(1, name, new List<ScreenBox> { bar, score, body }, new ScreenBox(0f, 0f, 1920f, 1081f), 12f);
            T.Check(box.Left == 309f && box.Top == 134f && box.Bottom <= body.Top, $"right below the bar: {box.Left},{box.Top}");
        }

        [Test]
        private static void ANameThatHasNoRoomAboveGoesBesideOrBelowItsWizard()
        {
            var screen = new ScreenBox(0f, 0f, 1920f, 1080f);
            var body = new ScreenBox(900f, 20f, 958f, 135f);
            var box = new NearestPlace(4).Find(1, new ScreenBox(889f, -83f, 969f, -38f), new List<ScreenBox> { body }, screen, 12f);
            T.Check(!box.Overlaps(body) && box.Top == 0f && (box.Left == 958f || box.Right == 900f), $"beside it: {box.Left},{box.Top}");
            // Longer than to the lower end of the body: below it.
            box = new NearestPlace(4).Find(1, new ScreenBox(729f, -83f, 1129f, -38f), new List<ScreenBox> { body }, screen, 12f);
            T.Check(box.Top == 135f && box.Left == 729f, $"below it: {box.Left},{box.Top}");
        }

        // Whatever is free is found: the nearest of all whole places, looked through one by one.
        [Test]
        private static void ThereIsNoNearerPlace()
        {
            var random = new Random(5);
            var within = new ScreenBox(0f, 0f, 90f, 60f);
            int aside = 0, full = 0;
            for (int round = 0; round < 400; round++)
            {
                var taken = new List<ScreenBox>();
                for (int i = random.Next(1, 8); i > 0; i--)
                {
                    int left = random.Next(-5, 85), top = random.Next(-5, 55);
                    taken.Add(new ScreenBox(left, top, left + random.Next(5, 40), top + random.Next(5, 30)));
                }
                var right = new ScreenBox(random.Next(0, 70), random.Next(0, 50), 0f, 0f);
                right.Right = right.Left + 20f;
                right.Bottom = right.Top + 10f;
                double least = double.MaxValue;
                for (int left = 0; left <= 70; left++)
                    for (int top = 0; top <= 50; top++)
                    {
                        var at = new ScreenBox(left, top, left + 20f, top + 10f);
                        if (!taken.Exists(at.Overlaps)) least = Math.Min(least, Math.Sqrt((left - right.Left) * (left - right.Left) + (top - right.Top) * (top - right.Top)));
                    }
                var places = new NearestPlace(1);
                var box = places.Find(0, right, taken, within, 4f);
                if (least == double.MaxValue) { full++; T.Check(box.Left == right.Left && box.Top == right.Top, "no room at all: where it belongs"); continue; }
                double far = Math.Sqrt((box.Left - right.Left) * (box.Left - right.Left) + (box.Top - right.Top) * (box.Top - right.Top));
                T.Check(!taken.Exists(box.Overlaps) && Math.Abs(far - least) < 0.01, $"round {round}: {far} instead of {least}");
                if (far > 0.0) aside++;
            }
            T.Check(aside > 100 && full < 200, $"{aside} had to give way, {full} without any room");
        }

        // A wizard or a thing that trembles by a pixel, at every place around a thing: the name comes to rest and does not jump to and fro.
        [Test]
        private static void NothingJumpsWhenSomethingTrembles()
        {
            var screen = new ScreenBox(0f, 0f, 800f, 600f);
            var things = new List<ScreenBox> { new ScreenBox(300f, 200f, 400f, 260f), new ScreenBox(410f, 190f, 480f, 250f), new ScreenBox(290f, 300f, 420f, 340f) };
            int aside = 0;
            for (int x = 200; x < 500; x += 3)
                for (int y = 130; y < 360; y += 3)
                    foreach (bool across in new[] { true, false })
                    {
                        var places = new NearestPlace(1);
                        float lastX = 0f, lastY = 0f;
                        int jumps = 0, soon = 0;
                        for (int picture = 0; picture < 120; picture++)
                        {
                            float left = x + (across ? picture % 2 : 0), top = y + (across ? 0 : picture % 2);
                            ScreenBox box = places.Find(0, new ScreenBox(left, top, left + 72f, top + 45f), things, screen, 12f);
                            T.Check(!things.Exists(box.Overlaps), $"on something at {x},{y}");
                            if (picture > 0 && Math.Abs(box.Left - lastX) + Math.Abs(box.Top - lastY) > 2.5f) { jumps++; if (picture < 20) soon++; }
                            lastX = box.Left;
                            lastY = box.Top;
                        }
                        if (places.IsAside(0)) aside++;
                        T.Check(soon <= 1 && jumps <= 2, $"{jumps} jumps at {x},{y}, {soon} of them in the first 20 pictures"); // the second: a narrow place after its moment
                    }
            T.Check(aside > 1000, $"{aside} places at which it had to give way");
        }

        // arrows-4p 2027-01-01_18-51-33 (1344x576): the name had given way to other names, then its wizard stood below the own bar. Between bar and wizard were 37 pixels for a name
        // of 30: too little room for one that had given way before, so it stood 54 pixels to the side for good, with the place 23 further down free.
        [Test]
        private static void ANarrowPlaceIsTakenAfterAMoment()
        {
            var screen = new ScreenBox(0f, 0f, 1344f, 576f);
            var places = new NearestPlace(1);
            places.Find(0, new ScreenBox(600f, 200f, 668f, 230f), new List<ScreenBox> { new ScreenBox(590f, 205f, 680f, 235f) }, screen, 8f); // up
            T.Check(places.IsAside(0), "it gave way before");
            var things = new List<ScreenBox> { new ScreenBox(46f, 40f, 274.6f, 95.5f), new ScreenBox(239f, 133f, 270f, 194f) };
            ScreenBox box = default;
            int moves = 0;
            for (int picture = 0; picture < 90; picture++)
            {
                float was = box.Left + box.Top;
                box = places.Find(0, new ScreenBox(220f, 73f, 288f, 103f), things, screen, 8f);
                if (picture > 0 && box.Left + box.Top != was) moves++;
            }
            T.Check(box.Left == 220f && box.Top == 96f, $"at {box.Left},{box.Top}");
            T.Check(moves <= 1, $"{moves} moves");

            // The right place itself, with a bar 5 pixels above it.
            things = new List<ScreenBox> { new ScreenBox(46f, 40f, 274.6f, 68f) };
            for (int picture = 0; picture < 90; picture++) box = places.Find(0, new ScreenBox(220f, 73f, 288f, 103f), things, screen, 8f);
            T.Check(box.Top == 73f && !places.IsAside(0), $"at {box.Left},{box.Top}, not where it belongs");
        }

        // The same for every place and whatever it gave way to before: after a second it is as near as one that never gave way, but for the room that leaving costs.
        [Test]
        private static void WhatWasBeforeKeepsNothingFarAway()
        {
            var screen = new ScreenBox(0f, 0f, 800f, 600f);
            var things = new List<ScreenBox> { new ScreenBox(300f, 200f, 400f, 260f), new ScreenBox(410f, 190f, 480f, 250f), new ScreenBox(290f, 300f, 420f, 340f) };
            var befores = new[] { new ScreenBox(290f, 400f, 380f, 440f), new ScreenBox(290f, 425f, 380f, 470f), new ScreenBox(250f, 380f, 310f, 480f), new ScreenBox(365f, 380f, 430f, 480f) };
            int aside = 0;
            for (int x = 200; x < 500; x += 4)
                for (int y = 130; y < 360; y += 4)
                {
                    var right = new ScreenBox(x, y, x + 72f, y + 45f);
                    ScreenBox fresh = new NearestPlace(1).Find(0, right, things, screen, 12f);
                    foreach (ScreenBox before in befores)
                    {
                        var places = new NearestPlace(1);
                        places.Find(0, new ScreenBox(300f, 410f, 372f, 455f), new List<ScreenBox> { before }, screen, 12f);
                        T.Check(places.IsAside(0), "it gave way before");
                        ScreenBox box = default;
                        for (int picture = 0; picture < 70; picture++) box = places.Find(0, right, things, screen, 12f);
                        double more = Far(box, right) - Far(fresh, right);
                        T.Check(more <= 12.01f, $"{more:F0} pixels further away than it has to be, at {x},{y}");
                        if (places.IsAside(0)) aside++;
                    }
                }
            T.Check(aside > 1000, $"{aside} places at which it had to give way");
        }

        private static double Far(ScreenBox one, ScreenBox other) => Math.Sqrt((one.Left - other.Left) * (one.Left - other.Left) + (one.Top - other.Top) * (one.Top - other.Top));

        // A place that is free in every other picture only is never one of those.
        [Test]
        private static void APlaceThatComesAndGoesIsNotTaken()
        {
            var screen = new ScreenBox(0f, 0f, 1344f, 576f);
            var places = new NearestPlace(1);
            places.Find(0, new ScreenBox(600f, 200f, 668f, 230f), new List<ScreenBox> { new ScreenBox(590f, 205f, 680f, 235f) }, screen, 8f); // up
            float last = 0f;
            int moves = 0;
            for (int picture = 0; picture < 300; picture++)
            {
                var things = new List<ScreenBox> { new ScreenBox(46f, 40f, 274.6f, 95.5f), new ScreenBox(239f, picture % 2 == 0 ? 129f : 125f, 270f, 194f) };
                ScreenBox box = places.Find(0, new ScreenBox(220f, 73f, 288f, 103f), things, screen, 8f);
                if (picture > 0 && Math.Abs(box.Left + box.Top - last) > 2.5f) moves++;
                last = box.Left + box.Top;
            }
            T.Check(moves <= 1, $"{moves} moves");
        }

        // And once whatever was in the way is gone it is back where it belongs.
        [Test]
        private static void ItComesBack()
        {
            var screen = new ScreenBox(0f, 0f, 800f, 600f);
            var places = new NearestPlace(1);
            var right = new ScreenBox(300f, 200f, 372f, 245f);
            places.Find(0, right, new List<ScreenBox> { new ScreenBox(290f, 190f, 390f, 240f) }, screen, 12f);
            T.Check(places.IsAside(0), "it gave way");
            places.Find(0, right, new List<ScreenBox> { new ScreenBox(290f, 90f, 390f, 195f) }, screen, 12f);
            T.Check(places.IsAside(0), "not for 5 pixels of room");
            var back = places.Find(0, right, new List<ScreenBox> { new ScreenBox(290f, 90f, 390f, 180f) }, screen, 12f);
            T.Check(!places.IsAside(0) && back.Left == 300f && back.Top == 200f, "back");
        }

        [Test]
        private static void AMarkAtTheEdgeTurnsToItsSpot()
        {
            bool turned = false;
            T.Equal(0f, PointsTo.Mark(100f, 100f, 100f, 118f, 27f, ref turned), "over its spot: down");
            T.Check(!turned, "not turned");
            T.Equal(0f, PointsTo.Mark(100f, 100f, 100f, 80f, 27f, ref turned), "the spot is inside its picture");
            T.Equal(-180f, PointsTo.Mark(100f, 39f, 100f, -200f, 27f, ref turned), "above the screen: up");
            T.Equal(-90f, PointsTo.Mark(1880f, 500f, 2500f, 500f, 27f, ref turned), "beyond the right side");
            T.Equal(90f, PointsTo.Mark(33f, 500f, -500f, 500f, 27f, ref turned), "beyond the left side");
            T.Check(PointsTo.Mark(100f, 100f, 100f, 130f, 27f, ref turned) == 0f && turned, "straight down it is the same either way");
            // A camera that trembles just where it turns.
            int turns = 0;
            turned = false;
            for (int picture = 0; picture < 20; picture++)
            {
                bool before = turned;
                PointsTo.Mark(100f, 100f, 100f, 100f - 33f - picture % 2, 27f, ref turned);
                if (turned != before) turns++;
            }
            T.Equal(1, turns, "turned once");
        }

        [Test]
        private static void DegreesApart()
        {
            T.Equal(20f, PointsTo.Apart(-170f, 170f), "across the seam");
            T.Equal(180f, PointsTo.Apart(0f, 180f), "the other way");
            T.Equal(0f, PointsTo.Apart(360f, 0f), "once around");
        }
    }
}

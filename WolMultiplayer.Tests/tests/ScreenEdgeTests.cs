// The arrows to friends out of sight.
using System;
using System.Collections.Generic;
using WolMultiplayer;

namespace WolMultiplayer.Tests
{
    internal static class ScreenEdgeTests
    {
        private const float Wide = 960f, High = 720f, Width = 60f, Height = 46f, Margin = 12f;

        private static void Place(float wayX, float wayY, out float x, out float y) =>
            ScreenEdge.Place(Wide, High, wayX, wayY, Width, Height, Margin, out x, out y);

        [Test]
        private static void ArrowsTouchTheEdgeTheyPointTo()
        {
            Place(5000f, 0f, out float x, out float y);
            T.Check(Math.Abs(x - (Wide - Margin - Width / 2f)) < 0.01f && y == High / 2f, "right");
            Place(0f, 5000f, out x, out y);
            T.Check(x == Wide / 2f && Math.Abs(y + Height / 2f - (High * 0.85f - Margin)) < 0.01f, "above the arcana and money");
            Place(0f, -5000f, out x, out y);
            T.Check(x == Wide / 2f && Math.Abs(y - Height / 2f - (High * 0.1f + Margin)) < 0.01f, "below the health bars");
        }

        [Test]
        private static void ANameAtTheSideStaysWhole()
        {
            T.Equal(40f, ScreenEdge.Inside(Wide, 10f, 40f), "left");
            T.Equal(Wide - 40f, ScreenEdge.Inside(Wide, Wide - 10f, 40f), "right");
            T.Equal(500f, ScreenEdge.Inside(Wide, 500f, 40f), "in the middle it stays");
        }

        // boss-sync 2026-12-27_17-24-41: "... is back." with Japanese letters.
        [Test]
        private static void ANoticeGoesBelowABossBar()
        {
            var bar = new ScreenBox(732f, 46f, 1188f, 128f);
            var line = new ScreenBox(756f, 103f, 1165f, 147f);
            T.Equal(29f, ScreenEdge.Below(line, bar, 4f), "down to 4 below the bar");
            line = new ScreenBox(756f, 132f, 1165f, 176f);
            T.Equal(0f, ScreenEdge.Below(line, bar, 4f), "it is there already");
            T.Equal(0f, ScreenEdge.Below(line, null, 4f), "no boss");
            T.Equal(0f, ScreenEdge.Below(new ScreenBox(200f, 103f, 700f, 147f), bar, 4f), "beside it");
        }

        [Test]
        private static void ALongNoticeGoesBelowEverythingAtTheTop()
        {
            // 1920 wide: a name of 32 wide letters reaches the first row of the score, and below that the boss bar.
            var line = new ScreenBox(534f, 103f, 1386f, 147f);
            var things = new List<ScreenBox>
            {
                new ScreenBox(732f, 100f, 1188f, 128f), new ScreenBox(1269f, 34f, 1344f, 110f), new ScreenBox(1300f, 130f, 1420f, 200f),
                new ScreenBox(1500f, 0f, 1900f, 400f),
            };
            float down = ScreenEdge.BelowAll(line, things, 4.32f);
            line.MoveTo(line.Left, line.Top + down);
            T.Check(!things.Exists(line.Overlaps) && System.Math.Abs(line.Top - 204.32f) < 0.1f, $"below the lowest that it reaches: {line.Top}");
            T.Equal(0f, ScreenEdge.BelowAll(new ScreenBox(900f, 10f, 1000f, 40f), things, 4.32f), "a short one stays");
            T.Equal(0f, ScreenEdge.BelowAll(line, new List<ScreenBox>(), 4.32f), "nothing there");
        }

        [Test]
        private static void AMarkGoesBelowALineOfWords()
        {
            var mark = new ScreenBox(900f, 90f, 960f, 150f);
            ScreenEdge.Under(ref mark, new ScreenBox(534f, 103f, 1386f, 147f));
            T.Check(mark.Left == 900f && mark.Top == 147f && mark.Height == 60f, "right below it, at its own column");
            ScreenEdge.Under(ref mark, new ScreenBox(0f, 0f, 500f, 400f));
            ScreenEdge.Under(ref mark, null);
            T.Equal(147f, mark.Top, "beside it, or none");
        }

        // layout-versus-4 18-21-57: 84 wide, over the row of the second player.
        [Test]
        private static void TheWordPausedGivesWayToTheScoresOfVersus()
        {
            var rows = new List<ScreenBox> { new ScreenBox(1269f, 34f, 1344f, 110f) };
            var word = new ScreenBox(1302f, 8f, 1386f, 36f);
            ScreenEdge.BesideAll(ref word, rows, 1920f);
            T.Check(!word.Overlaps(rows[0]) && word.Right == 1269f && word.Top == 8f, $"left of it: {word.Left}..{word.Right}");
        }

        // by-hand: the expression of a wizard at the upper edge was above the screen, and the wizard's name stood there.
        [Test]
        private static void AnExpressionStaysOnTheScreenAndClearOfTheName()
        {
            const float Half = 27f;
            float y = ScreenEdge.Inside(High, -57f, Half, Half);
            T.Equal(27f, y, "at the edge");
            var stack = new TagStack(4);
            stack.Reserve(580f, 660f, 0f, 36f);
            float up = stack.Place(1, 613f - Half, 613f + Half, y - Half, y + Half, 6f);
            T.Equal(36f, y - up - Half, "right below the name");
            T.Equal(High - Half, ScreenEdge.Inside(High, High + 50f, Half, Half), "below the screen");
            T.Equal(57f, ScreenEdge.Inside(High, -500f, 57f, 30f), "a mark hops above its spot and needs more room there");
            T.Equal(High - 30f, ScreenEdge.Inside(High, 5000f, 57f, 30f), "and less below it");
        }

        // layout-2: the name of a wizard in the top right corner ran under the connection display.
        [Test]
        private static void ANameStaysClearOfTheConnectionDisplay()
        {
            var ping = new ScreenBox(1289f, 4f, 1402f, 36f);
            T.Equal(1239f, ScreenEdge.LeftOf(1330f, 50f, 0f, 40f, ping), "under it: left of it");
            T.Equal(1330f, ScreenEdge.LeftOf(1330f, 50f, 36f, 80f, ping), "below it");
            T.Equal(1200f, ScreenEdge.LeftOf(1200f, 50f, 0f, 40f, ping), "beside it");
            T.Equal(1330f, ScreenEdge.LeftOf(1330f, 50f, 0f, 40f, null), "none shown");
            T.Equal(700f, ScreenEdge.LeftOf(900f, 700f, 0f, 40f, ping), "wider than the room left of it: never off the screen");
        }

        // journey 18-03-02: the name of the third wizard, high up, lay on the score of the second player.
        [Test]
        private static void ANameGivesWayToTheScoresOfVersus()
        {
            // 1920 wide. The second, third and fourth row under each other, the longer the more wins.
            var rows = new List<ScreenBox>
            {
                new ScreenBox(1269f, 34f, 1344f, 110f), new ScreenBox(1269f, 124f, 1420f, 200f), new ScreenBox(1269f, 214f, 1344f, 290f),
            };
            foreach (float top in new[] { 0f, 90f, 180f, 250f })
            {
                var tag = new ScreenBox(1267f, top, 1367f, top + 45f);
                ScreenEdge.BesideAll(ref tag, rows, 1920f);
                T.Check(!rows.Exists(tag.Overlaps), "clear of all rows from " + top);
                T.Check(tag.Right == 1269f && tag.Top == top && tag.Width == 100f, "left of them at its height, from " + top);
                // The stack has the rows too, and leaves a name that is beside them where it is.
                var stack = new TagStack(4);
                foreach (var row in rows) stack.Reserve(row.Left, row.Right, row.Top, row.Bottom);
                T.Equal(0f, stack.Place(1, tag.Left, tag.Right, tag.Top, tag.Bottom, 4f), "not raised");
            }
            // The first player's row is on the left, beside the own health bar: a name goes to its right.
            var left = new List<ScreenBox> { new ScreenBox(380f, 34f, 455f, 110f) };
            var own = new ScreenBox(360f, 0f, 460f, 45f);
            ScreenEdge.BesideAll(ref own, left, 1920f);
            T.Check(own.Left == 455f && own.Top == 0f, "right of it");
            var away = new ScreenBox(900f, 0f, 1000f, 45f);
            ScreenEdge.BesideAll(ref away, rows, 1920f);
            T.Check(away.Left == 900f, "where there is no row, nothing moves");
        }

        [Test]
        private static void ANameIsClearOfRowsThatDoNotStartAlike()
        {
            // Left of the first it runs into the second, which starts further left.
            var rows = new List<ScreenBox> { new ScreenBox(1200f, 0f, 1300f, 60f), new ScreenBox(1100f, 30f, 1180f, 90f) };
            var tag = new ScreenBox(1250f, 20f, 1350f, 65f);
            ScreenEdge.BesideAll(ref tag, rows, 1920f);
            T.Check(!rows.Exists(tag.Overlaps) && tag.Right == 1100f, $"{tag.Left}..{tag.Right}");
        }

        // And an arrow, which keeps clear of the top bars but not of the third and fourth row.
        [Test]
        private static void ArrowsGoBelowTheScoresOfVersus()
        {
            var rows = new List<ScreenBox>
            {
                new ScreenBox(Wide - 200f, 20f, Wide - 120f, 90f), new ScreenBox(Wide - 200f, 95f, Wide - 120f, 165f),
            };
            var box = new ScreenBox(Wide - 190f, High * 0.1f, Wide - 130f, High * 0.1f + 40f);
            var placed = new List<ScreenBox>(rows);
            ScreenEdge.Stack(ref box, placed, null, Wide, High);
            T.Check(!rows.Exists(box.Overlaps) && box.Top == 165f, $"below them: {box.Top}");
        }

        [Test]
        private static void ARowShrinksOnlyIfItIsTooWide()
        {
            T.Equal(1f, ScreenEdge.Shrink(100f, 180f, 200f), "fits");
            float shrink = ScreenEdge.Shrink(100f, 300f, 200f);
            T.Equal(200f, 100f + (300f - 100f) * shrink, "ends at the limit");
            T.Equal(1f, ScreenEdge.Shrink(250f, 300f, 200f), "a pivot past the limit: shrinking cannot help");
        }

        [Test]
        private static void EveryDirectionStaysClearOfTheBars()
        {
            for (int degrees = 0; degrees < 360; degrees++)
            {
                double angle = degrees * Math.PI / 180.0;
                float wayX = (float)Math.Cos(angle) * 3000f, wayY = (float)Math.Sin(angle) * 3000f;
                Place(wayX, wayY, out float x, out float y);
                T.Check(x - Width / 2f > Margin - 0.1f && x + Width / 2f < Wide - Margin + 0.1f, "sides at " + degrees);
                T.Check(y - Height / 2f > High * 0.1f && y + Height / 2f < High * 0.85f, "bars at " + degrees);
                T.Check(Math.Abs((x - Wide / 2f) * wayY - (y - High / 2f) * wayX) < 3000f, "direction at " + degrees);
            }
        }

        // The game's small map: at the left, and as large as its option makes it (Minimap.SetSizePercentage).
        private static ScreenBox Map(float size)
        {
            float bottom = 1f - (0.788f - 0.6f * size * 0.5f), height = 0.3f * size; // of the screen's height, from the top
            return new ScreenBox(Wide * 0.018f, High * Math.Max(0f, bottom - height), Wide * (0.018f + 0.19f * size), High * bottom);
        }

        private static ScreenBox Box(float x, float y) => new ScreenBox(x - Width / 2f, y - Height / 2f, x + Width / 2f, y + Height / 2f);

        [Test]
        private static void NoArrowLiesOnTheMap()
        {
            foreach (float size in new[] { 0.5f, 1f, 1.5f, 2f })
            {
                var map = Map(size);
                int moved = 0;
                for (int degrees = 0; degrees < 360; degrees++)
                {
                    double angle = degrees * Math.PI / 180.0;
                    float wayX = (float)Math.Cos(angle) * 3000f, wayY = (float)Math.Sin(angle) * 3000f;
                    Place(wayX, wayY, out float edgeX, out float edgeY);
                    ScreenEdge.Place(Wide, High, wayX, wayY, Width, Height, Margin, map, out float x, out float y);
                    string where = $"at {degrees}, map {size}";
                    T.Check(!Box(x, y).Overlaps(map), "on the map " + where);
                    T.Check(Math.Abs((x - Wide / 2f) * wayY - (y - High / 2f) * wayX) < 3000f
                            && (x - Wide / 2f) * wayX + (y - High / 2f) * wayY >= 0f, "direction " + where);
                    if (x == edgeX && y == edgeY) continue;
                    moved++;
                    T.Check(Box(edgeX, edgeY).Overlaps(new ScreenBox(map.Left - Margin, map.Top - Margin, map.Right + Margin, map.Bottom + Margin)),
                        "moved without need " + where);
                }
                T.Check(moved > 0, "some arrows had to give way, map " + size);
            }
        }

        [Test]
        private static void AnArrowGoesBesideTheOpenEquipment()
        {
            // As in the first run of menus-game: the guest's equipment is on the right, the host's on the left.
            var right = new ScreenBox(866f, 54f, 1300f, 1069f);
            var box = new ScreenBox(796f, 831f, 955f, 900f);
            ScreenEdge.Beside(ref box, right, 1440f);
            T.Check(box.Right == 866f && box.Left == 707f && box.Top == 831f, "left of it");
            ScreenEdge.Beside(ref box, right, 1440f);
            T.Check(box.Right == 866f, "beside it already");
            box = new ScreenBox(100f, 831f, 259f, 900f);
            ScreenEdge.Beside(ref box, new ScreenBox(146f, 54f, 576f, 1069f), 1440f);
            T.Check(box.Left == 576f && box.Width == 159f, "right of it");
            ScreenEdge.Beside(ref box, null, 1440f);
            T.Check(box.Left == 576f, "none is open");
        }

        [Test]
        private static void ArrowsTogetherStayApartAndOffTheMap()
        {
            foreach (float size in new[] { 0.5f, 1f, 1.5f, 2f })
                for (int degrees = 0; degrees < 360; degrees++)
                {
                    var map = Map(size);
                    double angle = degrees * Math.PI / 180.0;
                    var placed = new List<ScreenBox>();
                    for (int friend = 0; friend < 3; friend++)
                    {
                        ScreenEdge.Place(Wide, High, (float)Math.Cos(angle) * 3000f, (float)Math.Sin(angle) * 3000f, Width, Height, Margin, map, out float x, out float y);
                        var box = Box(x, y);
                        ScreenEdge.Stack(ref box, placed, map, Wide, High);
                        T.Check(!box.Overlaps(map), $"friend {friend} on the map at {degrees}, map {size}");
                        T.Check(!placed.Exists(box.Overlaps), $"friend {friend} on another at {degrees}, map {size}");
                        T.Check(box.Left >= 0f && box.Right <= Wide && box.Top >= 0f && box.Bottom <= High, $"friend {friend} on the screen at {degrees}, map {size}");
                        placed.Add(box);
                    }
                }
        }

        [Test]
        private static void ArrowsLeaveTheBossBarFreeInAWideLowWindow()
        {
            // attack-meets 2026-12-28_05-09-56: the arrow was at (740,71)-(806,117), 9 pixels up on the bar.
            var bar = new ScreenBox(556f, 29f, 842f, 80f);
            var taken = new List<ScreenBox> { bar };
            for (int friend = 0; friend < 3; friend++)
            {
                ScreenEdge.Place(1398f, 586f, 300f, -800f, 66f, 46f, 12f, null, out float x, out float y);
                var box = new ScreenBox(x - 33f, y - 23f, x + 33f, y + 23f);
                T.Check(box.Overlaps(bar), "the test needs an arrow that would cover the bar");
                ScreenEdge.Stack(ref box, taken, null, 1398f, 586f);
                T.Check(!taken.Exists(box.Overlaps) && box.Top >= bar.Bottom && box.Bottom < 293f, $"friend {friend}: {box.Left},{box.Top}");
                taken.Add(box);
            }
        }

        [Test]
        private static void ArrowsLeaveTheGamesLineOfNoticesFree()
        {
            var notice = new ScreenBox(Wide * 0.5f - 40f, High * 0.108f, Wide * 0.5f + 40f, High * 0.13f);
            var placed = new List<ScreenBox>();
            for (int friend = 0; friend < 3; friend++)
            {
                Place(0f, -5000f, out float x, out float y);
                var box = new ScreenBox(x - Width / 2f, y - Height / 2f, x + Width / 2f, y + Height / 2f);
                T.Check(box.Overlaps(notice), "the test needs an arrow that would cover the notice");
                ScreenEdge.Stack(ref box, placed, null, Wide, High, notice);
                T.Check(!box.Overlaps(notice) && !placed.Exists(box.Overlaps), $"friend {friend}: {box.Left},{box.Top}");
                placed.Add(box);
            }
        }
    }
}

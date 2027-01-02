// Things that stay on the screen or go beside a window. The arrows to friends out of sight: NearestPlaceTests.
using System;
using System.Collections.Generic;
using WolMultiplayer;

namespace WolMultiplayer.Tests
{
    internal static class ScreenEdgeTests
    {
        private const float Wide = 960f, High = 720f;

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

        [Test]
        private static void ARowShrinksOnlyIfItIsTooWide()
        {
            T.Equal(1f, ScreenEdge.Shrink(100f, 180f, 200f), "fits");
            float shrink = ScreenEdge.Shrink(100f, 300f, 200f);
            T.Equal(200f, 100f + (300f - 100f) * shrink, "ends at the limit");
            T.Equal(1f, ScreenEdge.Shrink(250f, 300f, 200f), "a pivot past the limit: shrinking cannot help");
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

    }
}

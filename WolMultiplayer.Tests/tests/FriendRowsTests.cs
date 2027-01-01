// The list of the other players at the top right.
using System.Collections.Generic;
using WolMultiplayer;

namespace WolMultiplayer.Tests
{
    internal static class FriendRowsTests
    {
        // The game's health bar, in units of its canvas: seen in pictures of the windows.
        private const float BarWidth = 82f, BarHeight = 19f, CanvasWidth = 480f, BossBarRight = 307f;

        private static string Rows(int own, params bool[] there)
        {
            var rows = new int[4];
            int count = FriendRows.Others(there, own, rows);
            return string.Join(",", System.Array.ConvertAll(new List<int>(rows).GetRange(0, count).ToArray(), r => r.ToString()));
        }

        [Test]
        private static void EverybodyElseBySlot()
        {
            T.Equal("1,2,3", Rows(0, true, true, true, true), "the host's screen");
            T.Equal("0,1,3", Rows(2, true, true, true, true), "a guest's screen");
            T.Equal("0", Rows(1, true, true, false, false), "two players");
            T.Equal("", Rows(0, true, false, false, false), "alone");
        }

        [Test]
        private static void WhoLeavesMakesRoomAndWhoComesIsInOrder()
        {
            T.Equal("0,3", Rows(2, true, false, true, true), "slot 1 has left");
            T.Equal("0,1,3", Rows(2, true, true, true, true), "and is back in its place");
            T.Equal("0,3", Rows(2, true, false, false, true), "the own wizard is not there yet");
        }

        [Test]
        private static void ThreeRowsStayApartAndInTheUpperHalf()
        {
            for (int row = 1; row < 3; row++)
                T.Check(FriendRows.TopOf(row, BarHeight) >= FriendRows.TopOf(row - 1, BarHeight) + FriendRows.Height(BarHeight), "row " + row);
            foreach (float shape in new[] { 4f / 3f, 16f / 10f, 16f / 9f, 21f / 9f, 1720f / 720f })
                T.Check(FriendRows.TopOf(2, BarHeight) + FriendRows.Height(BarHeight) < CanvasWidth / shape * 0.5f, "shape " + shape);
            T.Check(CanvasWidth - FriendRows.Right - BarWidth * FriendRows.Scale > BossBarRight, "beside the boss bar");
        }

        // playthrough-air 2026-12-28_13-56-11: an arrow at the left edge, on the two relics under the health bar
        [Test]
        private static void AnArrowGoesBesideTheRelics()
        {
            ScreenBox relics = new ScreenBox(45f, 98f, 83f, 137f).With(new ScreenBox(86f, 98f, 124f, 137f));
            T.Check(relics.Left == 45f && relics.Top == 98f && relics.Right == 124f && relics.Bottom == 137f, "both together");
            var arrow = new ScreenBox(93f, 91f, 157f, 137f);
            ScreenEdge.Beside(ref arrow, relics, 1280f);
            T.Check(arrow.Left == 124f && arrow.Top == 91f && !arrow.Overlaps(relics), "right of them");
            var taken = new System.Collections.Generic.List<ScreenBox> { relics, arrow };
            var map = new ScreenBox(0f, 153f, 230f, 369f);
            var second = new ScreenBox(93f, 91f, 157f, 137f);
            ScreenEdge.Beside(ref second, relics, 1280f);
            ScreenEdge.Stack(ref second, taken, map, 1280f, 720f);
            T.Check(!second.Overlaps(relics) && !second.Overlaps(arrow) && !second.Overlaps(map), "the arrow to a second friend");
        }

        // A name over a wizard under the bars goes beside them, and stays there while another raises it.
        [Test]
        private static void ANameGoesBesideTheBars()
        {
            var own = new ScreenBox(0f, 0f, 294f, 102f);
            var list = new ScreenBox(1206f, 0f, 1389f, 268f);
            var tag = new ScreenBox(200f, 40f, 300f, 80f);
            ScreenEdge.Beside(ref tag, own, 1440f);
            ScreenEdge.Beside(ref tag, list, 1440f);
            T.Check(tag.Left == 294f && tag.Width == 100f && tag.Top == 40f, "right of the own bar");
            tag = new ScreenBox(1300f, 200f, 1400f, 240f);
            ScreenEdge.Beside(ref tag, own, 1440f);
            ScreenEdge.Beside(ref tag, list, 1440f);
            T.Check(tag.Right == 1206f && tag.Top == 200f, "left of the list");
        }

        [Test]
        private static void ArrowsGoBelowTheList()
        {
            var list = new ScreenBox(1206f, 0f, 1389f, 268f);
            var placed = new List<ScreenBox> { list };
            for (int friend = 0; friend < 3; friend++)
            {
                var box = new ScreenBox(1260f, 120f, 1420f, 189f);
                ScreenEdge.Stack(ref box, placed, null, 1440f, 1080f);
                T.Check(!placed.Exists(box.Overlaps) && box.Bottom < 1080f * 0.85f, "friend " + friend);
                placed.Add(box);
            }
        }
    }
}

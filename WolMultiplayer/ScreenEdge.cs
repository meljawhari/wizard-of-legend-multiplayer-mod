using System;
using System.Collections.Generic;

namespace WolMultiplayer
{
    // Where the arrow to a friend out of sight goes: on the line from the middle of the screen to the
    // friend, as far out as it fits. The game's bars at the top and bottom stay free; what else is there: NearestPlace.
    // In screen pixels, y down. No Unity types: the unit tests link this file.
    internal struct ScreenBox
    {
        internal float Left, Top, Right, Bottom;

        internal ScreenBox(float left, float top, float right, float bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        internal float Width => Right - Left;
        internal float Height => Bottom - Top;
        internal bool Overlaps(ScreenBox other) =>
            Left < other.Right && Right > other.Left && Top < other.Bottom && Bottom > other.Top;

        /// <summary>One around both.</summary>
        internal ScreenBox With(ScreenBox other) =>
            new ScreenBox(Math.Min(Left, other.Left), Math.Min(Top, other.Top), Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));

        internal void MoveTo(float left, float top) => this = new ScreenBox(left, top, left + Width, top + Height);
    }

    internal static class ScreenEdge
    {
        /// <summary>The middle of something this wide, moved so that nothing of it is cut off.</summary>
        internal static float Inside(float screenWidth, float middle, float half) => Inside(screenWidth, middle, half, half);

        /// <summary>The same for something that reaches further to one side.</summary>
        internal static float Inside(float screen, float middle, float before, float after) =>
            Math.Max(before, Math.Min(screen - after, middle));

        /// <summary>How far a line has to go down so that it does not touch the bar above it. 0 = it does not.</summary>
        internal static float Below(ScreenBox line, ScreenBox? bar, float gap) =>
            bar is ScreenBox held && new ScreenBox(line.Left, line.Top - gap, line.Right, line.Bottom).Overlaps(held) ? held.Bottom + gap - line.Top : 0f;

        /// <summary>The same for everything that a long line could run into.</summary>
        internal static float BelowAll(ScreenBox line, List<ScreenBox> things, float gap)
        {
            float down = 0f;
            for (int moves = things.Count * things.Count, i = 0; i < things.Count && moves >= 0; i++)
            {
                float more = Below(new ScreenBox(line.Left, line.Top + down, line.Right, line.Bottom + down), things[i], gap);
                if (more < 0.01f) continue; // rounding
                down += more;
                moves--;
                i = -1;
            }
            return down;
        }

        /// <summary>Moves something that would lie on a line or window right below it: for one too wide to go beside.</summary>
        internal static void Under(ref ScreenBox box, ScreenBox? window)
        {
            if (window is ScreenBox held && box.Overlaps(held)) box.MoveTo(box.Left, held.Bottom);
        }

        /// <summary>How much to shrink what ends at right, around its pivot, so that it ends at limit. 1 = it fits.</summary>
        internal static float Shrink(float pivot, float right, float limit) =>
            right <= limit || right <= pivot || limit <= pivot ? 1f : (limit - pivot) / (right - pivot);

        // Parts of the screen height: health bars with portraits, and arcana, keys and money.
        internal const float TopBars = 0.1f;
        internal const float BottomBars = 0.15f;

        /// <summary>
        /// Where the column of an arrow with its name goes: the arrow itself is on the line from the middle of the screen to the friend (wayX, wayY), as far out
        /// as the column fits. arrowDown: from the top of the column to the middle of the arrow.
        /// </summary>
        internal static ScreenBox AtEdge(float screenWidth, float screenHeight, float wayX, float wayY, float width, float height, float arrowDown, float margin)
        {
            ScreenBox room = ForArrows(screenWidth, screenHeight, margin);
            float middleX = screenWidth * 0.5f, middleY = screenHeight * 0.5f;
            float reachX = middleX - margin - width * 0.5f;
            float reachY = wayY > 0f ? room.Bottom - height + arrowDown - middleY : middleY - room.Top - arrowDown;
            float scale = Math.Min(reachX / Math.Max(Math.Abs(wayX), 0.001f), reachY / Math.Max(Math.Abs(wayY), 0.001f));
            float left = (float)Math.Round(middleX + wayX * scale - width * 0.5f), top = (float)Math.Round(middleY + wayY * scale - arrowDown);
            return new ScreenBox(left, top, left + width, top + height);
        }

        /// <summary>The part of the screen in which arrows are: without the game's bars above and below.</summary>
        internal static ScreenBox ForArrows(float screenWidth, float screenHeight, float margin) =>
            new ScreenBox(margin, (float)Math.Ceiling(TopBars * screenHeight + margin), screenWidth - margin, (float)Math.Floor((1f - BottomBars) * screenHeight - margin));

        /// <summary>Moves something that would lie on a window beside it, towards the middle of the screen.</summary>
        internal static void Beside(ref ScreenBox box, ScreenBox? window, float screenWidth)
        {
            if (window is ScreenBox held && box.Overlaps(held))
                box.MoveTo(held.Left + held.Right < screenWidth ? held.Right : held.Left - box.Width, box.Top);
        }

        /// <summary>
        /// Beside all of several windows, as the rows of a score are: none of them is covered afterwards, whichever
        /// side the move for one of them led to.
        /// </summary>
        internal static void BesideAll(ref ScreenBox box, List<ScreenBox> windows, float screenWidth)
        {
            // Each window pushes at most once for every other one.
            for (int moves = windows.Count * windows.Count, i = 0; i < windows.Count && moves >= 0; i++)
                if (box.Overlaps(windows[i]))
                {
                    Beside(ref box, windows[i], screenWidth);
                    moves--;
                    i = -1;
                }
        }
    }
}

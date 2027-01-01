using System;
using System.Collections.Generic;

namespace WolMultiplayer
{
    // Where the arrow to a friend out of sight goes: on the line from the middle of the screen to the
    // friend, as far out as it fits. The game's bars at the top and bottom stay free, and so does its small map.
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

        /// <summary>The middle of a name over a wizard, moved left of something that it would run under.</summary>
        internal static float LeftOf(float middle, float half, float top, float bottom, ScreenBox? thing) =>
            thing is ScreenBox held && new ScreenBox(middle - half, top, middle + half, bottom).Overlaps(held)
                ? Math.Max(half, held.Left - half) : middle;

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

        /// <summary>The middle of a box of this size; wayX and wayY lead from the middle of the screen to the friend.</summary>
        internal static void Place(float screenWidth, float screenHeight, float wayX, float wayY,
                                   float width, float height, float margin, out float x, out float y)
        {
            float bars = (wayY > 0f ? BottomBars : TopBars) * screenHeight;
            float reachX = (screenWidth - width) * 0.5f - margin;
            float reachY = (screenHeight - height) * 0.5f - margin - bars;
            float scale = Math.Min(reachX / Math.Max(Math.Abs(wayX), 0.001f), reachY / Math.Max(Math.Abs(wayY), 0.001f));
            x = screenWidth * 0.5f + wayX * scale;
            y = screenHeight * 0.5f + wayY * scale;
        }

        /// <summary>The same, and where the map would be covered, closer to the middle on the same line.</summary>
        internal static void Place(float screenWidth, float screenHeight, float wayX, float wayY,
                                   float width, float height, float margin, ScreenBox? map, out float x, out float y)
        {
            Place(screenWidth, screenHeight, wayX, wayY, width, height, margin, out x, out y);
            if (map == null) return;
            // Where the middle of the box may not be.
            float left = map.Value.Left - width * 0.5f - margin, right = map.Value.Right + width * 0.5f + margin;
            float top = map.Value.Top - height * 0.5f - margin, bottom = map.Value.Bottom + height * 0.5f + margin;
            if (x <= left || x >= right || y <= top || y >= bottom) return;
            // The part of the way out at which that begins.
            float middleX = screenWidth * 0.5f, middleY = screenHeight * 0.5f;
            float before = Math.Max(Entry(middleX, x, left, right), Entry(middleY, y, top, bottom));
            x = middleX + (x - middleX) * before;
            y = middleY + (y - middleY) * before;
        }

        private static float Entry(float from, float to, float low, float high) =>
            from < low ? (low - from) / (to - from) : from > high ? (high - from) / (to - from) : 0f;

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

        /// <summary>
        /// Friends who are away together must stay readable: one below the other, towards the middle of the screen.
        /// One that would come to lie on the map goes beside it. words: a line of the game's that stays free as well.
        /// </summary>
        internal static void Stack(ref ScreenBox box, List<ScreenBox> placed, ScreenBox? map, float screenWidth, float screenHeight,
                                   ScreenBox? words = null)
        {
            bool up = box.Top + box.Bottom > screenHeight;
            int count = placed.Count + (words == null ? 0 : 1);
            for (int i = 0; i < count; i++)
            {
                ScreenBox other = i < placed.Count ? placed[i] : words!.Value;
                if (!box.Overlaps(other)) continue;
                box.MoveTo(box.Left, up ? other.Top - box.Height : other.Bottom);
                if (map is ScreenBox held && box.Overlaps(held))
                    box.MoveTo(held.Left + held.Right < screenWidth ? held.Right : held.Left - box.Width, box.Top);
                i = -1; // the new place has to be clear of all of them
            }
        }
    }
}

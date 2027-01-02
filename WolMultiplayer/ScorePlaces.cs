using System;

namespace WolMultiplayer
{
    // Where the rounds won by a player stand in versus: in one row beside that player's own health bar, with a place for
    // every round that wins the match. In screen pixels, y down. No Unity types: the unit tests link this file.
    internal static class ScorePlaces
    {
        internal const int Most = 7;             // as many as the game's own rows have room for
        private const float OfTheBar = 0.7f;     // of the height of a friend's bar; the own bar is larger, and its places are as large as theirs
        private const float Gap = 0.25f;         // of a place, between the bar and the first one

        /// <summary>How many rounds win the match, as the game counts it.</summary>
        internal static int Needed(int rounds) => (int)(rounds * 0.5f + 1f);

        /// <summary>At most seven, and never fewer than were won.</summary>
        internal static int Count(int rounds, int won) => Math.Max(won, Math.Min(Most, Needed(rounds)));

        /// <summary>The whole row: right of the own bar at the left edge, left of a friend's at the right edge.</summary>
        internal static ScreenBox Row(ScreenBox bar, bool own, int places)
        {
            float size = bar.Height * OfTheBar * (own ? FriendRows.Scale : 1f);
            float top = (bar.Top + bar.Bottom - size) * 0.5f, gap = size * Gap, wide = size * places;
            return own ? new ScreenBox(bar.Right + gap, top, bar.Right + gap + wide, top + size)
                       : new ScreenBox(bar.Left - gap - wide, top, bar.Left - gap, top + size);
        }

        /// <summary>Where the place of this win begins in the row, as a share of it. The first one is next to the bar.</summary>
        internal static float Begin(int win, bool own, int places) => (own ? win : places - 1 - win) / (float)places;
    }
}

namespace WolMultiplayer
{
    // The list of the other players at the top right: who stands in which row, and where. In units of the game's
    // bars, whose canvas is 480 wide in every window: 360 high at 4:3, 270 at 16:9, 205 at 21:9. From the top
    // right corner. No Unity types: the unit tests link this file.
    internal static class FriendRows
    {
        internal const float Right = 17f;    // free beside it, as much as the own bar has on the left
        internal const float Top = 12f;      // the ping display is above it
        internal const float NameLine = 10f;
        internal const float Scale = 0.75f;  // of the own health bar, so that its pixels stay whole at 1920 and 1280
        internal const float Gap = 1.5f;

        /// <summary>Fills in the slots to show, from the top row on, and returns how many there are.</summary>
        internal static int Others(bool[] there, int own, int[] rows)
        {
            int count = 0;
            for (int slot = 0; slot < there.Length; slot++)
                if (there[slot] && slot != own) rows[count++] = slot;
            return count;
        }

        /// <summary>The height of a row: a name and a small health bar, whose large one is this high.</summary>
        internal static float Height(float barHeight) => NameLine + barHeight * Scale;

        internal static float TopOf(int row, float barHeight) => Top + row * (Height(barHeight) + Gap);
    }
}

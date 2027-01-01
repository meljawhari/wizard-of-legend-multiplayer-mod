namespace WolMultiplayer.Network
{
    /// <summary>
    /// The signature of Tele Strike strikes in five rows at once, each by a clock of its own, a tenth of a second and a chance part of one apart. Two that are due within a frame of each
    /// other come in one order on one screen and the other way round on the next. Counted through the whole cast, the looks and dice of one row were then another row's there. So each
    /// row counts for itself. See InReach.cs and AttackDice.cs. Uses no Unity type.
    /// </summary>
    internal static class StrikeRows
    {
        /// <summary>The number of a row's look among all of the cast, the same whichever row was first. With one row it just counts.</summary>
        /// <param name="nth">How often this row has looked before.</param>
        internal static int LookOf(int row, int nth, int rows) => nth * rows + row;

        internal static int RowOf(int look, int rows) => look % rows;

        /// <summary>How many looks its row has had before this one.</summary>
        internal static int NthOf(int look, int rows) => look / rows;

        /// <summary>What the dice of a part count by. Not of a row: the part alone.</summary>
        internal static string Key(string part, int row) => row < 0 ? part : part + "#" + row;

        /// <summary>The host's look found nobody: is the cast over with that? The other rows of a signature strike on.</summary>
        internal static bool EndsTheCast(int rows) => rows <= 1;
    }
}

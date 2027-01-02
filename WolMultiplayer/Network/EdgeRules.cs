namespace WolMultiplayer.Network
{
    // In the order of the option's choices.
    internal enum EdgesFor { Nobody, Own, Players, Everybody }

    internal enum Edge { None, Own, Friend, Opponent, Enemy, Helper }

    /// <summary>Whose edge ClearView draws, and as what. No game types here: unit tests.</summary>
    internal static class EdgeRules
    {
        /// <summary>So many new pictures of edges are made in one drawing at most: 24 at once were 1.4 to 6.2 ms of work. Whoever gets none has none until one of the next drawings.</summary>
        internal const int MostAtOnce = 4;

        internal static bool MayMake(int madeInThisDrawing) => madeInThisDrawing < MostAtOnce;

        internal static Edge OfWizard(EdgesFor shows, bool own, bool versus)
        {
            if (own) return shows == EdgesFor.Nobody ? Edge.None : Edge.Own;
            if (shows < EdgesFor.Players) return Edge.None;
            return versus ? Edge.Opponent : Edge.Friend;
        }
    }
}

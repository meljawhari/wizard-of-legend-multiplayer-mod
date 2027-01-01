namespace WolMultiplayer.Network
{
    /// <summary>
    /// Platinum that the party found while this game has no wallet to keep it in: the start of the own wizard, after a join, a return or a new floor, opens a new wallet
    /// with what the save has in memory, and until then the game may write the balance of the old wallet over that. So it is added to both, each time once, and none of
    /// them is ever added to the other. Uses no Unity type.
    /// </summary>
    internal static class LatePlatinum
    {
        /// <summary>The balance with what was found, which came over the network.</summary>
        internal static int With(int balance, int found, int most) => found <= 0 ? balance : (int)System.Math.Max(balance, System.Math.Min((long)balance + found, most));
    }
}

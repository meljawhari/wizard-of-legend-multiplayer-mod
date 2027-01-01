using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>The crowns on the map of the loading screen. Uses no Unity type.</summary>
    internal static class MapCrowns
    {
        /// <summary>The game compares players 1 and 2. With others, or with one of those two gone and somebody behind them, it names the wrong one.
        /// shown: the slots on the map, in order.</summary>
        internal static bool GameKnows(IList<int> shown, int gameSlots) => shown.Count == 0 || shown[shown.Count - 1] < gameSlots;
    }
}

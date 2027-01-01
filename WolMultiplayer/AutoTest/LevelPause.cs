#if DEBUG
namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// A level that is loaded directly leaves everybody paused, because the walk through the portal that ends the pause did not happen, and the tests end it. A talk or a menu puts only the
    /// one wizard into Paused, for as long as its player likes. Taken for the level's pause, the helper let go of the friend as well, who still talked (room-npcs 2026-12-30_23-16-39, 650.5 s).
    /// </summary>
    internal static class LevelPause
    {
        private const string Paused = "Paused";

        /// <param name="state">The state that the wizard is in.</param>
        /// <param name="byDefault">The one that it returns to: only GameController.PauseAllPlayers makes that Paused.</param>
        internal static bool Holds(string state, string byDefault) => state == Paused && byDefault == Paused;
    }
}
#endif

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Whether the own wizard counts as being in a menu, as told to the other screens. A menu or a talk puts it into Paused.
    /// If the game then holds every wizard (a run that starts over, a summary), it stays Paused and its menu is not over:
    /// said so, its copy elsewhere would get up for a moment, until that screen holds its wizards too (floor-places
    /// 2026-12-27 23-14-12, 164.9 s).
    /// </summary>
    internal static class MenuWord
    {
        /// <param name="said">What was said last.</param>
        /// <param name="held">The wizard is Paused.</param>
        /// <param name="byTheGame">Paused is what it returns to: a cutscene, a summary, loading.</param>
        internal static bool Next(bool said, bool held, bool byTheGame) => held && (said || !byTheGame);
    }
}

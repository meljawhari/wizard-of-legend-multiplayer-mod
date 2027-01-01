namespace WolMultiplayer.Network
{
    /// <summary>
    /// Rebound 0x4B of a Bolt Rail: the last blow of this wizard's burst at X, Y (RailBursts). Flight is the number of its rail, 1 if it has none. Way is the wizard, and Enhanced.
    /// Uses no Unity type.
    /// </summary>
    internal static class RailWord
    {
        internal const ushort Kind = 12; // Rebound.EnemyId, beside Rebound.Leap and those after it
        internal const float Shake = 0.3f; // of the camera, as the game's
        private const byte Enhanced = 4, Slots = 3;
        private const int Unnumbered = 1;

        internal static Rebound Of(int number, int slot, bool enhanced, float x, float y) => new Rebound
        {
            Flight = number != 0 ? number : Unnumbered, Target = Rebound.Nobody, EnemyId = Kind, X = x, Y = y, Way = (byte)(slot | (enhanced ? Enhanced : 0))
        };

        internal static bool Is(Rebound word) => word.Nth == 0 && word.Target == Rebound.Nobody && word.EnemyId == Kind;
        internal static bool IsPossible(Rebound word) => word.Way <= (Slots | Enhanced);
        internal static int SlotOf(Rebound word) => word.Way & Slots;
        internal static bool IsEnhanced(Rebound word) => (word.Way & Enhanced) != 0;
    }
}

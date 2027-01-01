namespace WolMultiplayer.Network
{
    // Whom a wizard's helper strikes at, in the one number of the word about its attack: the id of an enemy (0 and more), a wizard (the stream names him), nobody,
    // or something that no message can name, as a decoy: then which way it was (Heading). Uses no Unity type.
    internal static class StrikeWord
    {
        internal const int Wizard = -1, Nobody = -2;
        private const int Ways = -10; // less the heading

        internal static int That(byte way) => way == 0 ? Nobody : Ways - way;

        /// <summary>0: the word speaks of something else.</summary>
        internal static byte WayOf(int target) => target < Ways && target >= Ways - byte.MaxValue ? (byte)(Ways - target) : (byte)0;
    }
}

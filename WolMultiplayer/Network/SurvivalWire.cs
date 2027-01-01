namespace WolMultiplayer.Network
{
    internal enum SurvivalNews
    {
        Cleared = 0,        // this wave
        Started = 1,        // the room locked; the key is that of its first wave
        Reset = 2,          // everybody in the room died: this wave is to be fought again
        GuardianCalled = 3, // by the circle of the exit room; no key
        ExitStands = 4      // to whoever joins: this floor's or boss's exit is open and has been seen to open; no key
    }

    // SurvivalCleared 0x14, host to guests: [int32]. The key of a wave (SurvivalRoomSync) is a small
    // number of either sign, so its bits 28 to 30 all equal the sign. They carry what happened, as
    // the bits that differ from it.
    internal static class SurvivalWire
    {
        private const int Shift = 28;

        internal static int Pack(SurvivalNews news, int key) => key ^ ((int)news << Shift);

        internal static SurvivalNews NewsOf(int packed) =>
            (SurvivalNews)(((packed ^ (packed >> 31)) >> Shift) & 7);

        internal static int KeyOf(int packed) => packed ^ ((int)NewsOf(packed) << Shift);
    }
}

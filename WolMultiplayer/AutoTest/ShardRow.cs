#if DEBUG
namespace WolMultiplayer.AutoTest
{
    // ground-aims, "shard-ring-IceBoss": whether a shard ended at a wizard whom the game spares. Without the game, for a unit test.
    internal static class ShardRow
    {
        internal const float RingSec = 0.06f; // on the host the next one ended at a wizard after 80 ms at the earliest, the guest's wrong ones within 40

        /// <summary>
        /// So soon after the burst, and while the game spares the wizard. It counts from the orb's touch (Attack.CheckAttackHistory), not from the burst. In a long frame of the host
        /// the touch is at the beginning and the burst at the end: after one of 112 ms a shard hit by the game's own rule 29 ms after the burst (ground-aims 2027-01-01_07-56-55, 379.5 s).
        /// </summary>
        internal static bool TooSoon(float now, float burstAt, float touchedAt, float sparedSec) => now - burstAt < RingSec && now - touchedAt < sparedSec;
    }
}
#endif

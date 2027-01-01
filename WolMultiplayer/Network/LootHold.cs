namespace WolMultiplayer.Network
{
    /// <summary>Guest: what becomes of an event of the loot that waits for its wizard (PickupSyncPatch).</summary>
    internal static class LootHold
    {
        internal enum Step { Wait, Apply, Drop }

        /// <param name="mustWait">Its wizard is not here yet, or a level loads.</param>
        /// <param name="waited">Seconds, without the time of level loads.</param>
        /// <param name="bought">A purchase: the team paid for it, whoever it was for.</param>
        internal static Step Next(bool mustWait, float waited, float limit, bool bought) =>
            !mustWait ? Step.Apply : waited < limit ? Step.Wait : bought ? Step.Apply : Step.Drop;
    }
}

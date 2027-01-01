namespace WolMultiplayer.Network
{
    /// <summary>
    /// Host: to whom something from the floor is credited. The game counts gold and platinum for whatever is tagged as a player, so the clone of a Chaos Clone Dash takes them too. The mod looked
    /// only for a wizard, found none and told nobody: the platinum was missing in every guest's save, and the floor's gold stayed short (playthrough-earth 2026-12-30_14-49-56, 904.1 s).
    /// Whatever the host has counted has to be told, whoever took it. No Unity type: unit tests.
    /// </summary>
    internal static class LootTaker
    {
        internal const int Nobody = -1;

        /// <summary>True: the game counts it for the whole group, at the touch of anything that belongs to a player. The others ask for the wizard itself.</summary>
        internal static bool IsForAll(FloorDropKind kind) => kind == FloorDropKind.Gold || kind == FloorDropKind.Platinum;

        /// <param name="owner">The wizard, or whose clone or helper it was. Nobody: not known.</param>
        /// <param name="distances">Of each slot's wizard from it, below 0: there is none.</param>
        internal static int SlotOf(FloorDropKind kind, int owner, float[] distances)
        {
            if (owner >= 0 || !IsForAll(kind)) return owner;
            int nearest = 0;
            for (int slot = 0; slot < distances.Length; slot++)
                if (distances[slot] >= 0f && (distances[nearest] < 0f || distances[slot] < distances[nearest])) nearest = slot;
            return nearest;
        }
    }
}

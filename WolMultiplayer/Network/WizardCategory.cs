using System;

namespace WolMultiplayer.Network
{
    // The name under which the game keeps the arcana of one wizard: "Player" and the slot.
    internal static class WizardCategory
    {
        private const string Prefix = "Player";

        // -1 = not a wizard's.
        internal static int SlotOf(string? category, int slots)
        {
            if (category == null || category.Length != Prefix.Length + 1 || !category.StartsWith(Prefix, StringComparison.Ordinal)) return -1;
            int slot = category[Prefix.Length] - '0';
            return slot >= 0 && slot < slots ? slot : -1;
        }
    }
}

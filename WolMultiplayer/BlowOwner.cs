using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Whose blow it is. The game looks the wizard up by the last digit of the attack's category ("Player1") and
    // knows only 0 and 1: the blows of slots 2 and 3 had no owner. They charged no signature, and relics that
    // act on a hit, a critical hit or a kill did nothing for these two.
    [ModFeature]
    internal static class BlowOwner
    {
        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.Method(typeof(Attack), nameof(Attack.GenerateAttackInfo)),
                prefix: new HarmonyMethod(typeof(BlowOwner), nameof(NameOwner)));

        // The game fills the field for its own two slots and leaves it alone for the others.
        private static void NameOwner(StatData __0, ref Entity ___generatedEntity)
        {
            int slot = WizardCategory.SlotOf(__0?.category, NetManager.MaxSlots);
            if (slot > 1) ___generatedEntity = GameController.playerScripts[slot];
        }
    }
}

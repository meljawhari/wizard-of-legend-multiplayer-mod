using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class WizardCategoryTests
    {
        [Test]
        private static void NamesTheSlotOfEveryWizard()
        {
            for (int slot = 0; slot < 4; slot++)
                T.Check(WizardCategory.SlotOf("Player" + slot, 4) == slot, "slot " + slot);
        }

        [Test]
        private static void EverythingElseIsNoWizards()
        {
            foreach (string? other in new[] { null, "", "Player", "Player4", "Player12", "PlayerX", "player2", "Enemy2", "Ally2" })
                T.Check(WizardCategory.SlotOf(other, 4) == -1, other ?? "null");
        }
    }
}

// Network/LootHold.cs: an event of the loot that waits for its wizard.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LootHoldTests
    {
        [Test]
        private static void AnEventWaitsForItsWizardAndAPurchaseIsNeverLost()
        {
            T.Equal(LootHold.Step.Apply, LootHold.Next(false, 0f, 5f, false), "nothing to wait for");
            T.Equal(LootHold.Step.Wait, LootHold.Next(true, 4.9f, 5f, false), "the wizard is late");
            T.Equal(LootHold.Step.Apply, LootHold.Next(false, 60f, 5f, false), "it came, however late, before the next look");
            T.Equal(LootHold.Step.Drop, LootHold.Next(true, 5f, 5f, false), "it never came");
            T.Equal(LootHold.Step.Wait, LootHold.Next(true, 4.9f, 5f, true), "a purchase waits like the rest");
            T.Equal(LootHold.Step.Apply, LootHold.Next(true, 5f, 5f, true), "and then counts for the team");
        }
    }
}

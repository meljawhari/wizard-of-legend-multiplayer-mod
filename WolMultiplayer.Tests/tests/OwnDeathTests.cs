// Which deaths of the own wizard count in the save.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class OwnDeathTests
    {
        [Test]
        private static void FallingAgainAfterComingBackIsTheSameDeath()
        {
            var death = new OwnDeath();
            death.Alive();
            T.Check(death.IsNew(), "the death itself");
            T.Check(!death.IsNew(), "the new wizard of the player who came back");
        }

        [Test]
        private static void EveryDeathAfterALifeCounts()
        {
            var death = new OwnDeath();
            T.Check(death.IsNew(), "died while the line was gone: seen for the first time");
            death.Alive();
            T.Check(death.IsNew(), "revived and fallen again");
        }
    }
}

// Network/OwnShield.cs: the shield of a guest's own wizard ends at the host's.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class OwnShieldTests
    {
        [Test]
        private static void TheHostsShieldCountsOnceItHasHeard()
        {
            var shield = new OwnShield();
            T.Equal(0, shield.Next(0, 0, 100, 90), "the same");
            T.Equal(40, shield.Next(0, 40, 101, 91), "the host's, nothing changed here");
            // The own wizard uses its dash: the shield is here before the host has that input.
            T.Equal(25, shield.Next(25, 40, 110, 100), "kept");
            T.Equal(25, shield.Next(25, 40, 120, 110 + SpentMeter.ActedOnAfter - 1), "still kept");
            T.Equal(40, shield.Next(25, 40, 130, 110 + SpentMeter.ActedOnAfter), "the host has heard: its value");

            // A shield that this screen alone gave (a relic that acts here only) does not stay.
            shield = new OwnShield();
            shield.Next(0, 0, 65530, 65520);
            T.Equal(1, shield.Next(1, 0, 65535, 65525), "new here");
            T.Equal(0, shield.Next(1, 0, 20, unchecked((ushort)(65535 + SpentMeter.ActedOnAfter))), "across the end of the numbers");
            T.Equal(0, shield.Next(0, 0, 40, 30), "and settled");

            // Agreement ends the wait at once.
            shield = new OwnShield();
            shield.Next(0, 0, 10, 5);
            T.Equal(30, shield.Next(30, 30, 11, 6), "both have it");
            T.Equal(0, shield.Next(30, 0, 12, 7), "then the host's counts at once");
        }

        // Of the last floor or session: PlayerStateSync clears it with each new own wizard.
        [Test]
        private static void ANewWizardTakesTheHostsShieldAtOnce()
        {
            var shield = new OwnShield();
            shield.Next(25, 25, 100, 90);
            T.Equal(0, shield.Next(0, 40, 200, 199), "not cleared: taken for a change on this screen, and the bar stays empty");
            shield = new OwnShield();
            shield.Next(25, 25, 100, 90);
            shield.Clear();
            T.Equal(40, shield.Next(0, 40, 200, 199), "cleared");
        }
    }
}

// Network/WaveNumbers.cs
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class WaveNumbersTests
    {
        [Test]
        private static void EveryWaveHasItsOwnNumber()
        {
            var numbers = new WaveNumbers();
            var seen = new HashSet<int>();
            int made = 0;
            void See(int attack)
            {
                for (int i = 0; i < 4; i++, made++) seen.Add(numbers.Next(attack, 1f));
            }
            for (int slot = 0; slot < 4; slot++)
                for (int skill = 0; skill < 6; skill++)
                    for (ushort press = 1; press < 20; press++) See(WaveNumbers.OfCast(slot, skill, press, 1));
            for (int enemy = 1; enemy < 60; enemy++)
                for (byte state = 0; state < 10; state++) See(WaveNumbers.OfState(enemy, state));
            for (int seeker = 1; seeker < 60; seeker++) See(WaveNumbers.OfSeeker(seeker));
            T.Equal(made, seen.Count, "waves told apart");
            T.Check(!seen.Contains(0), "0 is no wave");
        }

        [Test]
        private static void TheSameOnEveryScreen()
        {
            WaveNumbers host = new WaveNumbers(), guest = new WaveNumbers();
            int attack = WaveNumbers.OfState(7, 3);
            int first = host.Next(attack, 1f), second = host.Next(attack, 1.5f);
            host.Next(WaveNumbers.OfState(8, 3), 1.6f);
            T.Equal(first, guest.Next(attack, 9f), "the first");
            T.Equal(second, guest.Next(attack, 9.2f), "the second, whatever others made between");
            T.Equal(host.Next(WaveNumbers.Returning(first), 2f), guest.Next(WaveNumbers.Returning(first), 10f), "the one that comes back");
        }

        [Test]
        private static void AStateWithTheSameNumberLaterBeginsAnew()
        {
            var numbers = new WaveNumbers();
            int attack = WaveNumbers.OfState(7, 3), first = numbers.Next(attack, 1f);
            T.Check(numbers.Next(attack, 1f + WaveNumbers.SameAttackSec) != first, "still the same attack");
            T.Equal(first, numbers.Next(attack, 2f + 2 * WaveNumbers.SameAttackSec), "a later one");
            numbers.Clear();
            T.Equal(first, numbers.Next(attack, 1f), "after a new floor");
        }
    }
}

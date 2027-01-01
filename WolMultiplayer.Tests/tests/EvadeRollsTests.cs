// Network/EvadeRolls.cs: whether a blow is evaded is the same on every screen, as often as the game means it.
using System;
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class EvadeRollsTests
    {
        private static int Shot(int press) => AttackRolls.OfThing(AttackRolls.OfWizard(1, (ushort)press, 0, "ThunderOrbBasic").SeedFor("CreateProjectile"), 0).Seed;

        // The game evades if its number is below the chance. 0.1 is one evade relic, 0.5 many of them.
        [Test]
        private static void TheChanceIsTheGames()
        {
            const int Blows = 20000;
            var shots = new int[Blows];
            for (int press = 0; press < Blows; press++) shots[press] = Shot(press);
            foreach (float chance in new[] { 0.02f, 0.1f, 0.15f, 0.33f, 0.5f, 0.9f })
            {
                var rolls = new EvadeRolls();
                int evaded = 0;
                for (int press = 0; press < Blows; press++)
                    if (rolls.Next(shots[press], press % 7) < chance) evaded++;
                double off = Math.Abs(evaded - Blows * (double)chance), most = 4 * Math.Sqrt(Blows * chance * (1 - (double)chance));
                T.Check(off < most, $"at {chance}: {evaded} of {Blows}");
            }
        }

        // The ticks of one beam are as many rolls, as in the game: they do not evade all or none.
        [Test]
        private static void TheStrikesOfOneBlowAreRollsOfTheirOwn()
        {
            int evaded = 0, afterAnEvade = 0;
            bool last = false;
            var rolls = new EvadeRolls();
            for (int blow = 0; blow < 2000; blow++)
            {
                last = false;
                for (int tick = 0; tick < 10; tick++)
                {
                    bool evades = rolls.Next(Shot(blow), 2) < 0.2f;
                    if (evades) evaded++;
                    if (evades && last) afterAnEvade++;
                    last = evades;
                }
            }
            T.Check(evaded > 3700 && evaded < 4300, evaded + " of 20000 at 0.2");
            T.Check(afterAnEvade > 600 && afterAnEvade < 840, afterAnEvade + " right after another, 720 expected");
        }

        [Test]
        private static void SureIsSure()
        {
            var rolls = new EvadeRolls();
            for (int press = 0; press < 20000; press++)
            {
                float number = rolls.Next(Shot(press), 0);
                if (!(number >= 0f && number < 1f)) T.Check(false, $"press {press}: {number}");
            }
        }

        // Each screen may meet the targets in another order, or miss one.
        [Test]
        private static void EveryScreenHasTheSameNumberInAnyOrder()
        {
            EvadeRolls host = new EvadeRolls(), guest = new EvadeRolls();
            var seen = new HashSet<float>();
            for (int press = 0; press < 100; press++)
            {
                float one = host.Next(Shot(press), 0), two = host.Next(Shot(press), 5), again = host.Next(Shot(press), 0);
                T.Equal(two, guest.Next(Shot(press), 5), "the other target first");
                T.Equal(one, guest.Next(Shot(press), 0), "the first strike");
                if (press % 2 == 0) T.Equal(again, guest.Next(Shot(press), 0), "the second strike there");
                foreach (float number in new[] { one, two, again }) seen.Add(number);
            }
            T.Check(seen.Count > 295, seen.Count + " different numbers of 300");
        }

        [Test]
        private static void AFloorsNumbersDoNotGrowForGood()
        {
            EvadeRolls rolls = new EvadeRolls(), fresh = new EvadeRolls();
            for (int press = 0; press < EvadeRolls.Most; press++) rolls.Next(Shot(press), 0);
            T.Equal(fresh.Next(Shot(0), 0), rolls.Next(Shot(0), 0), "counted from the first again");
            rolls.Forget();
            T.Equal(new EvadeRolls().Next(Shot(1), 0), rolls.Next(Shot(1), 0), "after Forget");
        }
    }
}

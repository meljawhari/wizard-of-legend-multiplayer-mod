// Network/AttackRolls.cs: the same dice for the same use of an attack on every screen.
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class AttackRollsTests
    {
        // moments-2 2026-12-29_20-35-16, 214.8 s: a blow cut the host's Bubble Dash before its first bubble, and the guest's after its second. The host said that its second and third of
        // the ring had met a knight, and on the guest the first of the ring was taken for the third: it burst 5 units beside the host's.
        [Test]
        private static void WhatACastLeavesAsItEndsHasTheSameNumbersAfterAnyStep()
        {
            const string Bubble = "CreateBubbleProjectile";
            int[] Ring(int onTheWay)
            {
                var cast = AttackRolls.OfWizard(2, 77, 1, "BubbleDash");
                for (int i = 0; i < onTheWay; i++) cast.Rolled(Bubble);
                var ring = new int[6];
                for (int i = 0; i < ring.Length; i++)
                {
                    ring[i] = cast.SeedFor(AttackRolls.AsItEnds(Bubble));
                    cast.Rolled(AttackRolls.AsItEnds(Bubble));
                    T.Check(ring[i] != AttackRolls.OfWizard(2, 77, 1, "BubbleDash").SeedFor(Bubble), "not one of those on the way");
                }
                return ring;
            }
            for (int more = 1; more < 7; more++)
                for (int i = 0; i < 6; i++) T.Equal(Ring(0)[i], Ring(more)[i], $"bubble {i} of the ring after {more}");
        }

        [Test]
        private static void EveryWizardIsPickedAboutAsOften()
        {
            var picked = new int[4];
            for (int state = 0; state < 250; state++)
                for (int nth = 0; nth < 4; nth++)
                {
                    int best = 0;
                    for (int slot = 1; slot < 4; slot++)
                        if (AttackRolls.RankOf(0x4001, (byte)state, nth, slot) > AttackRolls.RankOf(0x4001, (byte)state, nth, best)) best = slot;
                    picked[best]++;
                }
            foreach (int times in picked) T.Check(times > 200 && times < 300, times + " of 1000");
        }

        // A boss's pool hands the same shots out again. Each taking is a shot of its own, and the screens count the takings
        // of one use alike, whichever item each one's pool gives.
        [Test]
        private static void EveryShotTakenFromAPoolHasANumberOfItsOwn()
        {
            AttackRolls host = AttackRolls.OfEnemy(7, 3, "Barrage"), guest = AttackRolls.OfEnemy(7, 3, "Barrage");
            var seen = new HashSet<int>();
            for (int taken = 0; taken < 60; taken++)
            {
                int number = host.OfNextTaken().Seed;
                T.Equal(number, guest.OfNextTaken().Seed, "the other screen's");
                T.Check(seen.Add(number), "shot " + taken + " has the number of one before");
            }
            var next = AttackRolls.OfEnemy(7, 4, "Barrage");
            for (int taken = 0; taken < 60; taken++) T.Check(seen.Add(next.OfNextTaken().Seed), "the next use gave a number again");
        }

        // Other rolls of the use, which screens can make in another number, leave the takings alone.
        [Test]
        private static void ARollOfTheUseDoesNotMoveTheTakings()
        {
            AttackRolls plain = AttackRolls.OfEnemy(2, 9, "Rail"), rolled = AttackRolls.OfEnemy(2, 9, "Rail");
            rolled.Rolled("OnEnter");
            T.Equal(plain.OfNextTaken().Seed, rolled.OfNextTaken().Seed, "after a roll");
        }

        // WaveDamageUp: the signature stays charged at one use in four.
        [Test]
        private static void ASignatureStaysChargedOneTimeInFour()
        {
            foreach (int slot in new[] { 0, 1, 3 })
            {
                int stays = 0, twice = 0;
                for (int press = 0; press < 2000; press++)
                {
                    float roll = AttackRolls.SignatureShare(slot, (ushort)(press * 7), 0);
                    T.Check(roll >= 0f && roll <= 1f, "roll " + roll);
                    T.Equal(roll, AttackRolls.SignatureShare(slot, (ushort)(press * 7), 0), "the other screen's");
                    if (roll >= 0.25f) continue;
                    stays++;
                    if (AttackRolls.SignatureShare(slot, (ushort)(press * 7), 1) < 0.25f) twice++; // the button is still held
                }
                T.Check(stays > 430 && stays < 570, stays + " of 2000");
                T.Check(twice > 80 && twice < 170, twice + " of " + stays);
            }
        }

        [Test]
        private static void AMissingTargetDoesNotChangeThePick()
        {
            var picked = new int[6];
            for (int seed = 0; seed < 1200; seed++)
            {
                int best = 0, last = 5; // the other screen has them the other way round and misses one
                for (int target = 1; target < 6; target++)
                    if (AttackRolls.RankOf(seed, target) > AttackRolls.RankOf(seed, best)) best = target;
                int missing = (best + 1 + seed % 5) % 6;
                if (last == missing) last--;
                for (int target = last - 1; target >= 0; target--)
                    if (target != missing && AttackRolls.RankOf(seed, target) > AttackRolls.RankOf(seed, last)) last = target;
                T.Equal(best, last, "seed " + seed);
                picked[best]++;
            }
            foreach (int times in picked) T.Check(times > 140 && times < 260, times + " of 1200");
        }

        [Test]
        private static void TwoScreensRollTheSame()
        {
            var host = AttackRolls.OfEnemy(0x4001, 7, "WaterBomb");
            var guest = AttackRolls.OfEnemy(0x4001, 7, "WaterBomb");
            for (int i = 0; i < 5; i++)
            {
                T.Equal(host.SeedFor("Throw"), guest.SeedFor("Throw"), "roll " + i);
                host.Rolled("Throw");
                if (i == 2) guest.Rolled("Splash"); // shown by one screen only
                guest.Rolled("Throw");
            }
        }

        [Test]
        private static void ARunThatDoesNotRollChangesNothing()
        {
            var rolls = AttackRolls.OfWizard(1, 500, 0, "UseWhirlpool");
            int seed = rolls.SeedFor("Update");
            T.Equal(seed, rolls.SeedFor("Update"), "asked again");
            rolls.Rolled("Update");
            T.Check(seed != rolls.SeedFor("Update"), "the next roll is the same");
        }

        [Test]
        private static void APartDoneAgainRollsTheSame()
        {
            var host = AttackRolls.OfThing(77, 3);
            var guest = AttackRolls.OfThing(77, 3);
            int touch = host.SeedFor("OnTargetHit"), after = host.SeedFor("Detonate");
            guest.Rolled("OnTargetHit"); // its own touch, before the host's word
            guest.Rolled("Detonate");
            guest.Again("OnTargetHit");
            T.Equal(touch, guest.SeedFor("OnTargetHit"), "the host's touch");
            T.Check(after != guest.SeedFor("Detonate"), "the other parts keep their count");
        }

        [Test]
        private static void AMissedUseCostsOnlyItself()
        {
            var early = AttackRolls.OfEnemy(5, 1, "Hop");
            early.Rolled("Hop"); // the guest joined after this
            T.Equal(AttackRolls.OfEnemy(5, 2, "Hop").SeedFor("Hop"), AttackRolls.OfEnemy(5, 2, "Hop").SeedFor("Hop"), "next use");
            T.Check(early.SeedFor("Hop") != AttackRolls.OfEnemy(5, 2, "Hop").SeedFor("Hop"), "uses differ");
        }

        [Test]
        private static void ADummyFreezesTheSameOnEveryScreen()
        {
            int Roll(int slot, int press, int cast, int place, int blowsBefore)
            {
                var rolls = AttackRolls.OnDummy(slot, (ushort)press, cast, "UseFrostFan", place);
                for (int i = 0; i < blowsBefore; i++) rolls.Rolled("CheckFreezeChance");
                return rolls.SeedFor("CheckFreezeChance");
            }
            T.Equal(Roll(0, 700, 1, 5, 2), Roll(0, 700, 1, 5, 2), "the third blow of this cast on this dummy");
            var all = new[] { Roll(0, 700, 1, 5, 2), Roll(0, 700, 1, 5, 1), Roll(0, 700, 1, 6, 2), Roll(0, 700, 2, 5, 2), Roll(0, 701, 1, 5, 2), Roll(1, 700, 1, 5, 2) };
            T.Equal(all.Length, new HashSet<int>(all).Count, "another blow, dummy, cast, press or wizard rolls anew");
        }

        // Seven orbs side by side, one of them in a wall on one screen (WallGaps.cs): it counts, so those behind it keep their dice, and made up for later it gets its own.
        [Test]
        private static void APlaceLeftOutKeepsItsDice()
        {
            AttackRolls here = AttackRolls.OfWizard(1, 7, 0, "UseChaosBeam"), there = AttackRolls.OfWizard(1, 7, 0, "UseChaosBeam");
            var seeds = new List<int>();
            for (int i = 0; i < 7; i++) { seeds.Add(there.SeedFor("Orb")); there.Rolled("Orb"); }
            for (int i = 0; i < 4; i++) here.Rolled("Orb"); // the third was left out
            T.Check(here.SeedFor("Orb") == seeds[4], "the fifth has the dice of the fifth");
            int before = here.GoTo("Orb", 2);
            T.Check(here.SeedFor("Orb") == seeds[2], "the third is made up for with its own");
            here.GoTo("Orb", before);
            T.Check(here.SeedFor("Orb") == seeds[4], "and the others go on as if nothing had been");
        }

        [Test]
        private static void SeedsDiffer()
        {
            var seeds = new HashSet<int>();
            int count = 0;
            void Add(AttackRolls rolls)
            {
                for (int n = 0; n < 4; n++, count++)
                {
                    seeds.Add(rolls.SeedFor("Fire"));
                    rolls.Rolled("Fire");
                }
            }
            for (int id = 0; id < 40; id++)
                for (int use = 0; use < 100; use++) Add(AttackRolls.OfEnemy(id, (byte)use, "Attack"));
            for (int slot = 0; slot < 4; slot++)
                for (int press = 0; press < 500; press++)
                    for (int cast = 0; cast < 3; cast++) Add(AttackRolls.OfWizard(slot, (ushort)press, cast, "Attack"));
            for (int nth = 0; nth < 1000; nth++) Add(AttackRolls.OfThing(12345, nth));
            T.Check(count - seeds.Count < 5, (count - seeds.Count) + " of " + count + " seeds came twice");
        }
    }
}

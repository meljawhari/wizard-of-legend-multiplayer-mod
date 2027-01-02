// Network/BalanceTable.cs: what three and four wizards get (GroupBalance.cs).
using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class BalanceTableTests
    {
        private static readonly BalanceValue[] All = (BalanceValue[])Enum.GetValues(typeof(BalanceValue));

        // The value with which the game stays as it is.
        private static float Plain(BalanceValue value) => value == BalanceValue.Rooms ? 0f : 1f;

        [Test]
        private static void TwoByGroupAndEverybodyAtOffHaveTheGamesOwn()
        {
            T.Equal(All.Length, BalanceTable.Values, "one step of each preset for each value");
            foreach (var value in All)
            {
                T.Equal(Plain(value), BalanceTable.Of(value, BalanceTable.ByGroup, 2), $"{value} by group, two wizards");
                for (int wizards = 1; wizards <= 4; wizards++) T.Equal(Plain(value), BalanceTable.Of(value, BalanceTable.Off, wizards), $"{value} off, {wizards}");
                for (int step = 0; step < 3; step++) T.Equal(Plain(value), BalanceTable.Of(value, step, 1), $"{value} alone, step {step}");
            }
        }

        [Test]
        private static void MoreWizardsNeverGetLessAndMoreIsNeverLess()
        {
            foreach (var value in All)
            {
                float sign = value == BalanceValue.BossStuns ? -1f : 1f;
                for (int step = 1; step < 3; step++)
                    for (int wizards = 2; wizards <= 4; wizards++)
                    {
                        float now = sign * BalanceTable.Of(value, step, wizards);
                        T.Check(now >= sign * BalanceTable.Of(value, step - 1, wizards), $"{value}, step {step}, {wizards} wizards");
                        float fewer = sign * BalanceTable.Of(value, step, wizards - 1);
                        // two things for three and for four, and as many rooms
                        bool alike = wizards == 4 && (value == BalanceValue.Loot && step == BalanceTable.ByGroup || value == BalanceValue.Rooms);
                        if (wizards > 2) T.Check(alike ? now == fewer : now > fewer, $"{value}, step {step}: {wizards} against one fewer");
                    }
            }
        }

        // The whole fight is as long for each wizard as with two: what a room has in health grows with the wizards, and not twice.
        [Test]
        private static void HealthAndNumberTogetherGrowWithTheWizards()
        {
            for (int wizards = 2; wizards <= 4; wizards++)
            {
                float number = BalanceTable.Of(BalanceValue.EnemyNumber, BalanceTable.ByGroup, wizards);
                float one = BalanceTable.HealthOfOne(BalanceTable.Of(BalanceValue.EnemyHealth, BalanceTable.ByGroup, wizards), number);
                T.Check(Math.Abs(number * one - wizards / 2f) < 0.001f, $"{wizards} wizards: {number} times {one}");
                float gold = BalanceTable.GoldOfOne(BalanceTable.Of(BalanceValue.Gold, BalanceTable.ByGroup, wizards), number);
                T.Check(Math.Abs(number * gold - wizards / 2f) < 0.001f, $"{wizards} wizards, gold: {number} times {gold}");
            }
            T.Equal(1f, BalanceTable.HealthOfOne(1f, 1.5f), "more enemies alone make none weaker than the game's");
        }

        [Test]
        private static void AChestGivesWholeThingsAndEachFindsNoLessThanWithTwo()
        {
            T.Equal(1f, BalanceTable.Of(BalanceValue.Loot, BalanceTable.ByGroup, 2), "two: the game's own");
            T.Equal(2f, BalanceTable.Of(BalanceValue.Loot, BalanceTable.ByGroup, 3), "three: one becomes two");
            T.Equal(2f, BalanceTable.Of(BalanceValue.Loot, BalanceTable.ByGroup, 4), "four: one becomes two");
            for (int wizards = 2; wizards <= 4; wizards++)
            {
                T.Check(BalanceTable.Of(BalanceValue.Loot, BalanceTable.ByGroup, wizards) / wizards >= 0.5f, $"loot for each of {wizards}");
                for (int step = 0; step < 3; step++)
                    T.Equal(0f, BalanceTable.Of(BalanceValue.Loot, step, wizards) % 1f, $"step {step}, {wizards} wizards: no halves");
                T.Equal((float)wizards, BalanceTable.Of(BalanceValue.Loot, BalanceTable.More, wizards), $"one for each of {wizards}");
            }
        }

        // floor-build measured up to two more; By Group stays within its limits with one.
        [Test]
        private static void NoMoreRoomsThanWereMeasured()
        {
            for (int wizards = 3; wizards <= 4; wizards++)
            {
                T.Equal(1f, BalanceTable.Of(BalanceValue.Rooms, BalanceTable.ByGroup, wizards), $"by group, {wizards} wizards");
                T.Equal(2f, BalanceTable.Of(BalanceValue.Rooms, BalanceTable.StepOf(BalanceTable.Harder, BalanceValue.Rooms), wizards), $"harder, {wizards} wizards");
            }
            for (int step = 0; step < 3; step++)
                for (int wizards = 1; wizards <= 4; wizards++) T.Check(BalanceTable.Of(BalanceValue.Rooms, step, wizards) <= 2f, $"step {step}, {wizards} wizards");
        }

        // A stun as the game counts it (Boss.BossHurtState.HandleDurationIncrease): blow n adds the n-th part, at most twice the first one is left.
        private static double Stun(double first, double blowsPerSecond)
        {
            double left = first, time = 0, beat = 1 / blowsPerSecond;
            for (int blow = 2; left > beat; blow++) { time += beat; left = Math.Min(2 * first, left - beat + first / blow); }
            return time + left;
        }

        // Measured: three wizards strike about 7.3 times a second together (26 stuns of kept playthroughs).
        [Test]
        private static void ThreeOrFourHoldABossAsLongAsTwo()
        {
            const double EachPerSecond = 7.3 / 3;
            T.Check(Math.Abs(Stun(0.9, 7.3) - 3.4) < 0.2, $"the rule is the game's: 3.3 to 3.6 s were counted, {Stun(0.9, 7.3):F2} here");
            foreach (double first in new[] { 0.7, 0.9 })
                for (int wizards = 3; wizards <= 4; wizards++)
                {
                    double two = Stun(first, 2 * EachPerSecond);
                    double now = Stun(first * BalanceTable.Of(BalanceValue.BossStuns, BalanceTable.ByGroup, wizards), wizards * EachPerSecond);
                    T.Check(Math.Abs(now - two) < 0.12, $"{wizards} wizards, first {first}: {now:F2} s, two {two:F2} s");
                }
        }

        [Test]
        private static void ValuesSayWhichPresetTheyMakeUp()
        {
            T.Equal(BalanceTable.Presets.Length - 1, BalanceTable.Custom, "the last name is that of the mixed one");
            var steps = new int[BalanceTable.Values];
            for (int preset = 0; preset < BalanceTable.Custom; preset++)
            {
                for (int i = 0; i < steps.Length; i++) steps[i] = BalanceTable.StepOf(preset, (BalanceValue)i);
                T.Equal(preset, BalanceTable.PresetOf(steps), BalanceTable.Presets[preset]);
            }
            steps[0] = steps[0] == 0 ? 1 : 0;
            T.Equal(BalanceTable.Custom, BalanceTable.PresetOf(steps), "one line of it changed");
        }

        [Test]
        private static void PartsOfAThingComeAsOftenAsTheySay()
        {
            T.Equal(1, BalanceTable.Whole(1.5f, 0.5f), "half the time one");
            T.Equal(2, BalanceTable.Whole(1.5f, 0.49f), "and half the time two");
            foreach (float roll in new[] { 0f, 0.5f, 0.999f })
            {
                T.Equal(2, BalanceTable.Whole(2f, roll), "a whole number is that number");
                T.Equal(3, BalanceTable.Whole(1.5f * 2f, roll), "also as a product");
            }
        }
    }
}

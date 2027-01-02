using System;

namespace WolMultiplayer.Network
{
    internal enum BalanceValue { EnemyHealth, EnemyNumber, Rooms, BossStuns, Loot, Gold }

    // Every number of the group balance stands here and nowhere else (GroupBalance.cs puts them into the game; README and CHANGELOG name them).
    // The game knows one or two wizards. What it does for two is the measure: a column for two says 1 (rooms: 0) except where somebody asks for more.
    // How the numbers were found: PROGRESS.md "Group balance".
    internal static class BalanceTable
    {
        internal const int Off = 0, ByGroup = 1, More = 2;
        internal const int GamePlayers = 2, MostPlayers = 4;

        internal const int Original = 0, Scaled = 1, Harder = 2, Easier = 3, Custom = 4;
        internal static readonly string[] Presets = { "Original", "By Group", "Harder", "Easier", "Custom" };

        // [step][wizards - 2]
        // For one fight as a whole, counted in health for each wizard. Bosses get it as it is; of the others there are more, so each has less of it (HealthOfOne).
        private static readonly float[][] Health = { new[] { 1f, 1f, 1f }, new[] { 1f, 1.5f, 2f }, new[] { 1.25f, 2f, 2.75f } };
        private static readonly float[][] Number = { new[] { 1f, 1f, 1f }, new[] { 1f, 1.25f, 1.5f }, new[] { 1.25f, 1.5f, 2f } };
        // Two more cost 2.4 s of loading, and the game began 5 of 42 such floors anew: over the limits set for By Group, so only for a host who asks for it. More than two was never measured
        // and is not offered (floor-build, 126 floors; PROGRESS).
        private static readonly float[][] MoreRooms = { new[] { 0f, 0f, 0f }, new[] { 0f, 1f, 1f }, new[] { 1f, 2f, 2f } };
        // Of the time that each blow holds a boss. 0.9 and 0.83: a stun as long as two wizards make it, each striking as often as before.
        private static readonly float[][] Stun = { new[] { 1f, 1f, 1f }, new[] { 1f, 0.9f, 0.83f }, new[] { 0.9f, 0.8f, 0.7f } };
        // Whole numbers only: a chest that gives one thing gives this many, always, and nobody has to hope for a half. The owner chose 2 for three wizards too.
        private static readonly float[][] LootOf = { new[] { 1f, 1f, 1f }, new[] { 1f, 2f, 2f }, new[] { 2f, 3f, 4f } };
        private static readonly float[][] GoldOf = { new[] { 1f, 1f, 1f }, new[] { 1f, 1.5f, 2f }, new[] { 1.5f, 2.25f, 3f } };

        //                                                health   number   rooms    stuns    loot     gold
        private static readonly int[][] Steps =
        {
            new[] { Off, Off, Off, Off, Off, Off },
            new[] { ByGroup, ByGroup, ByGroup, ByGroup, ByGroup, ByGroup },
            new[] { More, More, More, More, ByGroup, ByGroup },
            new[] { ByGroup, ByGroup, ByGroup, ByGroup, More, More },
        };

        internal static readonly int Values = Steps[0].Length;

        internal static int StepOf(int preset, BalanceValue value) => Steps[preset][(int)value];

        /// <summary>The preset whose steps these are, or Custom.</summary>
        internal static int PresetOf(int[] steps)
        {
            for (int preset = 0; preset < Steps.Length; preset++)
            {
                bool same = true;
                for (int i = 0; i < Values; i++) same &= Steps[preset][i] == steps[i];
                if (same) return preset;
            }
            return Custom;
        }

        internal static float Of(BalanceValue value, int step, int wizards)
        {
            float[][] table = value switch
            {
                BalanceValue.EnemyHealth => Health,
                BalanceValue.EnemyNumber => Number,
                BalanceValue.Rooms => MoreRooms,
                BalanceValue.BossStuns => Stun,
                BalanceValue.Loot => LootOf,
                _ => GoldOf,
            };
            if (wizards < GamePlayers) return table[Off][0]; // alone with a session open: the game's own
            return table[step][Math.Min(wizards, MostPlayers) - GamePlayers];
        }

        /// <summary>The health of one ordinary enemy: what there are more of has less each, so a fight is as long as it should be. Never less than the game gives.</summary>
        internal static float HealthOfOne(float health, float number) => Math.Max(1f, health / number);

        /// <summary>The same for the gold of one enemy.</summary>
        internal static float GoldOfOne(float gold, float number) => Math.Max(1f, gold / number);

        /// <summary>A whole number that is the wanted one on the average. roll: from 0 to below 1.</summary>
        internal static int Whole(float wanted, float roll)
        {
            int least = (int)Math.Floor(wanted + 0.0001f);
            return least + (roll < wanted - least - 0.0001f ? 1 : 0);
        }
    }
}

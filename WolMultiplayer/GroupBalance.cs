using System;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Host option "Group Balance": the game knows one or two wizards, and three or four had everything that it makes for two. A preset sets all
    // six values, each can be set by itself, and the preset then says which one they make up, or Custom. The numbers: Network/BalanceTable.cs.
    //
    // The host alone uses them. Guests get rooms, enemies, health and loot as they get everything else, by the host's word; no message is for this.
    // A floor keeps the values and the number of wizards that it began with. Only the health of an enemy that begins later, and the stuns,
    // go by who is there now: whoever is left alone with a fight for four gets an easier one.
    // Alone, in versus and with two (By Group) everything is the game's own. The number of floors never changes.
    [ModFeature]
    internal static class GroupBalance
    {
        internal const byte PresetId = 20, HealthId = 21, NumberId = 22, RoomsId = 23, StunsId = 24, LootId = 25, GoldId = 26;

        private static readonly int[] _steps = new int[BalanceTable.Values]; // of this floor
        private static int _wizards; // as this floor began; 0: nothing to change
        private static bool _setting; // the options follow each other just now
        private static bool _placing; // a group just now: a survival room places its second one by itself

        private static readonly AccessTools.FieldRef<object, float> Base = AccessTools.FieldRefAccess<float>(typeof(Boss.BossHurtState), "baseHurtDuration");
        private static readonly AccessTools.FieldRef<object, float> Most = AccessTools.FieldRefAccess<float>(typeof(Boss.BossHurtState), "maxHurtDuration");
        private static readonly AccessTools.FieldRef<object, float> SmallBase = AccessTools.FieldRefAccess<float>(typeof(MiniBoss.MiniBossHurtState), "baseHurtDuration");
        private static readonly AccessTools.FieldRef<object, float> SmallMost = AccessTools.FieldRefAccess<float>(typeof(MiniBoss.MiniBossHurtState), "maxHurtDuration");

        private static void Init(ConfigFile cfg)
        {
            Settings.Register(new SettingDef
            {
                Id = PresetId, Section = "Balance", Key = "GroupBalance",
                Owner = SettingOwner.Host, Kind = SettingKind.Choice, Choices = BalanceTable.Presets, Default = "By Group",
                Apply = SettingApply.NextScene, Synced = true,
                Label = "Group Balance", Help = "Sets the six lines below. By Group: as hard for three or four as for two, with enough loot for all.",
            });
            Settings.Register(new SettingDef
            {
                Id = HealthId, Section = "Balance", Key = "EnemyHealth",
                Owner = SettingOwner.Host, Kind = SettingKind.Choice, Choices = new[] { "Off", "By Group", "More" }, Default = "By Group",
                Apply = SettingApply.NextScene, Synced = true,
                Label = "Enemy Health", Help = "By Group: bosses have 1.5 times the health for three, twice for four; others a little more.",
            });
            Settings.Register(new SettingDef
            {
                Id = NumberId, Section = "Balance", Key = "EnemyNumber",
                Owner = SettingOwner.Host, Kind = SettingKind.Choice, Choices = new[] { "Off", "By Group", "More" }, Default = "By Group",
                Apply = SettingApply.NextScene, Synced = true,
                Label = "Number of Enemies", Help = "By Group: a quarter more enemies for three wizards, half as many again for four.",
            });
            Settings.Register(new SettingDef
            {
                Id = RoomsId, Section = "Balance", Key = "RoomsPerFloor",
                Owner = SettingOwner.Host, Kind = SettingKind.Choice, Choices = new[] { "Off", "By Group", "More" }, Default = "By Group",
                Apply = SettingApply.NextScene, Synced = true,
                Label = "Rooms per Floor", Help = "By Group: one more for three or four wizards. More: two, and floors take a little longer to load.",
            });
            Settings.Register(new SettingDef
            {
                Id = StunsId, Section = "Balance", Key = "BossStuns",
                Owner = SettingOwner.Host, Kind = SettingKind.Choice, Choices = new[] { "Off", "By Group", "Shorter" }, Default = "By Group",
                Apply = SettingApply.NextScene, Synced = true,
                Label = "Boss Stuns", Help = "By Group: three or four wizards can hold a boss in its stun only as long as two can.",
            });
            Settings.Register(new SettingDef
            {
                Id = LootId, Section = "Balance", Key = "Loot",
                Owner = SettingOwner.Host, Kind = SettingKind.Choice, Choices = new[] { "Off", "By Group", "One Each" }, Default = "By Group",
                Apply = SettingApply.NextScene, Synced = true,
                Label = "Relics and Arcana", Help = "From chests and bosses. By Group: twice as many for three or four wizards. Or one for each.",
            });
            Settings.Register(new SettingDef
            {
                Id = GoldId, Section = "Balance", Key = "Gold",
                Owner = SettingOwner.Host, Kind = SettingKind.Choice, Choices = new[] { "Off", "By Group", "More" }, Default = "By Group",
                Apply = SettingApply.NextScene, Synced = true,
                Label = "Gold", Help = "All share one purse. By Group: it fills so that each wizard can buy as much as with two.",
            });
            Settings.Changed += OnChanged;
            OnChanged(HealthId); // the file can have been changed by hand: the values count
        }

        // The preset sets the values, and a value says which preset they make up now.
        private static void OnChanged(byte id)
        {
            if (_setting || Settings.IsGuest || id < PresetId || id > GoldId) return;
            _setting = true;
            try
            {
                if (id != PresetId) Settings.Set(PresetId, BalanceTable.PresetOf(Chosen()));
                else if (Settings.GetInt(PresetId) is int preset && preset != BalanceTable.Custom)
                    for (int i = 0; i < BalanceTable.Values; i++) Settings.Set(IdOf(i), BalanceTable.StepOf(preset, (BalanceValue)i));
            }
            finally { _setting = false; }
        }

        // The values stand in the order of BalanceValue.
        private static byte IdOf(int value) => (byte)(HealthId + value);

        private static int[] Chosen()
        {
            var steps = new int[BalanceTable.Values];
            for (int i = 0; i < steps.Length; i++) steps[i] = Settings.GetInt(IdOf(i));
            return steps;
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(GroupBalance), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(LayoutGenerator), "SetGenerationVars"), postfix: Own(nameof(MoreRooms)));
            h.Patch(AccessTools.DeclaredMethod(typeof(EnemyDecorator), "PlaceEnemyGroup"), prefix: Own(nameof(GroupBegins)), finalizer: Own(nameof(GroupEnds)));
            foreach (var state in new[] { typeof(Boss.BossHurtState), typeof(FinalBoss.FinalBossHurtState) })
                h.Patch(AccessTools.DeclaredMethod(state, "HandleDurationIncrease"), prefix: Own(nameof(HoldBegins)), finalizer: Own(nameof(HoldEnds)));
            foreach (var state in new[] { typeof(MiniBoss.MiniBossHurtState), typeof(SuperSummoner.SuperSummonerHurtState) }) // his own begins three times as long
                h.Patch(AccessTools.DeclaredMethod(state, "HandleDurationIncrease"), prefix: Own(nameof(SmallHoldBegins)), finalizer: Own(nameof(SmallHoldEnds)));
            h.Patch(AccessTools.DeclaredMethod(typeof(DropTableEntry), "get_ItemAmount"), postfix: Own(nameof(MoreLoot)));
            h.Patch(AccessTools.DeclaredMethod(typeof(DropTableEntry), "get_SkillAmount"), postfix: Own(nameof(MoreLoot)));
            h.Patch(AccessTools.DeclaredMethod(typeof(DropTableEntry), "get_GoldAmount"), postfix: Own(nameof(MoreGold)));
            h.Patch(AccessTools.DeclaredMethod(typeof(LootManager), "get_GoldCompensationVal"), prefix: Own(nameof(GoalBegins)), finalizer: Own(nameof(GoalEnds)));
        }

        private static void OnSceneLoaded(string scene)
        {
            _wizards = NetManager.IsHost && Globals.InGameScene(scene) ? NetManager.PeerSlotCount + 1 : 0;
            _placing = false;
            if (_wizards == 0) return;
            Array.Copy(Chosen(), _steps, _steps.Length);
            if (GameController.pvp) return;
            Plugin.Log.LogInfo($"[Balance] {_wizards} wizards, {BalanceTable.Presets[BalanceTable.PresetOf(_steps)]}: boss health x{Now(BalanceValue.EnemyHealth)}, " +
                $"others x{HealthOf(false)}, number x{Now(BalanceValue.EnemyNumber)}, rooms +{Now(BalanceValue.Rooms)}, boss stuns x{Now(BalanceValue.BossStuns)}, " +
                $"loot x{Now(BalanceValue.Loot)}, gold x{Now(BalanceValue.Gold)}");
        }

        private static void OnSessionEnd()
        {
            _wizards = 0;
            _placing = _setting = false;
            Array.Clear(_steps, 0, _steps.Length);
        }

        private static bool Works => _wizards > 0 && NetManager.IsHost && GameController.coopOn && !GameController.pvp;

        private static float Now(BalanceValue value) => BalanceTable.Of(value, _steps[(int)value], _wizards);
        // For those who are there now, and not for those with whom the floor began.
        private static float Live(BalanceValue value) => BalanceTable.Of(value, _steps[(int)value], NetManager.PeerSlotCount + 1);

        private static float HealthOf(bool boss)
        {
            float health = Live(BalanceValue.EnemyHealth);
            return boss ? health : BalanceTable.HealthOfOne(health, Now(BalanceValue.EnemyNumber));
        }

        /// <summary>Host: by how much an enemy that begins now has more health than the game gives it.</summary>
        internal static float HealthFactor(Enemy enemy) =>
            !Works || enemy is TrainingDummy ? 1f : HealthOf(enemy is Boss || enemy is MiniBoss || enemy is SuperBlob); // for practice: the number that it shows at the end is the damage

        private static void MoreRooms(ref int ___roomsRemaining)
        {
            if (Works) ___roomsRemaining += (int)Now(BalanceValue.Rooms);
        }

        // One group of a room, as the game has put it together. What is added is of the kinds that it has. In a survival room they come in waves of
        // four: more enemies are more waves. They go before those around the room, which the game counts from the end.
        private static void GroupBegins(EnemyDecorator.EnemyGroup __1, out bool __state)
        {
            __state = !_placing;
            _placing = true;
            if (!__state || !Works || __1 == null) return;
            float number = Now(BalanceValue.EnemyNumber);
            int there = __1.EnemyList.Count;
            if (number <= 1f || there == 0) return;
            int more = BalanceTable.Whole(there * (number - 1f), UnityEngine.Random.value);
            for (int i = 0; i < more; i++)
            {
                var kind = __1.EnemyList[UnityEngine.Random.Range(0, there)];
                __1.EnemyList.Insert(__1.GroupCount - __1.addsCount, kind);
            }
        }

        private static void GroupEnds(bool __state)
        {
            if (__state) _placing = false;
        }

        // The game takes both numbers only in here: for the length of the call they are the smaller ones. So a form that sets them anew, and a friend
        // who leaves in the middle of the fight, need nothing of their own.
        private static void HoldBegins(object __instance, out float __state) => Shorten(ref Base(__instance), ref Most(__instance), out __state);
        private static void HoldEnds(object __instance, float __state) => Lengthen(ref Base(__instance), ref Most(__instance), __state);
        private static void SmallHoldBegins(object __instance, out float __state) => Shorten(ref SmallBase(__instance), ref SmallMost(__instance), out __state);
        private static void SmallHoldEnds(object __instance, float __state) => Lengthen(ref SmallBase(__instance), ref SmallMost(__instance), __state);

        private static void Shorten(ref float each, ref float most, out float was)
        {
            was = 0f;
            float factor = Works ? Live(BalanceValue.BossStuns) : 1f;
            if (factor >= 1f) return;
            was = each;
            each *= factor;
            most *= factor;
        }

        private static void Lengthen(ref float each, ref float most, float was)
        {
            if (was <= 0f || each <= 0f) return;
            most *= was / each;
            each = was;
        }

        // Chests and mimics, by the names of the game's table. What enemies drop now and then grows with their number already.
        private static bool IsChest(string table) => table.StartsWith("TreasureChest", StringComparison.Ordinal) || table.StartsWith("MimicEnemy", StringComparison.Ordinal);

        private static void MoreLoot(string ___name, ref int __result)
        {
            if (__result <= 0 || !Works || !IsChest(___name)) return;
            float factor = Now(BalanceValue.Loot);
            if (factor > 1f) __result = Mathf.RoundToInt(__result * factor); // the table has whole numbers only
        }

        private static void MoreGold(string ___name, bool ___goldCompensation, ref int __result)
        {
            if (__result <= 0 || !Works) return;
            float gold = Now(BalanceValue.Gold);
            float factor = ___goldCompensation ? BalanceTable.GoldOfOne(gold, Now(BalanceValue.EnemyNumber)) : gold;
            if (factor <= 1f) return;
            int was = __result;
            __result = BalanceTable.Whole(was * factor, UnityEngine.Random.value); // rounded up each time, small sums would grow by a tenth too much
            if (!___goldCompensation) Purse.NotCounted() += __result - was; // the game leaves the gold of chests out of its goal for a floor
        }

        // LootManager's own start loads prefabs, and asking for a static field of it starts it. So not with this class, which begins with the mod, but with the
        // first gold that falls: a class whose static constructor is written out starts as it is first used.
        private static class Purse
        {
            internal static readonly AccessTools.FieldRef<float> NotCounted, Goal;

            static Purse()
            {
                NotCounted = AccessTools.StaticFieldRefAccess<float>(AccessTools.Field(typeof(LootManager), "nonCompensatedGoldVal"));
                Goal = AccessTools.StaticFieldRefAccess<float>(AccessTools.Field(typeof(LootManager), "targetGoldPerStageMulti"));
            }
        }

        // The game pays more or less for the second half of a floor's enemies, towards 200 gold a floor. That goal grows with the gold, or it would take it back.
        private static void GoalBegins(out float __state)
        {
            __state = Purse.Goal();
            float gold = Works ? Now(BalanceValue.Gold) : 1f;
            if (gold > 1f) Purse.Goal() = __state / gold;
        }

        private static void GoalEnds(float __state) => Purse.Goal() = __state;
    }
}

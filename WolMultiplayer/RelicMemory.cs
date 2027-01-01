using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Some relics grow during a run or remember what they have done. Everything else a relic
    // does follows from carrying it. The game keeps this in two ways:
    //   - for each player in a static table, which the relic reads when it is put on
    //   - in the relic itself, where putting it on starts again from zero
    // ArcanaBalancer looks at the arcana only when it is put on: it takes their upgrades away, and gives more damage for each
    // upgraded one and shorter cooldowns for each other one. What is found or lost later changes nothing.
    internal static class RelicMemory
    {
        private static readonly Dictionary<string, string> Tables = new Dictionary<string, string>
        {
            { "MaxHealthUpOnHeal", "idHealthDict" },
            { "MaxHealthUpOnTakeDamage", "idHealthDict" },
            { "MaxHealthUpRegen", "idHealthDict" },
            { "ODIncreaseOnUse", "idDamageDict" },
            { "PaperDefense", "idDamageDict" },
            { "DamageUpWithMapReveal", "idDamageDict" },
            { "DeathProofCrown", "idReadyDict" },
            { "EmpowerArcanaOnStageLoad", "idEmpowerDict" },
        };

        private static readonly Dictionary<string, string> Fields = new Dictionary<string, string>
        {
            { "HalfGlass", "currentCount" },
            { "HalfHammer", "currCount" },
            { "LimitedGuard", "guardCount" },
            { "BankLoan", "debtAdded" },
            { "DamageUpClearInventory", "damageMod" },
            { "DamageUpWithBossPerfect", "damageMod" },
            { "DamageUpWithKills", "damageMod" },
            { "ElementalResistanceUpOnHurt", "resistMod" },
            { "ReplaceNonCursedRelics", "hpMod" },
            { "NoPlatinumDamageUp", "damageMod" }, // grows with each platinum that it turns away
            { "GoldOnKillStreak", "killStreak" },  // the guest's confetti comes with the host's gold only if both count alike
        };

        private const float ReplacedHealthPerRelic = 10f; // ReplaceNonCursedRelics.SetModStatus

        /// <summary>True if the memory is a random pick, which has to be the host's on every screen.</summary>
        internal static bool IsPick(string id) => id == EmpowerArcanaOnStageLoad.staticID;

        /// <summary>True if the host says by another message what it has collected: the relic list with the pick, SignatureBonusSync, RunNumbersSync.</summary>
        private static bool HasItsOwnWord(Item relic) => IsPick(relic.ID) || relic is ODIncreaseOnUse || relic is DamageUpWithBossPerfect;

        /// <summary>True if every screen counts for this relic, and only RelicCounts keeps the counts together.</summary>
        internal static bool Remembers(Item relic) =>
            (relic is ArcanaBalancer || Tables.ContainsKey(relic.GetType().Name) || Fields.ContainsKey(relic.GetType().Name)) && !HasItsOwnWord(relic);

        /// <summary>Gives a relic that is worn this memory, as if it had counted so itself.</summary>
        internal static void PutRight(Item relic, int slot, string memory)
        {
            BeforePuttingOn(relic.ID, slot, memory);
            AfterPuttingOn(relic, memory);
            Type type = relic.GetType();
            switch (type.Name)
            {
                // Each reads its table and changes the wizard's number, by nothing more.
                case "MaxHealthUpOnHeal":
                case "MaxHealthUpOnTakeDamage":
                case "MaxHealthUpRegen":
                    AccessTools.Method(type, "ApplyHealthMod").Invoke(relic, new object[] { true, 0 });
                    break;
                case "PaperDefense":
                    AccessTools.Method(type, "ApplyDefenseMod").Invoke(relic, new object[] { true, 0 });
                    break;
                case "DamageUpWithMapReveal":
                    AccessTools.Method(type, "UpdateMod").Invoke(relic, null);
                    break;
                case "DeathProofCrown":
                    AccessTools.Method(type, "SetItemBarStatus").Invoke(relic, null);
                    break;
                case "ElementalResistanceUpOnHurt":
                    AccessTools.Method(type, "SetModStatus").Invoke(relic, new object[] { true });
                    break;
            }
        }

        /// <summary>True if putting it on takes the upgrades of the arcana away.</summary>
        internal static bool TakesUpgrades(string id) => id == ArcanaBalancer.staticID;

        private static NumVarStatMod BalancersMod(Item relic, string field) =>
            (NumVarStatMod)AccessTools.Field(typeof(ArcanaBalancer), field).GetValue(relic);

        /// <summary>Empty if there is nothing to remember.</summary>
        internal static string Of(Item relic, int slot)
        {
            Type type = relic.GetType();
            if (relic is ArcanaBalancer) return NumberPair.Write(BalancersMod(relic, "dmgMod").modValue, BalancersMod(relic, "cdMod").modValue);
            object? value = null;
            if (Tables.TryGetValue(type.Name, out string table))
            {
                var all = (IDictionary)AccessTools.Field(type, table).GetValue(null);
                if (all.Contains(slot)) value = all[slot];
            }
            else if (Fields.TryGetValue(type.Name, out string field))
            {
                value = AccessTools.Field(type, field).GetValue(relic);
                if (value is NumVarStatMod mod) value = mod.modValue;
            }
            return value is float number ? number.ToString("R", CultureInfo.InvariantCulture)
                : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        }

        internal static void BeforePuttingOn(string id, int slot, string memory)
        {
            Type type = LootManager.completeItemDict[id].GetType();
            if (!Tables.TryGetValue(type.Name, out string table)) return;
            FieldInfo field = AccessTools.Field(type, table);
            var all = (IDictionary)field.GetValue(null);
            if (memory.Length == 0) all.Remove(slot);
            else all[slot] = Convert.ChangeType(memory, field.FieldType.GetGenericArguments()[1], CultureInfo.InvariantCulture);
        }

        internal static void AfterPuttingOn(Item relic, string memory)
        {
            if (relic is ArcanaBalancer)
            {
                if (NumberPair.Read(memory, out float damage, out float cooldown)) Balance(relic, damage, cooldown);
                return;
            }
            Type type = relic.GetType();
            if (memory.Length == 0 || !Fields.TryGetValue(type.Name, out string name)) return;
            FieldInfo field = AccessTools.Field(type, name);
            if (field.FieldType == typeof(NumVarStatMod))
                ((NumVarStatMod)field.GetValue(relic)).modValue = float.Parse(memory, CultureInfo.InvariantCulture);
            else field.SetValue(relic, Convert.ChangeType(memory, field.FieldType, CultureInfo.InvariantCulture));

            // As the relic does it itself after a change.
            switch (type.Name)
            {
                case "HalfGlass":
                    AccessTools.Method(type, "ApplyHealthMod").Invoke(relic, new object[] { true });
                    break;
                case "HalfHammer":
                    AccessTools.Method(type, "UpdateModValue").Invoke(relic, null);
                    break;
                case "ReplaceNonCursedRelics":
                    int replaced = UnityEngine.Mathf.RoundToInt(float.Parse(memory, CultureInfo.InvariantCulture) / ReplacedHealthPerRelic);
                    AccessTools.Method(type, "SetModStatus").Invoke(relic, new object[] { true, replaced });
                    break;
            }
        }

        // As the last lines of ArcanaBalancer.SetModStatus: the same changes again, which count anew with these numbers.
        private static void Balance(Item relic, float damage, float cooldown)
        {
            BalancersMod(relic, "dmgMod").modValue = damage;
            BalancersMod(relic, "cdMod").modValue = cooldown;
            var mods = (Dictionary<string, NumVarStatMod>)AccessTools.Field(typeof(ArcanaBalancer), "modDict").GetValue(relic);
            MethodInfo fits = AccessTools.Method(typeof(Item), "IgnoreStatusConditional");
            var category = (string)AccessTools.Field(typeof(Item), "parentSkillCategory").GetValue(relic);
            StatManager.ModifyAllStatData(mods, category, arcana => (bool)fits.Invoke(relic, new object[] { arcana }), true);
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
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
        private static readonly Dictionary<Type, Func<IDictionary>> Tables = new Dictionary<Type, Func<IDictionary>>
        {
            { typeof(MaxHealthUpOnHeal), () => MaxHealthUpOnHeal.idHealthDict },
            { typeof(MaxHealthUpOnTakeDamage), () => MaxHealthUpOnTakeDamage.idHealthDict },
            { typeof(MaxHealthUpRegen), () => MaxHealthUpRegen.idHealthDict },
            { typeof(ODIncreaseOnUse), () => ODIncreaseOnUse.idDamageDict },
            { typeof(PaperDefense), () => PaperDefense.idDamageDict },
            { typeof(DamageUpWithMapReveal), () => DamageUpWithMapReveal.idDamageDict },
            { typeof(DeathProofCrown), () => DeathProofCrown.idReadyDict },
            { typeof(EmpowerArcanaOnStageLoad), () => EmpowerArcanaOnStageLoad.idEmpowerDict },
        };

        private sealed class Own
        {
            internal readonly Func<Item, object> Get;
            internal readonly Action<Item, string> Put;
            internal Own(Func<Item, object> get, Action<Item, string> put) { Get = get; Put = put; }
            internal Own(Func<Item, NumVarStatMod> mod) : this(relic => mod(relic).modValue, (relic, to) => mod(relic).modValue = float.Parse(to, CultureInfo.InvariantCulture)) { }
        }

        private static readonly Dictionary<Type, Own> Fields = new Dictionary<Type, Own>
        {
            { typeof(HalfGlass), new Own(relic => ((HalfGlass)relic).currentCount, (relic, to) => ((HalfGlass)relic).currentCount = int.Parse(to, CultureInfo.InvariantCulture)) },
            { typeof(HalfHammer), new Own(relic => ((HalfHammer)relic).currCount, (relic, to) => ((HalfHammer)relic).currCount = int.Parse(to, CultureInfo.InvariantCulture)) },
            { typeof(LimitedGuard), new Own(relic => ((LimitedGuard)relic).guardCount, (relic, to) => ((LimitedGuard)relic).guardCount = int.Parse(to, CultureInfo.InvariantCulture)) },
            { typeof(BankLoan), new Own(relic => ((BankLoan)relic).debtAdded, (relic, to) => ((BankLoan)relic).debtAdded = bool.Parse(to)) },
            { typeof(DamageUpClearInventory), new Own(relic => ((DamageUpClearInventory)relic).damageMod) },
            { typeof(DamageUpWithBossPerfect), new Own(relic => ((DamageUpWithBossPerfect)relic).damageMod) },
            { typeof(DamageUpWithKills), new Own(relic => ((DamageUpWithKills)relic).damageMod) },
            { typeof(ElementalResistanceUpOnHurt), new Own(relic => ((ElementalResistanceUpOnHurt)relic).resistMod) },
            { typeof(ReplaceNonCursedRelics), new Own(relic => ((ReplaceNonCursedRelics)relic).hpMod) },
            { typeof(NoPlatinumDamageUp), new Own(relic => ((NoPlatinumDamageUp)relic).damageMod) }, // grows with each platinum that it turns away
            { typeof(GoldOnKillStreak), new Own(relic => ((GoldOnKillStreak)relic).killStreak, (relic, to) => ((GoldOnKillStreak)relic).killStreak = int.Parse(to, CultureInfo.InvariantCulture)) },  // the guest's confetti comes with the host's gold only if both count alike
        };

        private const float ReplacedHealthPerRelic = 10f; // ReplaceNonCursedRelics.SetModStatus

        /// <summary>True if the memory is a random pick, which has to be the host's on every screen.</summary>
        internal static bool IsPick(string id) => id == EmpowerArcanaOnStageLoad.staticID;

        /// <summary>True if the host says by another message what it has collected: the relic list with the pick, SignatureBonusSync, RunNumbersSync.</summary>
        private static bool HasItsOwnWord(Item relic) => IsPick(relic.ID) || relic is ODIncreaseOnUse || relic is DamageUpWithBossPerfect;

        /// <summary>True if every screen counts for this relic, and only RelicCounts keeps the counts together.</summary>
        internal static bool Remembers(Item relic) =>
            (relic is ArcanaBalancer || Tables.ContainsKey(relic.GetType()) || Fields.ContainsKey(relic.GetType())) && !HasItsOwnWord(relic);

        /// <summary>Gives a relic that is worn this memory, as if it had counted so itself.</summary>
        internal static void PutRight(Item relic, int slot, string memory)
        {
            BeforePuttingOn(relic.ID, slot, memory);
            AfterPuttingOn(relic, memory);
            switch (relic)
            {
                // Each reads its table and changes the wizard's number, by nothing more.
                case MaxHealthUpOnHeal heals: heals.ApplyHealthMod(true, 0); break;
                case MaxHealthUpOnTakeDamage hurt: hurt.ApplyHealthMod(true, 0); break;
                case MaxHealthUpRegen regenerates: regenerates.ApplyHealthMod(true, 0); break;
                case PaperDefense paper: paper.ApplyDefenseMod(true, 0); break;
                case DamageUpWithMapReveal map: map.UpdateMod(); break;
                case DeathProofCrown crown: crown.SetItemBarStatus(); break;
                case ElementalResistanceUpOnHurt resists: resists.SetModStatus(true); break;
            }
        }

        /// <summary>True if putting it on takes the upgrades of the arcana away.</summary>
        internal static bool TakesUpgrades(string id) => id == ArcanaBalancer.staticID;

        /// <summary>Empty if there is nothing to remember.</summary>
        internal static string Of(Item relic, int slot)
        {
            Type type = relic.GetType();
            if (relic is ArcanaBalancer balancer) return NumberPair.Write(balancer.dmgMod.modValue, balancer.cdMod.modValue);
            object? value = null;
            if (Tables.TryGetValue(type, out var table))
            {
                var all = table();
                if (all.Contains(slot)) value = all[slot];
            }
            else if (Fields.TryGetValue(type, out var field)) value = field.Get(relic);
            return value is float number ? number.ToString("R", CultureInfo.InvariantCulture)
                : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        }

        internal static void BeforePuttingOn(string id, int slot, string memory)
        {
            Type type = LootManager.completeItemDict[id].GetType();
            if (!Tables.TryGetValue(type, out var table)) return;
            var all = table();
            if (memory.Length == 0) all.Remove(slot);
            else all[slot] = Convert.ChangeType(memory, all.GetType().GetGenericArguments()[1], CultureInfo.InvariantCulture);
        }

        internal static void AfterPuttingOn(Item relic, string memory)
        {
            if (relic is ArcanaBalancer balancer)
            {
                if (NumberPair.Read(memory, out float damage, out float cooldown)) Balance(balancer, damage, cooldown);
                return;
            }
            if (memory.Length == 0 || !Fields.TryGetValue(relic.GetType(), out var field)) return;
            field.Put(relic, memory);

            // As the relic does it itself after a change.
            switch (relic)
            {
                case HalfGlass glass: glass.ApplyHealthMod(true); break;
                case HalfHammer hammer: hammer.UpdateModValue(); break;
                case ReplaceNonCursedRelics replaces:
                    replaces.SetModStatus(true, UnityEngine.Mathf.RoundToInt(float.Parse(memory, CultureInfo.InvariantCulture) / ReplacedHealthPerRelic));
                    break;
            }
        }

        // As the last lines of ArcanaBalancer.SetModStatus: the same changes again, which count anew with these numbers.
        private static void Balance(ArcanaBalancer relic, float damage, float cooldown)
        {
            relic.dmgMod.modValue = damage;
            relic.cdMod.modValue = cooldown;
            var mods = relic.modDict;
            var category = relic.parentSkillCategory;
            StatManager.ModifyAllStatData(mods, category, arcana => relic.IgnoreStatusConditional(arcana), true);
        }
    }
}

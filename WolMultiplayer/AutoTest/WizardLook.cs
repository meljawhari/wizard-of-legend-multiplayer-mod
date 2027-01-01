#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // Everything a relic can change, as this screen has it, in lines of "section|text" (RelicLook):
    //   P0.relics     carried relics, also those inside a group, and what they have counted
    //   P0.max        maximum health          P0.hp       health
    //   P0.shield     shield                  P0.arcana   arcana, their upgrades and charges
    //   P0.stats      every modifier on the wizard and its arcana: damage, speed, cooldown, crit, ...
    //   P0.familiars  number of summons, and the objects a relic keeps around the wizard
    //   gold, platinum (this player's own), team: what counts for everybody, enemies included
    internal static class WizardLook
    {
        private const string Skills = "Skills"; // the part of the game's stat table that holds arcana and attacks

        private static readonly FieldInfo NumMods = AccessTools.Field(typeof(VarStat<float>), "modifiers");
        private static readonly FieldInfo BoolMods = AccessTools.Field(typeof(VarStat<bool>), "modifiers");
        private static readonly FieldInfo NumValue = AccessTools.Field(typeof(NumVarStatMod), "modValue");
        private static readonly FieldInfo BoolValue = AccessTools.Field(typeof(BoolVarStatMod), "modValue");
        private static readonly FieldInfo NumDict = AccessTools.Field(typeof(StatData), "numVarStatDict");
        private static readonly FieldInfo BoolDict = AccessTools.Field(typeof(StatData), "boolVarStatDict");

        private static readonly FieldInfo Charges = AccessTools.Field(typeof(Cooldown), "maxChargeStat");

        private static readonly Type[] SharedTypes =
        {
            typeof(LootManager), typeof(StoreItem), typeof(HealStoreItem), typeof(Enemy), typeof(ExplosiveBarrel),
            typeof(Health), typeof(Player), typeof(Enemy.SkillState), typeof(PreventEnemySkills), typeof(Boss), typeof(Attack),
        };
        private static readonly string[][] SharedFlags =
        {
            new[] { "Level", "removeAllPits" }, new[] { "Level", "doubleEnemies" },
            new[] { "EnemyDecorator", "useRandomElementalEnemies" }, new[] { "Health", "globalDamageTakenModifier" },
        };

        private static readonly Dictionary<Type, FieldInfo[]> StatFields = new Dictionary<Type, FieldInfo[]>();

        internal static string Capture(int wizards)
        {
            var look = new StringBuilder();
            for (int slot = 0; slot < wizards; slot++)
            {
                var wizard = GameController.playerScripts[slot];
                if (wizard != null) Wizard(look, "P" + slot + ".", wizard);
            }
            Line(look, "gold", "gold " + (Player.goldWallet != null ? Player.goldWallet.balance : 0));
            Line(look, "gold", "debt " + (Player.goldDebtWallet != null ? Player.goldDebtWallet.balance : 0));
            Line(look, "platinum", "platinum " + (Player.platWallet != null ? Player.platWallet.balance : 0));
            Team(look);
            return look.ToString();
        }

        private static void Line(StringBuilder look, string section, string text) =>
            look.Append(section).Append('|').Append(text.Replace('\n', ' ')).Append('\n');

        private static void Wizard(StringBuilder look, string p, Player wizard)
        {
            foreach (Item relic in wizard.inventory.itemDict.Values)
            {
                Relic(look, p, relic, "", wizard.playerID);
                var parts = RunRestore.PartsOf(relic);
                if (parts == null) continue;
                foreach (Item part in parts.itemDict.Values) Relic(look, p, part, relic.ID + "/", wizard.playerID);
            }

            Line(look, p + "max", Text(wizard.health.healthStat.ModifiedValue));
            Line(look, p + "hp", wizard.IsDead ? "dead" : wizard.health.CurrentHealthValue.ToString());
            Line(look, p + "shield", wizard.health.CurrentShieldValue.ToString());

            for (int i = 0; i < wizard.assignedSkills.Length; i++) Arcana(look, p, i.ToString(), wizard.assignedSkills[i]);
            Arcana(look, p, "spare", wizard.stockSkill);

            var mods = new Dictionary<string, int>();
            StatsOf(mods, wizard, typeof(Player));
            StatsOf(mods, wizard.health, typeof(Health));
            StatsOf(mods, wizard.movement, typeof(Movement));
            if (wizard.fall != null) StatsOf(mods, wizard.fall, typeof(Fall));
            if (wizard.animSpeedHandler != null) StatsOf(mods, wizard.animSpeedHandler, typeof(AnimSpeedHandler));
            if (StatManager.data.TryGetValue(Skills, out var categories)
                && categories.TryGetValue(wizard.skillCategory, out var arcana))
                foreach (StatData data in arcana.Values) StatsOf(mods, data);
            Write(look, p + "stats", mods);

            Line(look, p + "familiars", "summons " + wizard.playerSummonsList.Count(s => s != null));
        }

        private static void Relic(StringBuilder look, string p, Item relic, string group, int slot)
        {
            string memory = RelicMemory.Of(relic, slot);
            Line(look, p + "relics", group + relic.ID + (memory.Length > 0 ? "=" + memory : ""));
            for (Type type = relic.GetType(); type != null && type != typeof(Item); type = type.BaseType)
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (typeof(Entity).IsAssignableFrom(field.FieldType)) continue; // the target of the moment
                    if (!RelicSweepPlan.IsAround(relic.ID, field.Name)) continue;
                    if (field.FieldType != typeof(GameObject) && !typeof(Component).IsAssignableFrom(field.FieldType)) continue;
                    if ((UnityEngine.Object)field.GetValue(relic) != null) Line(look, p + "familiars", relic.ID + "." + field.Name);
                }
        }

        private static void Arcana(StringBuilder look, string p, string place, Player.SkillState? skill)
        {
            if (skill == null) { Line(look, p + "arcana", place + " none"); return; }
            var mods = new Dictionary<string, int>();
            StatsOf(mods, skill, skill.GetType());
            if (skill.cooldownRef != null) StatsOf(mods, skill.cooldownRef, typeof(Cooldown));
            Line(look, p + "arcana", $"{place} {skill.skillID}{(skill.isSignature ? " signature" : "")}{(skill.empoweredStat != null && skill.IsEmpowered ? " empowered" : "")}"
                + (skill.cooldownRef != null && Charges.GetValue(skill.cooldownRef) != null // only an arcana with charges has them
                    ? " charges " + skill.cooldownRef.MaxChargeCount : ""));
            Write(look, p + "arcana", mods);
        }

        private static void Team(StringBuilder look)
        {
            var mods = new Dictionary<string, int>();
            foreach (Type type in SharedTypes) StatsOf(mods, null, type);
            if (StatManager.data.TryGetValue(Skills, out var categories))
                foreach (var category in categories)
                {
                    if (category.Key.StartsWith("Player")) continue;
                    foreach (StatData data in category.Value.Values) StatsOf(mods, data);
                }
            Write(look, "team", mods);
            foreach (string[] flag in SharedFlags)
                Line(look, "team", flag[1] + " " + Text(AccessTools.Field(typeof(Player).Assembly.GetType(flag[0]), flag[1]).GetValue(null)));
        }

        // -- Modifiers ---------------------------------------------------------------------------

        private static bool IsStat(Type type) => typeof(VarStat<float>).IsAssignableFrom(type) || typeof(VarStat<bool>).IsAssignableFrom(type);

        // Fields that are a stat or a table of stats. Of an object with its base classes, or the static ones of a type.
        // With the class, as the coverage checklist names them (RelicLook.Fields).
        private static void StatsOf(Dictionary<string, int> mods, object? owner, Type type)
        {
            var flags = (owner != null ? BindingFlags.Instance : BindingFlags.Static) | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (Type at = type; at != null && at != typeof(MonoBehaviour) && at != typeof(object); at = owner != null ? at.BaseType : null!)
            {
                if (!StatFields.TryGetValue(at, out var fields))
                {
                    fields = at.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                        .Where(f => IsStat(f.FieldType) || (f.FieldType.IsGenericType && f.FieldType.GetGenericArguments().Length == 2
                                                            && IsStat(f.FieldType.GetGenericArguments()[1]))).ToArray();
                    StatFields[at] = fields;
                }
                foreach (var field in fields)
                {
                    if (field.IsStatic != ((flags & BindingFlags.Static) != 0)) continue;
                    object value = field.GetValue(owner);
                    if (value is IDictionary table)
                        foreach (DictionaryEntry entry in table) Stat(mods, at.FullName + "." + field.Name + "[" + (entry.Key is Type t ? t.Name : entry.Key) + "]", entry.Value);
                    else Stat(mods, at.FullName + "." + field.Name, value);
                }
            }
        }

        private static void StatsOf(Dictionary<string, int> mods, StatData data)
        {
            foreach (DictionaryEntry stat in (IDictionary)NumDict.GetValue(data)) Stat(mods, (string)stat.Key, stat.Value);
            foreach (DictionaryEntry stat in (IDictionary)BoolDict.GetValue(data)) Stat(mods, (string)stat.Key, stat.Value);
        }

        private static void Stat(Dictionary<string, int> mods, string name, object? stat)
        {
            object? list = stat is VarStat<float> ? NumMods.GetValue(stat) : stat is VarStat<bool> ? BoolMods.GetValue(stat) : null;
            if (list == null) return;
            foreach (object mod in (IList)list)
                if (mod is NumVarStatMod number) Count(mods, name, number.ID, NumValue.GetValue(number));
                else if (mod is BoolVarStatMod flag) Count(mods, name, flag.ID, BoolValue.GetValue(flag));
        }

        private static void Count(Dictionary<string, int> mods, string name, string id, object value)
        {
            string key = $"{name}:{id}={Text(value)}";
            mods.TryGetValue(key, out int count);
            mods[key] = count + 1;
        }

        private static void Write(StringBuilder look, string section, Dictionary<string, int> mods)
        {
            foreach (var mod in mods) Line(look, section, mod.Key + (mod.Value > 1 ? " x" + mod.Value : ""));
        }

        private static string Text(object value) => value is float number
            ? number.ToString("0.###", CultureInfo.InvariantCulture) : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
    }
}
#endif

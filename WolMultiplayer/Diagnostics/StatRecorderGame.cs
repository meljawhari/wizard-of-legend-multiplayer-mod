using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace WolMultiplayer.Diagnostics
{
    // Reads the numbers from the game; StatMemory says which of them have changed.
    internal static class StatReader
    {
        private static readonly MethodInfo? Value = AccessTools.Method(typeof(StatData), nameof(StatData.GetValue));
        // This runs four times a second for each arcana of each wizard. Asked by reflection, and with its name put together each time, every number of it was garbage.
        private static class Asked<T>
        {
            internal static readonly Func<StatData, string, int, T> Value =
                (Func<StatData, string, int, T>)Delegate.CreateDelegate(typeof(Func<StatData, string, int, T>), StatReader.Value!.MakeGenericMethod(typeof(T)));
        }

        private static readonly Dictionary<string, SkillNames> _names = new Dictionary<string, SkillNames>(); // one for each arcana of the game at the most
        private static readonly Dictionary<Type, Dictionary<string, string>> _effectNames = new Dictionary<Type, Dictionary<string, string>>();
        private static readonly Dictionary<Type, KeyValuePair<string, FieldInfo>[]> FieldsOf =
            new Dictionary<Type, KeyValuePair<string, FieldInfo>[]>();
        private static readonly Dictionary<ElementType, string> ElementDamage = new Dictionary<ElementType, string>(),
                                                                Resistance = new Dictionary<ElementType, string>();

        private static void Put(StatMemory memory, Action<string, float> write, string name, float value)
        {
            if (memory.Changed(name, value)) write(name, value);
        }

        private static void End(StatMemory memory, Action<string, float> write)
        {
            foreach (string name in memory.Gone()) write(name, 0f);
        }

        internal static void Wizard(Player p, StatMemory memory, Action<string, float> write)
        {
            memory.Begin();
            Numbers(p, p.GetType(), memory, write);
            if (p.health != null) Health(p.health, memory, write);
            if (p.movement != null) Numbers(p.movement, p.movement.GetType(), memory, write);
            Put(memory, write, "FallDamage", p.FallDamage.CurrentValue);
            if (p.assignedSkills != null)
                foreach (var skill in p.assignedSkills)
                    if (skill != null) Arcana(p, skill, memory, write);
            Statuses(p, memory, write);
            End(memory, write);
        }

        internal static void Enemy(Enemy e, StatMemory memory, Action<string, float> write)
        {
            memory.Begin();
            Numbers(e, e.GetType(), memory, write);
            if (e.health != null) Health(e.health, memory, write);
            if (e.movement != null) Numbers(e.movement, e.movement.GetType(), memory, write);
            Statuses(e, memory, write);
            End(memory, write);
        }

        private static void Health(Health h, StatMemory memory, Action<string, float> write)
        {
            Numbers(h, typeof(Health), memory, write);
            Put(memory, write, "shield", h.CurrentShieldValue);
            foreach (var pair in h.elemModDict) Put(memory, write, Name(ElementDamage, "Health.elemModDict.", pair.Key), pair.Value.CurrentValue);
            foreach (var pair in h.statusResDict) Put(memory, write, Name(Resistance, "Health.statusResDict.", pair.Key), pair.Value.CurrentValue);
        }

        // Every number and switch of the game's own kind that the object has, by "Class.field", so that one
        // the game has and nobody thought of is recorded too.
        private static void Numbers(object owner, Type type, StatMemory memory, Action<string, float> write)
        {
            if (!FieldsOf.TryGetValue(type, out var fields))
            {
                var found = new List<KeyValuePair<string, FieldInfo>>();
                for (var t = type; t != null && t.Assembly == typeof(Health).Assembly; t = t.BaseType)
                    foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        if (typeof(NumVarStat).IsAssignableFrom(f.FieldType) || f.FieldType == typeof(BoolVarStat))
                            found.Add(new KeyValuePair<string, FieldInfo>(t.Name + "." + f.Name, f));
                FieldsOf[type] = fields = found.ToArray();
            }
            foreach (var field in fields)
            {
                var value = field.Value.GetValue(owner);
                // the limit with its modifiers; what is left of health and shield is recorded apart
                if (value is NumVarStat number) Put(memory, write, field.Key, number.ModifiedValue);
                else if (value is BoolVarStat flag) Put(memory, write, field.Key, flag.CurrentValue ? 1f : 0f);
            }
        }

        private static string Name(Dictionary<ElementType, string> names, string prefix, ElementType element)
        {
            if (!names.TryGetValue(element, out var name)) names[element] = name = prefix + element;
            return name;
        }

        private static void Statuses(Entity entity, StatMemory memory, Action<string, float> write)
        {
            var dots = entity.dotManager?.dotDict;
            if (dots == null || dots.Count == 0) return;
            foreach (var pair in dots)
                if (pair.Value != null)
                    Put(memory, write, EffectName(pair.Value.GetType(), pair.Key), Math.Max(1, pair.Value.skillLevel));
        }

        private static string EffectName(Type kind, string key)
        {
            if (!_effectNames.TryGetValue(kind, out var names)) _effectNames[kind] = names = new Dictionary<string, string>();
            if (!names.TryGetValue(key, out string name)) names[key] = name = "sts." + kind.Name + "." + key;
            return name;
        }

        // What relics, outfits and the like do to an arcana is kept as modifiers beside its data. Only what
        // differs from the data alone is written, so an entry without effect is the same as none.
        private static void Arcana(Player p, Player.SkillState skill, StatMemory memory, Action<string, float> write)
        {
            if (!_names.TryGetValue(skill.skillID, out var names)) _names[skill.skillID] = names = new SkillNames(skill.skillID);
            var cooldown = skill.cooldownRef;
            if (cooldown != null)
            {
                Put(memory, write, names.Cooldown, cooldown.MaxTime);
                if (skill.isChargeSkill) Put(memory, write, names.MaxCharges, cooldown.MaxChargeCount);
            }
            var data = StatManager.GetSkillData(p.skillCategory, skill.skillID);
            if (data == null || Value == null) return;
            // A basic arcana's level is the step of its combo: a copy that began one more swing before the blow that
            // ends the combo arrived is one ahead for that moment. No upgrade shows there.
            if (!skill.isBasic) Put(memory, write, names.Level, data.currentLevel);
            foreach (var pair in data.numVarStatDict) Modified(data, names, pair.Key, memory, write);
            foreach (var pair in data.boolVarStatDict) Modified(data, names, pair.Key, memory, write);
        }

        // Levels count from 1; -1 is the one that the arcana has now.
        private static float Ask(StatData data, string key, float own, int level) => Asked<float>.Value(data, key, level) - own;
        private static float Ask(StatData data, string key, int own, int level) => (float)Asked<int>.Value(data, key, level) - own;
        private static float Ask(StatData data, string key, bool own, int level) => (Asked<bool>.Value(data, key, level) ? 1f : 0f) - (own ? 1f : 0f);

        private static void Modified(StatData data, SkillNames names, string key, StatMemory memory, Action<string, float> write)
        {
            if (!data.statDict.TryGetValue(key, out var own) || own == null) return;
            float difference;
            // The game keeps the number of the last asking in the modifier: where there are several levels, the one of the arcana's own is asked for last.
            if (own is List<bool> flags)
            {
                if (flags.Count == 0) return;
                int level = TellingLevel.Of(flags, set: true);
                difference = Ask(data, key, flags[level], level + 1);
                if (difference == 0f && flags.Count > 1)
                {
                    level = TellingLevel.Of(flags, set: false);
                    difference = Ask(data, key, flags[level], level + 1);
                }
                if (flags.Count > 1) Ask(data, key, false, -1);
            }
            else if (own is List<float> numbers)
            {
                if (numbers.Count == 0) return;
                int level = TellingLevel.Of(numbers);
                difference = Ask(data, key, numbers[level], level + 1);
                if (numbers.Count > 1) Ask(data, key, 0f, -1);
            }
            else if (own is List<int> counts)
            {
                if (counts.Count == 0) return;
                int level = TellingLevel.Of(counts);
                difference = Ask(data, key, counts[level], level + 1);
                if (counts.Count > 1) Ask(data, key, 0, -1);
            }
            else if (own is float number) difference = Ask(data, key, number, -1);
            else if (own is int count) difference = Ask(data, key, count, -1);
            else if (own is bool flag) difference = Ask(data, key, flag, -1);
            else return;
            Put(memory, write, names.Mod(key), difference);
        }
    }
}
